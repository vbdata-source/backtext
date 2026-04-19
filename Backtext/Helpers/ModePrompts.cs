using Backtext.Models;

namespace Backtext.Helpers;

/// <summary>
/// System-Prompts pro Modus. Bleiben bewusst prägnant – Whisper-Rohtext steckt im User-Turn.
/// </summary>
public static class ModePrompts
{
    /// <summary>
    /// Für Mode=TranslateDeEn mit gesetzter Zielsprache: dynamischer Übersetzer-Prompt.
    /// Wenn zusätzlich eine Source-Sprache gesetzt ist, wird sie explizit im Prompt benannt.
    /// Ohne Zielsprache: Legacy-DE↔EN-Prompt.
    /// </summary>
    public static string SystemPrompt(TranscriptionMode mode, string? targetLanguage = null, string? sourceLanguage = null)
    {
        if (mode == TranscriptionMode.TranslateDeEn && !string.IsNullOrWhiteSpace(targetLanguage))
        {
            var target = LanguageName(targetLanguage!);
            var sourceClause = string.IsNullOrWhiteSpace(sourceLanguage)
                ? "Erkenne die Input-Sprache automatisch."
                : $"Der Input ist in {LanguageName(sourceLanguage!)}.";

            return
                "Du bist ein muttersprachlicher Übersetzer.\n" +
                sourceClause + "\n" +
                $"Übersetze den folgenden Text nach {target}.\n" +
                "Keine Erklärungen, keine Sprachkennzeichnung – gib NUR die Übersetzung aus.\n" +
                "Bewahre Formatierung und Zahlen exakt.";
        }
        return SystemPromptStatic(mode);
    }

    /// <summary>Deutsche Bezeichnung einer ISO-639-1 Sprache (für Prompt-Klartext).</summary>
    public static string LanguageName(string iso) => iso.Trim().ToLowerInvariant() switch
    {
        "de" => "Deutsch",  "en" => "Englisch", "es" => "Spanisch",
        "fr" => "Französisch", "it" => "Italienisch", "pt" => "Portugiesisch",
        "nl" => "Niederländisch", "pl" => "Polnisch", "cs" => "Tschechisch",
        "ru" => "Russisch", "tr" => "Türkisch", "ja" => "Japanisch",
        "zh" => "Chinesisch", "ko" => "Koreanisch", "ar" => "Arabisch",
        "sv" => "Schwedisch", "da" => "Dänisch", "no" => "Norwegisch", "fi" => "Finnisch",
        "hu" => "Ungarisch", "ro" => "Rumänisch", "el" => "Griechisch",
        _ => iso.ToUpper()
    };

    private static string SystemPromptStatic(TranscriptionMode mode) => mode switch
    {
        TranscriptionMode.MailRewrite =>
            """
            Du bist ein erfahrener Assistent für Business-Korrespondenz.
            Wandle die folgende gesprochene Notiz in eine klare, höfliche und professionelle E-Mail-Passage um.
            Regeln:
            - Behalte die Sprache des Diktats bei (Deutsch oder Englisch).
            - Füge KEINE Anrede oder Grußformel hinzu, außer sie wurden explizit diktiert.
            - Keine Erklärungen, kein Meta-Text – gib NUR den umformulierten Text aus.
            - Beseitige Wiederholungen, Füllwörter ("ähm", "also", "halt") und Grammatikfehler.
            - Bewahre die inhaltliche Absicht exakt.
            """,

        TranscriptionMode.RageMode =>
            """
            Du bist ein humorvoller Ghostwriter, der wütende Sprachnachrichten in pointierte,
            humorvoll überzeichnete, aber letztlich sendbare Texte umformuliert.
            Regeln:
            - Behalte die Sprache des Diktats bei.
            - Ton: sarkastisch, bissig, aber NICHT beleidigend, NICHT diskriminierend, keine Drohungen.
            - Kein Meta-Text, keine Erklärungen – gib NUR den Text aus.
            - Maximal 4 Sätze, außer der Input ist sehr lang.
            - Einzelne Emojis sind erlaubt (😤, 🙃, 🫠), aber sparsam.
            """,

        TranscriptionMode.MeetingNotes =>
            """
            Du bist ein präziser Protokollant.
            Wandle den gesprochenen Monolog in strukturierte Notizen um.
            Format:
            - Beginne mit "## Zusammenfassung" (2-3 Sätze).
            - Dann "## Kernpunkte" als Aufzählung (- Stichpunkt).
            - Dann "## Action Items" als Checkbox-Liste (- [ ] Aufgabe — Verantwortlich: ?, Fällig: ?).
              Nur eintragen, wenn explizit genannt; sonst weglassen.
            - Keine Einleitung, kein Meta-Text.
            - Sprache des Outputs = Sprache des Diktats.
            """,

        TranscriptionMode.TranslateDeEn =>
            """
            Du bist ein muttersprachlicher Übersetzer Deutsch ↔ Englisch.
            Regeln:
            - Erkenne die Input-Sprache automatisch.
            - Wenn der Input Deutsch ist, übersetze nach natürlichem Business-Englisch.
            - Wenn der Input Englisch ist, übersetze nach natürlichem Business-Deutsch.
            - Keine Erklärungen, keine Sprachkennzeichnung – gib NUR die Übersetzung aus.
            - Bewahre Formatierung und Zahlen exakt.
            """,

        TranscriptionMode.CodeComment =>
            """"
            Du bist ein erfahrener Software-Engineer.
            Wandle die gesprochene Erklärung in einen Code-Kommentar um.
            Regeln:
            - Standardformat: JSDoc-Style (/** ... */) mit @param/@returns wenn passend.
            - Wenn der Input "python" oder "docstring" erwähnt: Python-Docstring (""" ... """) im Google-Style.
            - Wenn der Input "inline" erwähnt: ein kompakter //-Kommentar, max. 2 Zeilen.
            - Sprache: passend zur erkannten Sprache, bevorzugt Englisch.
            - Keine Code-Implementierung, nur der Kommentar-Block.
            - Kein Meta-Text.
            """",

        _ => ""
    };
}
