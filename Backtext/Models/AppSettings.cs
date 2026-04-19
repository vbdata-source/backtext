using System.Collections.Generic;

namespace Backtext.Models;

public enum WhisperSource
{
    OpenAi,
    Local,
    /// <summary>Selbst-gehosteter OpenAI-kompatibler Endpunkt (z. B. faster-whisper-server auf Hetzner).</summary>
    Hetzner,
    HybridPreferOpenAi,
    HybridPreferLocal,
    /// <summary>Hetzner primär, bei Fehler Fallback auf OpenAI-Cloud.</summary>
    HybridPreferHetzner,
}

public enum InsertionStrategy { ClipboardPaste, KeystrokeSim, Auto }

public enum ChatSource
{
    OpenAi,
    /// <summary>Lokaler Ollama-Daemon (standardmäßig http://localhost:11434).</summary>
    OllamaLocal,
    /// <summary>Remote-Ollama (self-hosted), OpenAI-kompatibles /v1/chat/completions.</summary>
    OllamaRemote,
}

public enum TtsSource
{
    None,
    /// <summary>OpenAI Text-to-Speech über https://api.openai.com/v1/audio/speech.</summary>
    OpenAi,
    /// <summary>Self-hosted OpenAI-kompatibler TTS-Endpoint (z. B. openedai-speech mit Piper/Kokoro).</summary>
    Custom,
}

public class HotkeyBinding
{
    public TranscriptionMode Mode { get; set; }
    public string Hotkey { get; set; } = ""; // e.g. "Ctrl+Alt+F9"
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Nur relevant bei Mode = TranslateDeEn: ISO-639-1 Code der Zielsprache (z. B. "en", "es", "fr").
    /// Leer/null = Legacy-Verhalten "DE↔EN Auto" (Input-Sprache wird invertiert).
    /// </summary>
    public string? TargetLanguage { get; set; }

    /// <summary>
    /// Nur relevant bei Mode = TranslateDeEn: ISO-639-1 Code der Eingabesprache.
    /// Leer/null = Whisper erkennt die Sprache automatisch / nutzt PreferredLanguage aus Settings.
    /// Nützlich, wenn ein fremdsprachiger Nutzer konsistent in seiner Muttersprache sprechen will.
    /// </summary>
    public string? SourceLanguage { get; set; }

    /// <summary>Wenn true: nach Post-Processing wird das Ergebnis als Audio ausgegeben (TTS) statt als Text eingefügt.</summary>
    public bool SpeakOutput { get; set; }
}

public class AppSettings
{
    // --- Whisper / Provider ---
    public WhisperSource WhisperSource { get; set; } = WhisperSource.HybridPreferOpenAi;
    public string OpenAiApiKey { get; set; } = "";
    public string OpenAiWhisperModel { get; set; } = "whisper-1"; // alt: gpt-4o-mini-transcribe
    public string OpenAiChatModel { get; set; } = "gpt-4o-mini";
    public string LocalWhisperModelPath { get; set; } = ""; // Pfad zur ggml-*.bin

    // --- Custom / Hetzner Endpoint (OpenAI-kompatibel) ---
    public string HetznerBaseUrl { get; set; } = "https://whisper.vbdata-cloud.at";
    public string HetznerModel   { get; set; } = "large-v3";
    public string HetznerApiKey  { get; set; } = ""; // optional – nur wenn Endpoint Auth verlangt

    // --- Chat / Post-Processing ---
    public ChatSource ChatSource { get; set; } = ChatSource.OpenAi;
    public string OllamaLocalBaseUrl  { get; set; } = "http://localhost:11434";
    public string OllamaRemoteBaseUrl { get; set; } = "https://ollama.vbdata-cloud.at";
    public string OllamaModel         { get; set; } = "qwen2.5:7b";
    public string OllamaApiKey        { get; set; } = ""; // optional (z. B. bei Reverse-Proxy mit Auth)

    // --- Text-to-Speech (optional, für Simultan-Dolmetscher-Modus) ---
    public TtsSource TtsProvider   { get; set; } = TtsSource.None;
    public string OpenAiTtsModel   { get; set; } = "gpt-4o-mini-tts";
    public string OpenAiTtsVoice   { get; set; } = "alloy";

    // Custom TTS – self-hosted OpenAI-kompatibel (z. B. openedai-speech auf Hetzner)
    public string CustomTtsBaseUrl { get; set; } = "https://tts.vbdata-cloud.at";
    public string CustomTtsModel   { get; set; } = "tts-1";
    public string CustomTtsVoice   { get; set; } = "alloy";
    public string CustomTtsApiKey  { get; set; } = ""; // optional

    public string PreferredLanguage { get; set; } = "de";    // auto erkennen wenn leer

    // --- Insertion ---
    public InsertionStrategy DefaultInsertion { get; set; } = InsertionStrategy.Auto;

    // --- Audio ---
    public int InputSampleRateHz { get; set; } = 16000;
    /// <summary>WaveIn-DeviceNumber. null = System-Default (WinMM -1).</summary>
    public int? InputDeviceNumber { get; set; }
    public bool EnableVad { get; set; } = true;
    public int VadSilenceTimeoutMs { get; set; } = 1500;  // Auto-Stop nach Stille
    public int MaxRecordingSeconds { get; set; } = 120;
    public bool PlayFeedbackSound { get; set; } = true;

    // --- Privacy ---
    public bool DeleteAudioAfterTranscription { get; set; } = true;
    public bool ShowOverlay { get; set; } = true;

    // --- History ---
    public int HistoryMaxEntries { get; set; } = 50;

    // --- Custom vocabulary (wird als Whisper-Prompt verwendet) ---
    public List<string> CustomVocabulary { get; set; } = new();

    // --- Hotkeys ---
    public List<HotkeyBinding> Hotkeys { get; set; } = new()
    {
        new() { Mode = TranscriptionMode.Raw,           Hotkey = "Ctrl+Alt+F9"  },
        new() { Mode = TranscriptionMode.MailRewrite,   Hotkey = "Ctrl+Alt+F10" },
        new() { Mode = TranscriptionMode.RageMode,      Hotkey = "Ctrl+Alt+F11" },
        new() { Mode = TranscriptionMode.MeetingNotes,  Hotkey = "Ctrl+Alt+F12" },
        new() { Mode = TranscriptionMode.TranslateDeEn, Hotkey = "Ctrl+Alt+F8"  },
        new() { Mode = TranscriptionMode.CodeComment,   Hotkey = "Ctrl+Alt+F7"  },
    };
}
