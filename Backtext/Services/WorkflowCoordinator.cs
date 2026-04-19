using System;
using System.IO;
using System.Linq;
using System.Media;
using System.Threading;
using System.Threading.Tasks;
using Backtext.Helpers;
using Backtext.Models;
using Backtext.Views;

namespace Backtext.Services;

/// <summary>
/// Orchestriert einen Hotkey-Toggle: erst Start-Aufnahme, bei erneutem Druck Stop+Pipeline.
/// Die Pipeline: Whisper -> Post-Processing -> Text-Insertion -> History.
/// </summary>
public sealed class WorkflowCoordinator
{
    private readonly AppSettings _settings;
    private readonly AudioRecordingService _recorder;
    private readonly TranscriptionService _transcription;
    private readonly PostProcessingService _postProcessor;
    private readonly TextToSpeechService _tts;
    private readonly TextInsertionService _inserter;
    private readonly HistoryService _history;
    private readonly OverlayWindow _overlay;

    private TranscriptionMode _activeMode = TranscriptionMode.Raw;
    private string? _activeTargetLanguage;
    private string? _activeSourceLanguage;
    private bool _activeSpeakOutput;

    /// <summary>Zuletzt erfolgreich erzeugter Ausgabetext (nach Post-Processing), für nachträgliches Clipboard-Kopieren.</summary>
    private string? _lastOutputText;
    public bool HasLastText => !string.IsNullOrEmpty(_lastOutputText);
    private CancellationTokenSource? _cts;
    private readonly SemaphoreSlim _lock = new(1, 1);

    public WorkflowCoordinator(
        AppSettings settings,
        AudioRecordingService recorder,
        TranscriptionService transcription,
        PostProcessingService postProcessor,
        TextToSpeechService tts,
        TextInsertionService inserter,
        HistoryService history,
        OverlayWindow overlay)
    {
        _settings = settings;
        _recorder = recorder;
        _transcription = transcription;
        _postProcessor = postProcessor;
        _tts = tts;
        _inserter = inserter;
        _history = history;
        _overlay = overlay;

        _recorder.LevelChanged += level => _overlay.Dispatcher.BeginInvoke(() => _overlay.UpdateLevel(level));
        _recorder.AutoStopRequested += () =>
        {
            // Vom Audio-Thread auf UI-Dispatcher + dann in Pipeline.
            // AutoStop: nutzt den aktiven Modus und toggelt – ToggleAsync sorgt selbst für die Serialisierung.
            _ = App.Current.Dispatcher.InvokeAsync(async () =>
            {
                if (_recorder.IsRecording) await ToggleAsync(_activeMode, _activeTargetLanguage, _activeSpeakOutput, _activeSourceLanguage);
            });
        };
    }

