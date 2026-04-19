using System;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Backtext.Helpers;
using Backtext.Models;
using NAudio.Wave;

namespace Backtext.Services;

/// <summary>
/// Text-to-Speech-Ausgabe für den "Simultan-Dolmetscher"-Modus.
/// Aktuell unterstützt: OpenAI TTS (POST /v1/audio/speech) mit MP3-Playback via NAudio.
/// </summary>
public sealed class TextToSpeechService
{
    private readonly AppSettings _settings;
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(60) };

    /// <summary>Buffer der zuletzt erzeugten MP3-Ausgabe (für Replay ohne neuen API-Call).</summary>
    private byte[]? _lastAudio;
    public bool HasLastAudio => _lastAudio != null && _lastAudio.Length > 0;

    public TextToSpeechService(AppSettings settings)
    {
        _settings = settings;
    }

    /// <summary>Erzeugt Audio aus dem Text und spielt es über das Standard-Wiedergabegerät ab.</summary>
    public async Task SpeakAsync(string text, CancellationToken ct)
    {
        if (_settings.TtsProvider == TtsSource.None)
            throw new InvalidOperationException("TTS ist deaktiviert (TtsProvider=None).");
        if (string.IsNullOrWhiteSpace(text)) return;

        byte[] audio = await SynthesizeAsync(text, ct);
        _lastAudio = audio;
        await PlayMp3Async(audio, ct);
    }

    /// <summary>
    /// Spielt die letzte synthetisierte Audio-Ausgabe erneut ab – ohne neuen API-Call.
    /// Wirft, wenn bisher noch nichts gesprochen wurde.
    /// </summary>
    public async Task ReplayLastAsync(CancellationToken ct)
    {
        if (!HasLastAudio)
            throw new InvalidOperationException("Keine vorherige Sprachausgabe im Puffer.");
        DiagnosticLog.Write($"TTS Replay ({_lastAudio!.Length} bytes)");
        await PlayMp3Async(_lastAudio, ct);
    }

    private record TtsEndpoint(string Label, string Url, string Model, string Voice, string? AuthHeader);

    private TtsEndpoint ResolveEndpoint()
    {
        switch (_settings.TtsProvider)
        {
            case TtsSource.OpenAi:
                if (string.IsNullOrWhiteSpace(_settings.OpenAiApiKey))
                    throw new InvalidOperationException(
                        "OpenAI TTS braucht einen API-Key (gleiches Feld wie für Whisper/Chat).");
                return new(
                    "OpenAI",
                    "https://api.openai.com/v1/audio/speech",
                    string.IsNullOrWhiteSpace(_settings.OpenAiTtsModel) ? "gpt-4o-mini-tts" : _settings.OpenAiTtsModel,
                    string.IsNullOrWhiteSpace(_settings.OpenAiTtsVoice) ? "alloy" : _settings.OpenAiTtsVoice,
                    _settings.OpenAiApiKey);

            case TtsSource.Custom:
                var baseUrl = string.IsNullOrWhiteSpace(_settings.CustomTtsBaseUrl)
                    ? throw new InvalidOperationException("Custom-TTS: Base-URL fehlt.")
                    : _settings.CustomTtsBaseUrl.TrimEnd('/');
                return new(
                    "Custom (self-hosted)",
                    baseUrl + "/v1/audio/speech",
                    string.IsNullOrWhiteSpace(_settings.CustomTtsModel) ? "tts-1" : _settings.CustomTtsModel,
                    string.IsNullOrWhiteSpace(_settings.CustomTtsVoice) ? "alloy" : _settings.CustomTtsVoice,
                    string.IsNullOrWhiteSpace(_settings.CustomTtsApiKey) ? null : _settings.CustomTtsApiKey);

            default:
                throw new InvalidOperationException($"Unbekannter TTS-Provider: {_settings.TtsProvider}");
        }
    }

    private async Task<byte[]> SynthesizeAsync(string text, CancellationToken ct)
    {
        var ep = ResolveEndpoint();

        var payload = new
        {
            model = ep.Model,
            input = text,
            voice = ep.Voice,
            response_format = "mp3",
        };
        var json = JsonSerializer.Serialize(payload);

        using var req = new HttpRequestMessage(HttpMethod.Post, ep.Url)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
        if (ep.AuthHeader != null)
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ep.AuthHeader);

        DiagnosticLog.Write($"TTS {ep.Label} → {ep.Url} (model={ep.Model}, voice={ep.Voice}, chars={text.Length})");
        var sw = System.Diagnostics.Stopwatch.StartNew();

        using var resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode)
        {
            var err = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            throw new InvalidOperationException($"TTS {ep.Label} Fehler {(int)resp.StatusCode}: {err}");
        }

        byte[] audio = await resp.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
        sw.Stop();
        DiagnosticLog.Write($"TTS {ep.Label} HTTP 200 in {sw.Elapsed.TotalSeconds:F1}s, audio={audio.Length} bytes");
        return audio;
    }

    /// <summary>Spielt MP3-Bytes über das Default-Audio-Device ab. Kehrt zurück, wenn Wiedergabe durch oder abgebrochen.</summary>
    private static async Task PlayMp3Async(byte[] mp3, CancellationToken ct)
    {
        await Task.Run(() =>
        {
            using var ms = new MemoryStream(mp3);
            using var reader = new Mp3FileReader(ms);
            using var outDevice = new WaveOutEvent();
            outDevice.Init(reader);
            outDevice.Play();

            while (outDevice.PlaybackState == PlaybackState.Playing)
            {
                if (ct.IsCancellationRequested)
                {
                    try { outDevice.Stop(); } catch { }
                    break;
                }
                Thread.Sleep(80);
            }
        }, ct).ConfigureAwait(false);
    }
}
