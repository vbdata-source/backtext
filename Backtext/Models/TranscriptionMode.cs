namespace Backtext.Models;

/// <summary>
/// Modi, die über Hotkeys ausgelöst werden.
/// Jeder Modus hat eine Stufe Post-Processing (außer Raw) + Insertion-Strategie.
/// </summary>
public enum TranscriptionMode
{
    /// <summary>1:1-Transkription, keinerlei GPT-Bearbeitung.</summary>
    Raw,

    /// <summary>Formellen Mail-Text aus gesprochenem Gedanken schreiben.</summary>
    MailRewrite,

    /// <summary>Humorvolle, deeskalierend-ironische Umformulierung wütender Sprachnachrichten.</summary>
    RageMode,

    /// <summary>Bullet Points + Action Items aus einem Monolog.</summary>
    MeetingNotes,

    /// <summary>Deutsch ↔ Englisch Übersetzung (Sprache automatisch erkennen).</summary>
    TranslateDeEn,

    /// <summary>JSDoc/Docstring/Inline-Kommentar aus Erklärung.</summary>
    CodeComment,

    /// <summary>
    /// Keine Transkription – spielt stattdessen die zuletzt erzeugte TTS-Ausgabe noch einmal ab.
    /// Semantisch keine Transkription, aber im selben Hotkey-Framework organisiert.
    /// </summary>
    ReplayLastAudio,

    /// <summary>Kopiert die zuletzt erzeugte Textausgabe (nach Post-Processing) in die Zwischenablage.</summary>
    CopyLastText,
}

public static class TranscriptionModeExtensions
{
    public static string DisplayName(this TranscriptionMode mode) => mode switch
    {
        TranscriptionMode.Raw           => "Exakt (Raw)",
        TranscriptionMode.MailRewrite   => "Mail-Rewrite",
        TranscriptionMode.RageMode      => "Rage-Mode",
        TranscriptionMode.MeetingNotes  => "Meeting-Notes",
        TranscriptionMode.TranslateDeEn => "Übersetzung DE ↔ EN",
        TranscriptionMode.CodeComment   => "Code-Kommentar",
        TranscriptionMode.ReplayLastAudio => "🔊 Letzte Ausgabe wiederholen",
        TranscriptionMode.CopyLastText    => "📋 Letzten Text kopieren",
        _ => mode.ToString()
    };
}
