using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Backtext.Helpers;
using Backtext.Models;

namespace Backtext.Services;

/// <summary>
/// Schickt den Rohtranskript je nach Modus durch ein Chat-Completion-Modell.
/// Raw-Modus überspringt das komplett. Unterstützt OpenAI-Cloud und (self-hosted) Ollama
/// über deren OpenAI-kompatibles `/v1/chat/completions`-Endpoint.
/// </summary>
public sealed class PostProcessingService
{
    private readonly AppSettings _settings;
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(2) };

    public PostProcessingService(AppSettings settings)
    {
        _settings = settings;
    }

    private record ChatEndpoint(string Label, string Url, string Model, string? AuthHeader);

    private ChatEndpoint ResolveEndpoint()
    {
        switch (_settings.ChatSource)
        {
            case ChatSource.OllamaLocal:
                return new(
                    "Ollama (lokal)",
                    Combine(_settings.OllamaLocalBaseUrl, "/v1/chat/completions"),
                    _settings.OllamaModel,
                    string.IsNullOrWhiteSpace(_settings.OllamaApiKey) ? null : _settings.OllamaApiKey);

            case ChatSource.OllamaRemote:
                return new(
                    "Ollama (remote)",
                    Combine(_settings.OllamaRemoteBaseUrl, "/v1/chat/completions"),
                    _settings.OllamaModel,
                    string.IsNullOrWhiteSpace(_settings.OllamaApiKey) ? null : _settings.OllamaApiKey);

            default:
                if (string.IsNullOrWhiteSpace(_settings.OpenAiApiKey))
                    throw new InvalidOperationException(
                        "Post-Processing via OpenAI braucht einen API-Key. " +
                        "Setze ihn in den Einstellungen – oder wähle bei 'Chat-Provider' Ollama (lokal oder remote).");
                return new(
                    "OpenAI",
                    "https://api.openai.com/v1/chat/completions",
                    _settings.OpenAiChatModel,
                    _settings.OpenAiApiKey);
        }
    }

    private static string Combine(string baseUrl, string path)
        => (string.IsNullOrWhiteSpace(baseUrl) ? "" : baseUrl.TrimEnd('/')) + path;

    public async Task<string> ProcessAsync(string rawText, TranscriptionMode mode, CancellationToken ct, string? targetLanguage = null, string? sourceLanguage = null)
    {
        if (mode == TranscriptionMode.Raw || string.IsNullOrWhiteSpace(rawText))
            return rawText;

        var ep = ResolveEndpoint();
        var systemPrompt = ModePrompts.SystemPrompt(mode, targetLanguage, sourceLanguage);

        var payload = new
        {
            model = ep.Model,
            messages = new object[]
            {
                new { role = "system", content = systemPrompt },
                new { role = "user", content = rawText }
            },
            temperature = mode switch
            {
                TranscriptionMode.RageMode      => 0.9,
                TranscriptionMode.MailRewrite   => 0.3,
                TranscriptionMode.MeetingNotes  => 0.2,
                TranscriptionMode.TranslateDeEn => 0.2,
                TranscriptionMode.CodeComment   => 0.2,
                _ => 0.4
            },
            stream = false,
        };

        var json = JsonSerializer.Serialize(payload);
        using var req = new HttpRequestMessage(HttpMethod.Post, ep.Url)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
        if (ep.AuthHeader != null)
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ep.AuthHeader);

        DiagnosticLog.Write($"Chat {ep.Label} → {ep.Url} (model={ep.Model}, mode={mode}) – sende Request…");
        var sw = System.Diagnostics.Stopwatch.StartNew();

        System.Net.Http.HttpResponseMessage resp;
        try
        {
            resp = await Http.SendAsync(req, ct).ConfigureAwait(false);
        }
        catch (TaskCanceledException tex) when (!ct.IsCancellationRequested)
        {
            DiagnosticLog.Write($"Chat {ep.Label} TIMEOUT nach {sw.Elapsed.TotalSeconds:F1}s: {tex.Message}");
            throw new InvalidOperationException(
                $"Chat-API {ep.Label} hat nicht innerhalb des Timeouts geantwortet. " +
                $"Modell evtl. noch am Laden oder zu groß für diese Hardware.", tex);
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Chat {ep.Label} FEHLER nach {sw.Elapsed.TotalSeconds:F1}s: {ex.Message}");
            throw;
        }

        var body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        sw.Stop();
        DiagnosticLog.Write($"Chat {ep.Label} HTTP {(int)resp.StatusCode} in {sw.Elapsed.TotalSeconds:F1}s, body={body.Length} bytes");

        if (!resp.IsSuccessStatusCode)
        {
            resp.Dispose();
            throw new InvalidOperationException($"Chat-API {ep.Label} antwortete {(int)resp.StatusCode}: {body}");
        }
        resp.Dispose();

        using var doc = JsonDocument.Parse(body);
        var content = doc.RootElement
            .GetProperty("choices")[0]
            .GetProperty("message")
            .GetProperty("content")
            .GetString() ?? "";

        return content.Trim();
    }
}
