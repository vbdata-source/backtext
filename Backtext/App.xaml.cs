using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using Backtext.Helpers;
using Backtext.Models;
using Backtext.Services;
using Backtext.Views;

namespace Backtext;

public partial class App : Application
{
    public static AppSettings Settings { get; private set; } = new();
    public static HotkeyService? Hotkeys { get; private set; }
    public static AudioRecordingService? Recorder { get; private set; }
    public static TranscriptionService? Transcription { get; private set; }
    public static PostProcessingService? PostProcessor { get; private set; }
    public static TextToSpeechService? Tts { get; private set; }
    public static TextInsertionService? Inserter { get; private set; }
    public static HistoryService? History { get; private set; }
    public static TrayIconService? Tray { get; private set; }
    public static OverlayWindow? Overlay { get; private set; }
    public static WorkflowCoordinator? Coordinator { get; private set; }

    private async void OnStartup(object sender, StartupEventArgs e)
    {
        try
        {
            // Avoid multiple instances
            if (!SingleInstance.Acquire("Backtext.Singleton"))
            {
                MessageBox.Show("Backtext läuft bereits. Bitte nutze das Tray-Icon.",
                    "Backtext", MessageBoxButton.OK, MessageBoxImage.Information);
                Shutdown();
                return;
            }

            // Load settings
            Settings = SettingsService.Load();

            // Setup services
            History = new HistoryService();
            Recorder = new AudioRecordingService();
            Transcription = new TranscriptionService(Settings);
            PostProcessor = new PostProcessingService(Settings);
            Tts = new TextToSpeechService(Settings);
            Inserter = new TextInsertionService();

            // Overlay (floating mic widget)
            Overlay = new OverlayWindow();

            // Workflow: wires recorder + transcription + post-processing + insertion
            Coordinator = new WorkflowCoordinator(
                Settings, Recorder, Transcription, PostProcessor, Tts, Inserter, History, Overlay);

            DiagnosticLog.Reset("Backtext startet");

            // Hotkeys: will call Coordinator per registered mode
            Hotkeys = new HotkeyService();
            var hotkeyFailures = Hotkeys.RegisterAll(Settings, Coordinator);

            // Tray icon + menu
            Tray = new TrayIconService(
                onOpenSettings: ShowSettings,
                onOpenHistory: ShowHistory,
                onReplayLast:   () => _ = Coordinator!.ReplayLastAsync(),
                hasLastAudio:   () => Tts?.HasLastAudio == true,
                onCopyLastText: () => Coordinator!.CopyLastTextToClipboard(),
                hasLastText:    () => Coordinator?.HasLastText == true,
                onExit: () => { Shutdown(); });

            Tray.Show();

            if (hotkeyFailures.Count > 0)
            {
                var list = string.Join(", ", hotkeyFailures.Select(h => $"{h.Hotkey} ({h.Mode})"));
                Tray.Notify(
                    "Backtext – Hotkey-Konflikt",
                    $"Konnte nicht registrieren: {list}.\nVermutlich belegt eine andere App diese Kombinationen. In den Einstellungen andere Hotkeys wählen.",
                    System.Windows.Forms.ToolTipIcon.Warning);
                DiagnosticLog.Write($"Registrierung fehlgeschlagen bei: {list}");
            }

            // First-run: open settings if API key missing and hybrid/cloud is selected
            if (string.IsNullOrWhiteSpace(Settings.OpenAiApiKey) &&
                Settings.WhisperSource != WhisperSource.Local)
            {
                ShowSettings();
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Startfehler: {ex.Message}\n\n{ex.StackTrace}",
                "Backtext", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown();
        }
    }

    private void OnExit(object sender, ExitEventArgs e)
    {
        try { Hotkeys?.Dispose(); } catch { }
        try { Tray?.Dispose(); } catch { }
        try { Recorder?.Dispose(); } catch { }
        try { Overlay?.Close(); } catch { }
        SingleInstance.Release();
    }

    public static void ShowSettings()
    {
        Current.Dispatcher.Invoke(() =>
        {
            var existing = System.Linq.Enumerable.OfType<MainWindow>(Current.Windows).FirstOrDefault();
            if (existing != null)
            {
                existing.Activate();
                return;
            }

            var win = new MainWindow();
            win.Show();
        });
    }

    public static void ShowHistory()
    {
        Current.Dispatcher.Invoke(() =>
        {
            var existing = System.Linq.Enumerable.OfType<HistoryWindow>(Current.Windows).FirstOrDefault();
            if (existing != null)
            {
                existing.Activate();
                return;
            }

            var win = new HistoryWindow();
            win.Show();
        });
    }
}