    /// <summary>
    /// Hotkey pro Modus → toggelt Start/Stop. Wenn bereits in einem anderen Modus aufgenommen wird,
    /// wird der Modus beim Stop übernommen (der zuletzt gedrückte Hotkey gewinnt).
    /// </summary>
    public async Task ToggleAsync(TranscriptionMode mode, string? targetLanguage = null, bool speakOutput = false, string? sourceLanguage = null)
    {
        DiagnosticLog.Write($"ToggleAsync({mode}, source={sourceLanguage ?? "-"}, target={targetLanguage ?? "-"}, speak={speakOutput}) – isRecording={_recorder.IsRecording}");

        // Replay ist keine Aufnahme-Pipeline – direkt abspielen, Lock nicht nötig.
        if (mode == TranscriptionMode.ReplayLastAudio)
        {
            await ReplayLastAsync();
            return;
        }

        // Clipboard-Copy ebenso – synchrone Kurz-Action.
        if (mode == TranscriptionMode.CopyLastText)
        {
            CopyLastTextToClipboard();
            return;
        }

        await _lock.WaitAsync();
        try
        {
            if (!_recorder.IsRecording)
            {
                _activeTargetLanguage = targetLanguage;
                _activeSourceLanguage = sourceLanguage;
                _activeSpeakOutput = speakOutput;
                StartInternal(mode);
            }
            else
            {
                _activeMode = mode; // letzter Hotkey bestimmt Modus
                _activeTargetLanguage = targetLanguage;
                _activeSourceLanguage = sourceLanguage;
                _activeSpeakOutput = speakOutput;
                await FinishInternalAsync();
            }
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"ToggleAsync EXCEPTION: {ex}");
            throw;
        }
        finally { _lock.Release(); }
    }

    private void StartInternal(TranscriptionMode mode)
    {
        _activeMode = mode;
        _cts = new CancellationTokenSource();

        PlayCue(start: true);

        if (_settings.ShowOverlay)
        {
            DiagnosticLog.Write("Overlay.ShowRecording wird aufgerufen.");
            _overlay.ShowRecording(mode, _activeTargetLanguage, _activeSourceLanguage);
        }

        var devName = ResolveDeviceName(_settings.InputDeviceNumber);
        DiagnosticLog.Write($"Recorder.Start (device={_settings.InputDeviceNumber?.ToString() ?? "default"} '{devName}', sampleRate={_settings.InputSampleRateHz}, vad={_settings.EnableVad})");
        try
        {
            _recorder.Start(
                _settings.InputSampleRateHz,
                deviceNumber: _settings.InputDeviceNumber,
                _settings.EnableVad,
                _settings.VadSilenceTimeoutMs,
                _settings.MaxRecordingSeconds);
            DiagnosticLog.Write("Recorder gestartet.");
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Recorder.Start FEHLER: {ex.Message}");
            if (_settings.ShowOverlay) _overlay.HideWithMessage($"Audio-Fehler: {ex.Message}");
            throw;
        }
    }

    private async Task FinishInternalAsync()
    {
        string? wavPath = null;
        try
        {
            wavPath = await _recorder.StopAsync();
            PlayCue(start: false);

            if (_settings.ShowOverlay)
                _overlay.ShowProcessing();

            if (string.IsNullOrWhiteSpace(wavPath) || !File.Exists(wavPath))
            {
                if (_settings.ShowOverlay) _overlay.HideWithMessage("Keine Aufnahme gefunden.");
                return;
            }

            var started = DateTime.UtcNow;

            // --- Whisper (optional: Source-Sprache aus Hotkey überschreibt PreferredLanguage) ---
            var transcript = await _transcription.TranscribeAsync(wavPath, _cts!.Token, _activeSourceLanguage);
            if (string.IsNullOrWhiteSpace(transcript.Text))
            {
                if (_settings.ShowOverlay) _overlay.HideWithMessage("Nichts erkannt.");
                return;
            }

            // --- Post-Processing ---
            string processed;
            DiagnosticLog.Write($"Transkript-Länge: {transcript.Text.Length} Zeichen. Sprache: {transcript.Language ?? "-"}");
            try
            {
                processed = await _postProcessor.ProcessAsync(transcript.Text, _activeMode, _cts.Token, _activeTargetLanguage, _activeSourceLanguage);
                DiagnosticLog.Write($"Post-Processing OK ({_activeMode}, source={_activeSourceLanguage ?? "-"}, target={_activeTargetLanguage ?? "-"}): {processed.Length} Zeichen.");
            }
            catch (Exception ex) when (_activeMode != TranscriptionMode.Raw)
            {
                // Fallback: Raw einfügen, damit nichts verloren geht.
                processed = transcript.Text;
                DiagnosticLog.Write($"Post-Processing FEHLER ({_activeMode}): {ex.Message}");
                var hint = string.IsNullOrWhiteSpace(_settings.OpenAiApiKey)
                    ? $"Modus '{_activeMode.DisplayName()}' braucht einen OpenAI-Key. Eingefügt wurde der Rohtext."
                    : $"Post-Processing fehlgeschlagen: {ex.Message}";
                if (_settings.ShowOverlay) _overlay.HideWithMessage(hint);
                App.Tray?.Notify("Backtext – Post-Processing", hint, System.Windows.Forms.ToolTipIcon.Warning);
            }

            // Ausgabetext puffern (für CopyLastText-Action, unabhängig von Audio/Text-Zweig).
            _lastOutputText = processed;

            // --- Output: Audio (TTS) oder Text ---
            if (_activeSpeakOutput && _settings.TtsProvider != TtsSource.None)
            {
                try
                {
                    if (_settings.ShowOverlay) _overlay.ShowProcessing();
                    await _tts.SpeakAsync(processed, _cts.Token);
                    DiagnosticLog.Write($"TTS-Ausgabe OK ({processed.Length} Zeichen).");
                }
                catch (Exception ex)
                {
                    DiagnosticLog.Write($"TTS FEHLER: {ex.Message}");
                    if (_settings.ShowOverlay)
                        _overlay.HideWithMessage($"TTS fehlgeschlagen: {ex.Message}. Text eingefügt.");
                    App.Tray?.Notify("Backtext – TTS", $"TTS fehlgeschlagen, Text eingefügt. ({ex.Message})",
                        System.Windows.Forms.ToolTipIcon.Warning);
                    await _inserter.InsertAsync(processed, _settings.DefaultInsertion, _activeMode);
                }
            }
            else
            {
                if (_activeSpeakOutput && _settings.TtsProvider == TtsSource.None)
                {
                    // Audio gewünscht, aber kein TTS-Provider konfiguriert → Hinweis + Text-Fallback.
                    App.Tray?.Notify("Backtext – TTS",
                        "Audio-Ausgabe gewünscht, aber TTS-Provider ist 'None'. In 'Sprachausgabe' konfigurieren.",
                        System.Windows.Forms.ToolTipIcon.Info);
                }
                await _inserter.InsertAsync(processed, _settings.DefaultInsertion, _activeMode);
            }

            // --- History ---
            var result = new TranscriptionResult(
                RawText: transcript.Text,
                ProcessedText: processed,
                Mode: _activeMode,
                Timestamp: DateTime.Now,
                Duration: DateTime.UtcNow - started,
                Language: transcript.Language);
            _history.Add(result, _settings.HistoryMaxEntries);

            if (_settings.ShowOverlay) _overlay.HideSoon();
        }
        catch (Exception ex)
        {
            if (_settings.ShowOverlay)
                _overlay.HideWithMessage($"Fehler: {ex.Message}");
        }
        finally
        {
            try
            {
                if (_settings.DeleteAudioAfterTranscription && wavPath != null && File.Exists(wavPath))
                    File.Delete(wavPath);
            }
            catch { }
        }
    }

    /// <summary>
    /// Öffentlicher Einstiegspunkt für den Replay (Tray-Menü, Hotkey).
    /// Fügt keinen Text ein, öffnet nur kurz das Overlay.
    /// </summary>
    public async Task ReplayLastAsync()
    {
        if (!_tts.HasLastAudio)
        {
            if (_settings.ShowOverlay)
                _overlay.HideWithMessage("Keine vorherige Sprachausgabe im Puffer.");
            App.Tray?.Notify("Backtext", "Keine vorherige Sprachausgabe zum Wiederholen vorhanden.",
                System.Windows.Forms.ToolTipIcon.Info);
            return;
        }

        try
        {
            if (_settings.ShowOverlay)
                _overlay.ShowRecording(TranscriptionMode.ReplayLastAudio);
            await _tts.ReplayLastAsync(default);
            if (_settings.ShowOverlay) _overlay.HideSoon();
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Replay FEHLER: {ex.Message}");
            if (_settings.ShowOverlay)
                _overlay.HideWithMessage($"Replay fehlgeschlagen: {ex.Message}");
        }
    }

    /// <summary>
    /// Kopiert den zuletzt erzeugten Ausgabetext in die Zwischenablage.
    /// Nützlich, wenn die Transkription ausgelöst wurde, während die fokussierte App
    /// kein Text-Eingabefeld hatte – oder man den Text nachträglich woandershin will.
    /// Thread-safe: switched auf den UI-Dispatcher (Clipboard braucht STA).
    /// </summary>
    public void CopyLastTextToClipboard()
    {
        var text = _lastOutputText;
        if (string.IsNullOrEmpty(text))
        {
            App.Tray?.Notify("Backtext", "Keine vorherige Textausgabe im Puffer.",
                System.Windows.Forms.ToolTipIcon.Info);
            if (_settings.ShowOverlay)
                _overlay.HideWithMessage("Kein Text im Puffer.");
            return;
        }

        App.Current.Dispatcher.Invoke(() =>
        {
            try
            {
                System.Windows.Clipboard.SetText(text);
                DiagnosticLog.Write($"Clipboard: letzten Text kopiert ({text.Length} Zeichen).");
                var preview = text.Length > 60 ? text.Substring(0, 57) + "…" : text;
                App.Tray?.Notify("Backtext", $"In Zwischenablage kopiert: {preview}");
                if (_settings.ShowOverlay)
                    _overlay.HideWithMessage("📋 Text in Zwischenablage.");
            }
            catch (Exception ex)
            {
                DiagnosticLog.Write($"Clipboard-Kopie FEHLER: {ex.Message}");
                App.Tray?.Notify("Backtext", $"Clipboard-Fehler: {ex.Message}",
                    System.Windows.Forms.ToolTipIcon.Warning);
            }
        });
    }

    public async Task CancelAsync()
    {
        _cts?.Cancel();
        await _recorder.CancelAsync();
        _overlay.HideWithMessage("Abgebrochen.");
    }

    private void PlayCue(bool start)
    {
        if (!_settings.PlayFeedbackSound) return;
        try
        {
            if (start) SystemSounds.Asterisk.Play();
            else       SystemSounds.Beep.Play();
        }
        catch { }
    }

    private static string ResolveDeviceName(int? number)
    {
        try
        {
            return AudioRecordingService.ListDevices()
                .FirstOrDefault(d => d.Number == (number ?? -1))?.Name
                ?? "unbekannt";
        }
        catch { return "unbekannt"; }
    }
}
