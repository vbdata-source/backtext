using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Wave;

namespace Backtext.Services;

/// <summary>
/// Nimmt Mikrofonaudio als 16 kHz / 16-bit / Mono auf – das Format, das Whisper am liebsten bekommt.
/// Unterstützt Start/Stop, manuelles Abbrechen und eine rudimentäre VAD (RMS-Schwellwert).
/// </summary>
public sealed class AudioRecordingService : IDisposable
{
    public record AudioDevice(int Number, string Name);

    /// <summary>
    /// Alle verfügbaren WaveIn-Eingabegeräte; beginnt mit einem "System-Standard"-Eintrag (-1).
    /// </summary>
    public static IReadOnlyList<AudioDevice> ListDevices()
    {
        var list = new List<AudioDevice> { new(-1, "System-Standard") };
        for (int i = 0; i < WaveInEvent.DeviceCount; i++)
        {
            try
            {
                var caps = WaveInEvent.GetCapabilities(i);
                list.Add(new AudioDevice(i, string.IsNullOrWhiteSpace(caps.ProductName) ? $"Gerät {i}" : caps.ProductName));
            }
            catch { list.Add(new AudioDevice(i, $"Gerät {i}")); }
        }
        return list;
    }

    private WaveInEvent? _waveIn;
    private WaveFileWriter? _writer;
    private string? _tempWavPath;
    private DateTime _startedAt;
    private readonly object _lock = new();
    private volatile bool _isRecording;

    // VAD state
    private DateTime _lastVoiceAt;
    private bool _vadEnabled;
    private int _vadSilenceTimeoutMs;
    private const double VadRmsThreshold = 0.015; // empirisch, 0..1

    /// <summary>Live-Pegel 0..1 pro ~20-40ms Audio-Chunk (für Waveform-Overlay).</summary>
    public event Action<float>? LevelChanged;

    /// <summary>Wird ausgelöst, wenn VAD automatisch stoppt oder Max-Länge erreicht ist.</summary>
    public event Action? AutoStopRequested;

    public bool IsRecording => _isRecording;
    public TimeSpan CurrentDuration => _isRecording ? DateTime.UtcNow - _startedAt : TimeSpan.Zero;

    public void Start(int sampleRate, int? deviceNumber, bool vadEnabled, int vadSilenceTimeoutMs, int maxSeconds)
    {
        lock (_lock)
        {
            if (_isRecording) return;

            _tempWavPath = Path.Combine(Path.GetTempPath(), $"backtext-{Guid.NewGuid():N}.wav");
            _vadEnabled = vadEnabled;
            _vadSilenceTimeoutMs = vadSilenceTimeoutMs;

            _waveIn = new WaveInEvent
            {
                WaveFormat = new WaveFormat(sampleRate, 16, 1),
                BufferMilliseconds = 30,
                // -1 = WinMM-Default (Windows-Standard-Mikrofon). Ohne das nimmt WaveInEvent
                // hart Gerät 0, was je nach Rechner ein stilles Device sein kann.
                DeviceNumber = deviceNumber ?? -1,
            };

            _writer = new WaveFileWriter(_tempWavPath, _waveIn.WaveFormat);
            _startedAt = DateTime.UtcNow;
            _lastVoiceAt = _startedAt;

            _waveIn.DataAvailable += (s, e) =>
            {
                try
                {
                    _writer?.Write(e.Buffer, 0, e.BytesRecorded);

                    // RMS-Level
                    float rms = ComputeRms(e.Buffer, e.BytesRecorded);
                    LevelChanged?.Invoke(rms);

                    if (rms > VadRmsThreshold)
                        _lastVoiceAt = DateTime.UtcNow;

                    // Auto-Stop-Checks
                    var elapsed = DateTime.UtcNow - _startedAt;
                    if (elapsed.TotalSeconds >= maxSeconds)
                    {
                        AutoStopRequested?.Invoke();
                        return;
                    }

                    if (_vadEnabled && (DateTime.UtcNow - _lastVoiceAt).TotalMilliseconds >= _vadSilenceTimeoutMs
                        && elapsed.TotalMilliseconds > 1500) // mind. 1.5s Recording
                    {
                        AutoStopRequested?.Invoke();
                    }
                }
                catch { /* swallow to keep audio thread alive */ }
            };

            _waveIn.RecordingStopped += (s, e) =>
            {
                try { _writer?.Flush(); } catch { }
                try { _writer?.Dispose(); } catch { }
                _writer = null;
            };

            _waveIn.StartRecording();
            _isRecording = true;
        }
    }

    /// <summary>Stoppt die Aufnahme und gibt den WAV-Pfad zurück.</summary>
    public async Task<string?> StopAsync()
    {
        string? path;
        lock (_lock)
        {
            if (!_isRecording) return null;
            _isRecording = false;
            try { _waveIn?.StopRecording(); } catch { }
            path = _tempWavPath;
        }

        // Recorder schließt Writer asynchron im RecordingStopped-Event, kurz warten
        await Task.Delay(120);

        try { _waveIn?.Dispose(); } catch { }
        _waveIn = null;
        return path;
    }

    /// <summary>Bricht die Aufnahme ab und löscht die Datei.</summary>
    public async Task CancelAsync()
    {
        var path = await StopAsync();
        if (path != null && File.Exists(path))
        {
            try { File.Delete(path); } catch { }
        }
    }

    private static float ComputeRms(byte[] buffer, int bytes)
    {
        if (bytes < 2) return 0f;
        double sumSq = 0;
        int samples = bytes / 2;
        for (int i = 0; i < bytes; i += 2)
        {
            short s = (short)(buffer[i] | (buffer[i + 1] << 8));
            double normalized = s / 32768.0;
            sumSq += normalized * normalized;
        }
        return (float)Math.Sqrt(sumSq / samples);
    }

    public void Dispose()
    {
        try { _waveIn?.Dispose(); } catch { }
        try { _writer?.Dispose(); } catch { }
    }
}
