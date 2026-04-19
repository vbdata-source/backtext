using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using Backtext.Models;
using Backtext.Services;
using Microsoft.Win32;

namespace Backtext;

public partial class MainWindow : Window
{
    /// <summary>Standard-Modi (ohne Translate – das hat einen eigenen Tab).</summary>
    public class HotkeyRowVm : INotifyPropertyChanged
    {
        public TranscriptionMode Mode { get; set; }
        public string DisplayName => Mode.DisplayName();

        private string _hotkey = "";
        public string Hotkey
        {
            get => _hotkey;
            set { _hotkey = value; OnPropertyChanged(); }
        }

        private bool _enabled = true;
        public bool Enabled
        {
            get => _enabled;
            set { _enabled = value; OnPropertyChanged(); }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged([CallerMemberName] string? name = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    /// <summary>Eine Übersetzungs-Zeile mit Source-/Zielsprache, Hotkey, optionalem TTS.</summary>
    public class TranslationRowVm : INotifyPropertyChanged
    {
        private string _sourceLanguage = "";
        public string SourceLanguage
        {
            get => _sourceLanguage;
            set { _sourceLanguage = value; OnPropertyChanged(); OnPropertyChanged(nameof(DisplayLabel)); }
        }

        private string _targetLanguage = "";
        public string TargetLanguage
        {
            get => _targetLanguage;
            set { _targetLanguage = value; OnPropertyChanged(); OnPropertyChanged(nameof(DisplayLabel)); }
        }

        private string _hotkey = "";
        public string Hotkey { get => _hotkey; set { _hotkey = value; OnPropertyChanged(); } }

        private bool _enabled = true;
        public bool Enabled { get => _enabled; set { _enabled = value; OnPropertyChanged(); } }

        private bool _speak;
        public bool SpeakOutput { get => _speak; set { _speak = value; OnPropertyChanged(); } }

        /// <summary>Anzeigename, automatisch aus Source + Target erzeugt.</summary>
        public string DisplayLabel
        {
            get
            {
                var target = string.IsNullOrWhiteSpace(_targetLanguage)
                    ? "DE ↔ EN Auto"
                    : Backtext.Helpers.ModePrompts.LanguageName(_targetLanguage);
                if (string.IsNullOrWhiteSpace(_sourceLanguage))
                    return $"→ {target}";
                var src = Backtext.Helpers.ModePrompts.LanguageName(_sourceLanguage);
                return $"{src} → {target}";
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged([CallerMemberName] string? name = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    private readonly ObservableCollection<HotkeyRowVm>     _rows         = new();
    private readonly ObservableCollection<TranslationRowVm> _translations = new();

    public record LanguageOption(string Code, string DisplayName);

    /// <summary>Sprachen im Übersetzungs-Dropdown: ISO-Code + deutsche Klartextbezeichnung.
    /// Erster Eintrag ist "Auto DE↔EN" mit leerem Code (= Legacy).</summary>
    public static IReadOnlyList<LanguageOption> LanguageOptions { get; } = new[]
    {
        new LanguageOption("",   "Auto (DE ↔ EN)"),
        new LanguageOption("en", "Englisch (en)"),
        new LanguageOption("de", "Deutsch (de)"),
        new LanguageOption("es", "Spanisch (es)"),
        new LanguageOption("fr", "Französisch (fr)"),
        new LanguageOption("it", "Italienisch (it)"),
        new LanguageOption("pt", "Portugiesisch (pt)"),
        new LanguageOption("nl", "Niederländisch (nl)"),
        new LanguageOption("pl", "Polnisch (pl)"),
        new LanguageOption("cs", "Tschechisch (cs)"),
        new LanguageOption("ru", "Russisch (ru)"),
        new LanguageOption("tr", "Türkisch (tr)"),
        new LanguageOption("ja", "Japanisch (ja)"),
        new LanguageOption("zh", "Chinesisch (zh)"),
        new LanguageOption("ko", "Koreanisch (ko)"),
        new LanguageOption("ar", "Arabisch (ar)"),
        new LanguageOption("sv", "Schwedisch (sv)"),
        new LanguageOption("da", "Dänisch (da)"),
        new LanguageOption("no", "Norwegisch (no)"),
        new LanguageOption("fi", "Finnisch (fi)"),
        new LanguageOption("hu", "Ungarisch (hu)"),
        new LanguageOption("ro", "Rumänisch (ro)"),
        new LanguageOption("el", "Griechisch (el)"),
    };

    /// <summary>Welche Enum-Modi im normalen Hotkey-Tab angezeigt werden.</summary>
    private static readonly TranscriptionMode[] StandardModes =
    {
        TranscriptionMode.Raw,
        TranscriptionMode.MailRewrite,
        TranscriptionMode.RageMode,
        TranscriptionMode.MeetingNotes,
        TranscriptionMode.CodeComment,
        TranscriptionMode.ReplayLastAudio,
        TranscriptionMode.CopyLastText,
    };

    public MainWindow()
    {
        InitializeComponent();
        LoadFromSettings(App.Settings);
        HotkeysList.ItemsSource = _rows;
        TranslationsList.ItemsSource = _translations;
    }

    private void LoadFromSettings(AppSettings s)
    {
        CbMicDevice.ItemsSource = AudioRecordingService.ListDevices();
        CbMicDevice.SelectedValue = s.InputDeviceNumber ?? -1;

        CbWhisperSource.SelectedValue = s.WhisperSource.ToString();
        TbApiKey.Password = s.OpenAiApiKey;
        CbWhisperModel.Text = s.OpenAiWhisperModel;
        CbChatModel.Text = s.OpenAiChatModel;
        TbLocalModel.Text = s.LocalWhisperModelPath;
        TbHetznerUrl.Text = s.HetznerBaseUrl;
        TbHetznerModel.Text = s.HetznerModel;
        TbHetznerKey.Password = s.HetznerApiKey;
        TbLanguage.Text = s.PreferredLanguage;
        CbInsertion.SelectedValue = s.DefaultInsertion.ToString();

        CbChatSource.SelectedValue = s.ChatSource.ToString();
        TbOllamaLocal.Text = s.OllamaLocalBaseUrl;
        TbOllamaRemote.Text = s.OllamaRemoteBaseUrl;
        CbOllamaModel.Text = s.OllamaModel;
        TbOllamaKey.Password = s.OllamaApiKey;

        CbTtsProvider.SelectedValue = s.TtsProvider.ToString();
        CbTtsModel.Text = s.OpenAiTtsModel;
        CbTtsVoice.SelectedValue = s.OpenAiTtsVoice;
        TbCustomTtsUrl.Text = s.CustomTtsBaseUrl;
        TbCustomTtsModel.Text = s.CustomTtsModel;
        TbCustomTtsVoice.Text = s.CustomTtsVoice;
        TbCustomTtsKey.Password = s.CustomTtsApiKey;

        CkVad.IsChecked = s.EnableVad;
        CkSound.IsChecked = s.PlayFeedbackSound;
        CkOverlay.IsChecked = s.ShowOverlay;
        CkDelete.IsChecked = s.DeleteAudioAfterTranscription;

        TbSampleRate.Text = s.InputSampleRateHz.ToString();
        TbVadTimeout.Text = s.VadSilenceTimeoutMs.ToString();
        TbMaxSec.Text = s.MaxRecordingSeconds.ToString();
        TbHistoryMax.Text = s.HistoryMaxEntries.ToString();

        TbVocab.Text = string.Join(Environment.NewLine, s.CustomVocabulary ?? new());

        // Standard-Modi → Hotkeys-Tab
        _rows.Clear();
        foreach (var mode in StandardModes)
        {
            var existing = s.Hotkeys.FirstOrDefault(h => h.Mode == mode);
            _rows.Add(new HotkeyRowVm
            {
                Mode = mode,
                Hotkey = existing?.Hotkey ?? "",
                Enabled = existing?.Enabled ?? false,
            });
        }

        // Übersetzungen → Übersetzungen-Tab (alle Translate-Bindings)
        _translations.Clear();
        foreach (var b in s.Hotkeys.Where(h => h.Mode == TranscriptionMode.TranslateDeEn))
        {
            _translations.Add(new TranslationRowVm
            {
                TargetLanguage = b.TargetLanguage ?? "",
                SourceLanguage = b.SourceLanguage ?? "",
                Hotkey = b.Hotkey,
                Enabled = b.Enabled,
                SpeakOutput = b.SpeakOutput,
            });
        }
        // Falls gar keine Translate-Einträge existieren: Default-Zeile anbieten.
        if (_translations.Count == 0)
        {
            _translations.Add(new TranslationRowVm
            {
                SourceLanguage = "",
                TargetLanguage = "en",
                Hotkey = "Ctrl+Alt+F8",
                Enabled = true,
            });
        }
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        // Offenen Edit-Fokus erzwungen committen, sonst landen eben getippte/gewählte
        // ComboBox- oder TextBox-Werte nicht im View-Model (Default-Trigger ist LostFocus).
        if (System.Windows.Input.Keyboard.FocusedElement is System.Windows.FrameworkElement fe)
        {
            var expr = fe.GetBindingExpression(System.Windows.Controls.TextBox.TextProperty)
                    ?? fe.GetBindingExpression(System.Windows.Controls.ComboBox.TextProperty);
            expr?.UpdateSource();
        }

        var s = App.Settings;
        s.WhisperSource = Enum.Parse<WhisperSource>((string)CbWhisperSource.SelectedValue ?? nameof(WhisperSource.HybridPreferOpenAi));
        s.OpenAiApiKey = TbApiKey.Password;
        s.OpenAiWhisperModel = string.IsNullOrWhiteSpace(CbWhisperModel.Text) ? "whisper-1" : CbWhisperModel.Text.Trim();
        s.OpenAiChatModel = string.IsNullOrWhiteSpace(CbChatModel.Text) ? "gpt-4o-mini" : CbChatModel.Text.Trim();
        s.LocalWhisperModelPath = TbLocalModel.Text.Trim();
        s.HetznerBaseUrl = string.IsNullOrWhiteSpace(TbHetznerUrl.Text)
            ? HetznerWhisperProvider.DefaultBaseUrl
            : TbHetznerUrl.Text.Trim();
        s.HetznerModel = string.IsNullOrWhiteSpace(TbHetznerModel.Text)
            ? HetznerWhisperProvider.DefaultModel
            : TbHetznerModel.Text.Trim();
        s.HetznerApiKey = TbHetznerKey.Password;
        s.PreferredLanguage = TbLanguage.Text.Trim();
        s.DefaultInsertion = Enum.Parse<InsertionStrategy>((string)CbInsertion.SelectedValue ?? nameof(InsertionStrategy.Auto));

        s.ChatSource = Enum.Parse<ChatSource>((string)CbChatSource.SelectedValue ?? nameof(ChatSource.OpenAi));
        s.OllamaLocalBaseUrl = string.IsNullOrWhiteSpace(TbOllamaLocal.Text) ? "http://localhost:11434" : TbOllamaLocal.Text.Trim();
        s.OllamaRemoteBaseUrl = string.IsNullOrWhiteSpace(TbOllamaRemote.Text) ? "https://ollama.vbdata-cloud.at" : TbOllamaRemote.Text.Trim();
        s.OllamaModel = string.IsNullOrWhiteSpace(CbOllamaModel.Text) ? "qwen2.5:7b" : CbOllamaModel.Text.Trim();
        s.OllamaApiKey = TbOllamaKey.Password;

        s.TtsProvider = Enum.Parse<TtsSource>((string)CbTtsProvider.SelectedValue ?? nameof(TtsSource.None));
        s.OpenAiTtsModel = string.IsNullOrWhiteSpace(CbTtsModel.Text) ? "gpt-4o-mini-tts" : CbTtsModel.Text.Trim();
        s.OpenAiTtsVoice = (string?)CbTtsVoice.SelectedValue ?? s.OpenAiTtsVoice;
        s.CustomTtsBaseUrl = TbCustomTtsUrl.Text.Trim();
        s.CustomTtsModel = string.IsNullOrWhiteSpace(TbCustomTtsModel.Text) ? "tts-1" : TbCustomTtsModel.Text.Trim();
        s.CustomTtsVoice = string.IsNullOrWhiteSpace(TbCustomTtsVoice.Text) ? "alloy" : TbCustomTtsVoice.Text.Trim();
        s.CustomTtsApiKey = TbCustomTtsKey.Password;

        s.EnableVad = CkVad.IsChecked == true;
        s.PlayFeedbackSound = CkSound.IsChecked == true;
        s.ShowOverlay = CkOverlay.IsChecked == true;
        s.DeleteAudioAfterTranscription = CkDelete.IsChecked == true;

        if (CbMicDevice.SelectedValue is int dev)
            s.InputDeviceNumber = dev == -1 ? null : dev;

        if (int.TryParse(TbSampleRate.Text, out var sr) && sr >= 8000) s.InputSampleRateHz = sr;
        if (int.TryParse(TbVadTimeout.Text, out var vad) && vad >= 300) s.VadSilenceTimeoutMs = vad;
        if (int.TryParse(TbMaxSec.Text, out var mx) && mx >= 5) s.MaxRecordingSeconds = mx;
        if (int.TryParse(TbHistoryMax.Text, out var hm) && hm >= 1) s.HistoryMaxEntries = hm;

        s.CustomVocabulary = TbVocab.Text
            .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();

        // Standard-Modi + Übersetzungs-Zeilen zu einer gemeinsamen Hotkey-Liste mergen.
        var bindings = new List<HotkeyBinding>();
        foreach (var r in _rows.Where(r => !string.IsNullOrWhiteSpace(r.Hotkey)))
        {
            bindings.Add(new HotkeyBinding { Mode = r.Mode, Hotkey = r.Hotkey.Trim(), Enabled = r.Enabled });
        }
        foreach (var t in _translations.Where(t => !string.IsNullOrWhiteSpace(t.Hotkey)))
        {
            var target = (t.TargetLanguage ?? "").Trim();
            var source = (t.SourceLanguage ?? "").Trim();
            bindings.Add(new HotkeyBinding
            {
                Mode = TranscriptionMode.TranslateDeEn,
                Hotkey = t.Hotkey.Trim(),
                Enabled = t.Enabled,
                TargetLanguage = target.Length == 0 ? null : target,
                SourceLanguage = source.Length == 0 ? null : source,
                SpeakOutput = t.SpeakOutput,
            });
        }
        s.Hotkeys = bindings;

        SettingsService.Save(s);
        var failures = App.Hotkeys?.RegisterAll(s, App.Coordinator!) ?? new();

        if (failures.Count == 0)
        {
            App.Tray?.Notify("Backtext", "Einstellungen gespeichert. Hotkeys aktiv.");
        }
        else
        {
            var list = string.Join(", ", failures.Select(f => $"{f.Hotkey} ({f.Mode})"));
            App.Tray?.Notify(
                "Backtext – Hotkey-Konflikt",
                $"Konnte nicht registrieren: {list}. Andere Kombination in den Einstellungen wählen.",
                System.Windows.Forms.ToolTipIcon.Warning);
        }
        Close();
    }

    private void OnCancel(object sender, RoutedEventArgs e) => Close();

    private void OnBrowseLocalModel(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Whisper-Modelldatei wählen",
            Filter = "ggml model (*.bin)|*.bin|Alle Dateien (*.*)|*.*"
        };
        if (dlg.ShowDialog() == true) TbLocalModel.Text = dlg.FileName;
    }

    private void OnOpenSettingsFolder(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(SettingsService.SettingsDir);
            Process.Start(new ProcessStartInfo { FileName = SettingsService.SettingsDir, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Backtext");
        }
    }

    private void OnAddTranslation(object sender, RoutedEventArgs e)
    {
        _translations.Add(new TranslationRowVm
        {
            SourceLanguage = "",
            TargetLanguage = "",
            Hotkey = "",
            Enabled = true,
        });
    }

    private void OnRemoveTranslation(object sender, RoutedEventArgs e)
    {
        if (sender is Button b && b.Tag is TranslationRowVm row)
            _translations.Remove(row);
    }

    private async void OnTtsTest(object sender, RoutedEventArgs e)
    {
        var btn = sender as Button;
        if (btn != null) btn.IsEnabled = false;

        // Ephemere Settings nur für den Test – damit der User speichern nicht muss.
        var tmp = new AppSettings
        {
            TtsProvider = Enum.Parse<TtsSource>((string)CbTtsProvider.SelectedValue ?? nameof(TtsSource.None)),
            OpenAiApiKey = TbApiKey.Password,
            OpenAiTtsModel = string.IsNullOrWhiteSpace(CbTtsModel.Text) ? "gpt-4o-mini-tts" : CbTtsModel.Text.Trim(),
            OpenAiTtsVoice = (string?)CbTtsVoice.SelectedValue ?? "alloy",
            CustomTtsBaseUrl = TbCustomTtsUrl.Text.Trim(),
            CustomTtsModel = string.IsNullOrWhiteSpace(TbCustomTtsModel.Text) ? "tts-1" : TbCustomTtsModel.Text.Trim(),
            CustomTtsVoice = string.IsNullOrWhiteSpace(TbCustomTtsVoice.Text) ? "alloy" : TbCustomTtsVoice.Text.Trim(),
            CustomTtsApiKey = TbCustomTtsKey.Password,
        };

        if (tmp.TtsProvider == TtsSource.None)
        {
            TbTtsStatus.Text = "TTS-Provider ist 'Keiner' – nichts zum Testen.";
            if (btn != null) btn.IsEnabled = true;
            return;
        }
        if (tmp.TtsProvider == TtsSource.OpenAi && string.IsNullOrWhiteSpace(tmp.OpenAiApiKey))
        {
            TbTtsStatus.Text = "OpenAI API-Key fehlt (Tab 'Whisper').";
            if (btn != null) btn.IsEnabled = true;
            return;
        }
        if (tmp.TtsProvider == TtsSource.Custom && string.IsNullOrWhiteSpace(tmp.CustomTtsBaseUrl))
        {
            TbTtsStatus.Text = "Custom-TTS: Base-URL ist leer.";
            if (btn != null) btn.IsEnabled = true;
            return;
        }

        TbTtsStatus.Text = "Generiere Audio …";
        try
        {
            var svc = new TextToSpeechService(tmp);
            await svc.SpeakAsync(TbTtsTest.Text, default);
            TbTtsStatus.Text = "Audio abgespielt.";
        }
        catch (Exception ex)
        {
            TbTtsStatus.Text = $"Fehler: {ex.Message}";
        }
        if (btn != null) btn.IsEnabled = true;
    }

    private async void OnLoadOllamaModels(object sender, RoutedEventArgs e)
    {
        var btn = sender as Button;
        if (btn != null) btn.IsEnabled = false;

        var source = (string?)CbChatSource.SelectedValue ?? "OllamaRemote";
        var baseUrl = source == "OllamaLocal" ? TbOllamaLocal.Text.Trim() : TbOllamaRemote.Text.Trim();
        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            TbOllamaStatus.Text = "Keine Base-URL gesetzt.";
            if (btn != null) btn.IsEnabled = true;
            return;
        }

        TbOllamaStatus.Text = $"Lade Modelle von {baseUrl} …";
        try
        {
            using var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            if (!string.IsNullOrWhiteSpace(TbOllamaKey.Password))
                http.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", TbOllamaKey.Password);

            var url = baseUrl.TrimEnd('/') + "/api/tags";
            var json = await http.GetStringAsync(url);
            using var doc = System.Text.Json.JsonDocument.Parse(json);

            var names = new List<string>();
            if (doc.RootElement.TryGetProperty("models", out var models))
            {
                foreach (var m in models.EnumerateArray())
                {
                    var name = m.TryGetProperty("name", out var n) ? n.GetString() : null;
                    var family = "";
                    if (m.TryGetProperty("details", out var det) && det.TryGetProperty("family", out var fam))
                        family = fam.GetString() ?? "";
                    if (string.IsNullOrWhiteSpace(name)) continue;
                    if (family == "bert") continue;
                    names.Add(name);
                }
            }

            var current = CbOllamaModel.Text;
            CbOllamaModel.ItemsSource = names;
            CbOllamaModel.Text = !string.IsNullOrWhiteSpace(current) && names.Contains(current)
                ? current
                : names.FirstOrDefault() ?? current;

            TbOllamaStatus.Text = $"{names.Count} Chat-Modell(e) geladen.";
        }
        catch (Exception ex)
        {
            TbOllamaStatus.Text = $"Fehler: {ex.Message}";
        }
        if (btn != null) btn.IsEnabled = true;
    }

    private async void OnMicTest(object sender, RoutedEventArgs e)
    {
        var btn = sender as Button;
        if (btn != null) btn.IsEnabled = false;
        TbMicStatus.Text = "Teste Mikrofon … bitte 2 Sekunden sprechen.";

        int device = CbMicDevice.SelectedValue is int d ? d : -1;
        float peak = 0f;

        try
        {
            using var wave = new NAudio.Wave.WaveInEvent
            {
                WaveFormat = new NAudio.Wave.WaveFormat(16000, 16, 1),
                BufferMilliseconds = 50,
                DeviceNumber = device,
            };
            wave.DataAvailable += (_, args) =>
            {
                int bytes = args.BytesRecorded;
                if (bytes < 2) return;
                double sumSq = 0;
                int samples = bytes / 2;
                for (int i = 0; i < bytes; i += 2)
                {
                    short v = (short)(args.Buffer[i] | (args.Buffer[i + 1] << 8));
                    double n = v / 32768.0;
                    sumSq += n * n;
                }
                float rms = (float)Math.Sqrt(sumSq / samples);
                if (rms > peak) peak = rms;
            };
            wave.StartRecording();
            await System.Threading.Tasks.Task.Delay(2000);
            wave.StopRecording();
        }
        catch (Exception ex)
        {
            TbMicStatus.Text = $"Fehler: {ex.Message}";
            if (btn != null) btn.IsEnabled = true;
            return;
        }

        string verdict = peak switch
        {
            < 0.005f => "kein Signal (Mikro stumm / falsches Gerät?)",
            < 0.015f => "sehr leise – VAD stoppt evtl. zu früh",
            < 0.08f  => "OK",
            _        => "laut (top)"
        };
        TbMicStatus.Text = $"Peak-RMS: {peak:F3}  →  {verdict}";

        if (btn != null) btn.IsEnabled = true;
    }
}
