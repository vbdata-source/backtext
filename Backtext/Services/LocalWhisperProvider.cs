using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Wave;
using Whisper.net;

namespace Backtext.Services;

/// <summary>
/// Offline-Transkription via Whisper.net (bindings zu whisper.cpp).
/// Benötigt eine ggml-*.bin Modelldatei (z.B. ggml-small.bin, ggml-medium.bin).
/// </summary>
public sealed class LocalWhisperProvider : IWhisperProvider, IDisposable
{
    private readonly string _modelPath;
    private WhisperFactory? _factory;
    private readonly object _lock = new();

    public LocalWhisperProvider(string modelPath)
    {
        _modelPath = modelPath;
    }

    private WhisperFactory GetFactory()
    {
        lock (_lock)
        {
            if (_factory != null) return _factory;
            if (string.IsNullOrWhiteSpace(_modelPath) || !File.Exists(_modelPath))
                throw new InvalidOperationException(
                    $"Lokales Whisper-Modell nicht gefunden: '{_modelPath}'. " +
                    "Modell herunterladen (z.B. ggml-small.bin) und Pfad in den Einstellungen setzen.");

            _factory = WhisperFactory.FromPath(_modelPath);
            return _factory;
        }
    }

    public async Task<WhisperTranscript> TranscribeAsync(
        string wavPath, string? language, string? prompt, CancellationToken ct)
    {
        var factory = GetFactory();

        var builder = factory.CreateBuilder()
            .WithThreads(Math.Max(2, Environment.ProcessorCount / 2))
            .WithLanguage(string.IsNullOrWhiteSpace(language) ? "auto" : language!);

        if (!string.IsNullOrWhiteSpace(prompt)) builder = builder.WithPrompt(prompt);

        using var processor = builder.Build();

        // whisper.cpp will 16 kHz Mono PCM – Stream neu codieren, falls nötig.
        using var audioStream = ToWhisperStream(wavPath);

        var sb = new StringBuilder();
        string? detectedLang = language;

        await foreach (var segment in processor.ProcessAsync(audioStream))
        {
            if (ct.IsCancellationRequested) break;
            sb.Append(segment.Text);
        }

        return new WhisperTranscript(sb.ToString().Trim(), detectedLang);
    }

    private static Stream ToWhisperStream(string wavPath)
    {
        // whisper.cpp erwartet 16 kHz Mono PCM. Unsere eigene Aufnahme liefert das bereits,
        // aber wir stellen sicher, dass beliebige WAVs akzeptiert werden.
        using var reader = new AudioFileReader(wavPath);
        var targetFormat = new WaveFormat(16000, 16, 1);
        using var resampler = new MediaFoundationResampler(reader, targetFormat) { ResamplerQuality = 60 };

        var ms = new MemoryStream();
        WaveFileWriter.WriteWavFileToStream(ms, resampler);
        ms.Position = 0;
        return ms;
    }

    public void Dispose()
    {
        _factory?.Dispose();
        _factory = null;
    }
}
