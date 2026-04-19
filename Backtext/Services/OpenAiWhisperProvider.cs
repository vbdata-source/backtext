using System;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Backtext.Services;

public sealed class OpenAiWhisperProvider : IWhisperProvider
{
    private readonly string _apiKey;
    private readonly string _model;
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(2) };

    public OpenAiWhisperProvider(string apiKey, string model)
    {
        _apiKey = apiKey;
        _model = string.IsNullOrWhiteSpace(model) ? "whisper-1" : model;
    }

    public async Task<WhisperTranscript> TranscribeAsync(
        string wavPath, string? language, string? prompt, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_apiKey))
            throw new InvalidOperationException("OpenAI API-Key fehlt. In den Einstellungen hinterlegen.");

        using var form = new MultipartFormDataContent();
        await using var fs = File.OpenRead(wavPath);
        var fileContent = new StreamContent(fs);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
        form.Add(fileContent, "file", Path.GetFileName(wavPath));

        form.Add(new StringContent(_model), "model");
        form.Add(new StringContent("verbose_json"), "response_format");

        if (!string.IsNullOrWhiteSpace(language))
            form.Add(new StringContent(language), "language");

        if (!string.IsNullOrWhiteSpace(prompt))
            form.Add(new StringContent(prompt), "prompt");

        using var req = new HttpRequestMessage(HttpMethod.Post, "https://api.openai.com/v1/audio/transcriptions");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);
        req.Content = form;

        using var resp = await Http.SendAsync(req, ct).ConfigureAwait(false);
        var body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);

        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException($"Whisper API Fehler {(int)resp.StatusCode}: {body}");

        using var doc = JsonDocument.Parse(body);
        string text = doc.RootElement.TryGetProperty("text", out var t) ? (t.GetString() ?? "") : "";
        string? lang = doc.RootElement.TryGetProperty("language", out var l) ? l.GetString() : null;
        return new WhisperTranscript(text.Trim(), lang);
    }
}
