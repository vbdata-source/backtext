# 🎙️ Backtext

> Speech-to-Text Overlay für Windows – diktiere direkt in jede beliebige Anwendung.

Backtext läuft als System-Tray-App im Hintergrund. Ein globaler Hotkey startet die Aufnahme, ein zweiter Druck stoppt sie, Whisper transkribiert, ein GPT-Modus formt den Text je nach Kontext um, und das Ergebnis wird in die gerade aktive Anwendung eingefügt – egal ob Outlook, VS Code, Slack-Web, WhatsApp Desktop oder ein Textfeld im Browser.

## Features

- **Hybrid Whisper** – OpenAI Cloud API *oder* lokal via `whisper.cpp` (Whisper.net), umschaltbar mit automatischem Fallback.
- **Sechs Modi** über eigene Hotkeys:
  - `Ctrl+Alt+F9` — **Exakt (Raw)**: 1:1-Transkription, ohne GPT.
  - `Ctrl+Alt+F10` — **Mail-Rewrite**: formelle, geschliffene E-Mail-Passage.
  - `Ctrl+Alt+F11` — **Rage-Mode**: humorvoll-sarkastische Umformulierung wütender Nachrichten.
  - `Ctrl+Alt+F12` — **Meeting-Notes**: strukturierte Zusammenfassung mit Action Items.
  - `Ctrl+Alt+F8` — **Übersetzung DE ↔ EN** (Sprache wird auto-erkannt).
  - `Ctrl+Alt+F7` — **Code-Kommentar**: JSDoc/Docstring/Inline aus Erklärung.
- **VAD (Voice Activity Detection)** stoppt automatisch nach 1,5 s Stille.
- **Schwebendes Overlay** mit Live-Pegel rechts unten am Bildschirmrand.
- **Akustisches Feedback** beim Start/Stop.
- **Smart Insertion**: Kurztexte via Keystroke-Simulation (Clipboard bleibt unangetastet), Langtexte via Clipboard-Paste mit automatischem Backup/Restore des vorigen Inhalts.
- **Custom Vocabulary**: Eigennamen und Fachbegriffe werden als Whisper-Prompt mitgeschickt.
- **History** der letzten 50 Transkriptionen, mit Copy-Button pro Eintrag.
- **Privacy-Modus**: WAV wird sofort nach Transkription gelöscht.
- **Single-Instance-Lock**: nur eine Backtext-Instanz läuft gleichzeitig.

## Voraussetzungen

- Windows 10/11, 64 Bit
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) zum Bauen
- OpenAI API-Key *(optional, nur wenn Cloud-Whisper oder Post-Processing gewünscht)*
- Lokales Whisper-Modell *(optional)*: z. B. [ggml-small.bin](https://huggingface.co/ggerganov/whisper.cpp/tree/main) (~466 MB) oder `ggml-medium.bin` (~1.5 GB) für bessere Qualität.

## Build

```powershell
# Debug/Quick-Run
dotnet run --project Backtext

# Release-Build als Single-File-EXE (ca. 80 MB inkl. .NET Runtime)
pwsh .\build.ps1
```

Die fertige `Backtext.exe` liegt danach in `publish\Backtext.exe` – einfach auf Desktop/Autostart kopieren.

## Erstkonfiguration

Beim ersten Start öffnet sich das Settings-Fenster (wenn kein API-Key gesetzt ist):

1. **Whisper-Quelle** wählen (Hybrid empfohlen).
2. **OpenAI API-Key** einfügen (wird unter `%AppData%\Backtext\settings.json` gespeichert).
3. Optional **lokales Whisper-Modell** herunterladen und Pfad setzen.
4. **Hotkeys** anpassen (F-Tasten kollidieren selten mit Apps).
5. **Custom Vocabulary** pflegen (z. B. Firmennamen, Produktcodes, Fachbegriffe).
6. **Speichern** – Hotkeys werden sofort aktiv.

## Bedienung

1. Cursor in ein beliebiges Textfeld setzen (Outlook, VS Code, Browser, Chat …).
2. Gewünschten Hotkey drücken → Overlay „Aufnahme läuft" erscheint unten rechts.
3. Sprechen.
4. Erneut denselben (oder einen anderen!) Hotkey drücken → Aufnahme stoppt, Whisper transkribiert, GPT formt um, Text wird eingefügt.
   - Alternativ: einfach schweigen, VAD stoppt automatisch.

Der zuletzt gedrückte Hotkey gewinnt – du kannst also den Raw-Start drücken, es dir anders überlegen und zum Stoppen den Mail-Rewrite-Hotkey drücken, um den Text als formelle Mail einzufügen.

## Architektur (Kurz)

```
Hotkey (Win32 RegisterHotKey)
  └─> WorkflowCoordinator.ToggleAsync(mode)
        ├─ Start: AudioRecordingService  (NAudio, 16 kHz mono WAV)
        │           └─ VAD stoppt automatisch
        └─ Stop  : TranscriptionService
                     ├─ OpenAiWhisperProvider  (HTTPS multipart)
                     └─ LocalWhisperProvider   (Whisper.net / whisper.cpp)
                   └─> PostProcessingService   (Chat Completions, Modi-Prompts)
                       └─> TextInsertionService (Clipboard+V  /  SendInput)
                           └─> HistoryService
```

## Konfigurationsdatei

`%AppData%\Backtext\settings.json` – kann auch manuell editiert werden (Enums als Strings).

## Troubleshooting

| Problem | Lösung |
|---|---|
| Hotkey tut nichts | Andere App blockiert ihn. Wähle einen anderen Hotkey. |
| „Whisper API Fehler 401" | API-Key prüfen oder auf lokalen Whisper umschalten. |
| Text wird doppelt eingefügt | Tasten-Wiederholung. Stelle sicher, dass `MOD_NOREPEAT` greift (ab Win 10 Standard). |
| Lokales Modell nicht gefunden | Pfad zu `ggml-*.bin` in den Einstellungen setzen. |
| Audio-Pegel bleibt 0 | Falsches Mikro ausgewählt oder kein Zugriff auf Mikrofon (Win-Privacy-Einstellungen). |

## Lizenz

MIT
