using System;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Backtext.Services;

/// <summary>
/// Transkription über einen selbst-gehosteten, OpenAI-kompatiblen Whisper-Endpunkt
/// (Default: https://whisper.vbdata-cloud.at, z. B. faster-whisper-server auf Hetzner).
/// Erwartet POST /v1/audio/transcriptions mit Multipart (file, model, language, prompt).
/// API-Key ist optional – wenn gesetzt, wird er als Bearer-Token mitgeschickt.
/// </summary>
public sealed class HetznerWhisperProvider : IWhisperProvider
{
    public const string DefaultBaseUrl = "https://whisper.vbdata-cloud.at";
    public const string DefaultModel   = "large-v3";

    private readonly string _baseUrl;
    private readonly string _model;
    private readonly string? _apiKey;
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(2) };

    public HetznerWhisperProvider(string baseUrl, string model, string? apiKey)
    {
        _baseUrl = (string.IsNullOrWhiteSpace(baseUrl) ? DefaultBaseUrl : baseUrl).TrimEnd('/');
        _model   = string.IsNullOrWhiteSpace(model) ? DefaultModel : model;
        _apiKey  = string.IsNullOrWhiteSpace(apiKey) ? null : apiKey;
    }

    public async Task<WhisperTranscript> TranscribeAsync(
        string wavPath, string? language, string? prompt, CancellationToken ct)
    {
        using var form = new MultipartFormDataContent();
        await using var fs = File.OpenRead(wavPath);
        var fileContent = new StreamContent(fs);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
        form.Add(fileContent, "file", Path.GetFileName(wavPath));

        form.Add(new StringContent(_model), "model");

        // OpenAI-kompatible Felder – werden von faster-whisper-server / whisper.cpp-Server
        // ignoriert, wenn nicht unterstützt. response_format erzwingt JSON mit "text"-Feld.
        form.Add(new StringContent("json"), "response_format");

        if (!string.IsNullOrWhiteSpace(language))
            form.Add(new StringContent(language), "language");

        if (!string.IsNullOrWhiteSpace(prompt))
            form.Add(new StringContent(prompt), "prompt");

        var url = $"{_baseUrl}/v1/audio/transcriptions";
        using var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = form };
        if (_apiKey != null)
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);

        using var resp = await Http.SendAsync(req, ct).ConfigureAwait(false);
        var body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);

        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException(
                $"Custom-Whisper-Endpoint ({_baseUrl}) antwortete mit {(int)resp.StatusCode}: {body}");

        using var doc = JsonDocument.Parse(body);
        string text = doc.RootElement.TryGetProperty("text", out var t) ? (t.GetString() ?? "") : "";
        string? lang = doc.RootElement.TryGetProperty("language", out var l) ? l.GetString() : language;
        return new WhisperTranscript(text.Trim(), lang);
    }
}
