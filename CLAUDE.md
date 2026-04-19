# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Überblick

Backtext ist eine Windows-Tray-Anwendung für Speech-to-Text mit Hotkey-Steuerung: Aufnahme per globalem Hotkey, Transkription via OpenAI Whisper (Cloud) oder `whisper.cpp` (lokal), optionales GPT-Post-Processing je nach Modus, automatisches Einfügen in die gerade fokussierte Anwendung. Zielgruppe: Windows-Nutzer (10/11, x64), die in beliebigen Apps diktieren wollen, ohne dort explizit Speech-to-Text-Support zu brauchen.

## Tech-Stack

| Schicht | Wahl |
|---|---|
| Runtime | .NET 8 (`net8.0-windows`) |
| Sprache | C# (Nullable + ImplicitUsings enabled) |
| UI | WPF (`UseWPF`) mit WinForms-Interop (`UseWindowsForms`) für Tray-Icon und File-Dialoge |
| Target-OS | Windows 10/11 x64 |
| RID | `win-x64`, `SelfContained=true`, `PublishSingleFile=true`, `IncludeNativeLibrariesForSelfExtract=true` |

NuGet-Pakete (siehe `Backtext/Backtext.csproj`):
- **NAudio 2.2.1** – Mikrofonaufnahme (`WaveInEvent`), WAV-Writing (`WaveFileWriter`), Resampling (`MediaFoundationResampler`).
- **Whisper.net 1.5.0** – managed Bindings zu `whisper.cpp` für lokale Transkription.
- **Whisper.net.Runtime 1.5.0** – native `whisper.cpp`-Binaries, die beim Publish mitgepackt werden.

Externe HTTP-Abhängigkeiten (keine SDK): OpenAI REST-Endpunkte `POST /v1/audio/transcriptions` und `POST /v1/chat/completions`.

## Architektur

```
Hotkey (Win32 RegisterHotKey, MOD_NOREPEAT)
  │  HotkeyService (Backtext/Services/HotkeyService.cs)
  │  – message-only HwndSource, WM_HOTKEY
  ▼
WorkflowCoordinator.ToggleAsync(mode)   (Backtext/Services/WorkflowCoordinator.cs)
  │  – SemaphoreSlim serialisiert Start/Stop
  │  – last-hotkey-wins: beim Stop gilt der zuletzt gedrückte Modus
  │
  ├─ Start: AudioRecordingService (Backtext/Services/AudioRecordingService.cs)
  │         – NAudio WaveInEvent, 16 kHz / 16-bit / Mono WAV nach %TEMP%\backtext-*.wav
  │         – RMS-VAD (Threshold 0.015) + MaxRecordingSeconds → AutoStopRequested-Event
  │
  └─ Stop + Pipeline:
       TranscriptionService (Facade, Backtext/Services/TranscriptionService.cs)
         ├─ OpenAiWhisperProvider    (Backtext/Services/OpenAiWhisperProvider.cs)
         ├─ LocalWhisperProvider     (Backtext/Services/LocalWhisperProvider.cs, Whisper.net)
         └─ HetznerWhisperProvider   (Backtext/Services/HetznerWhisperProvider.cs, self-hosted OpenAI-kompat.)
            ▼
       PostProcessingService (Backtext/Services/PostProcessingService.cs)
         – überspringt Raw-Modus
         – SystemPrompt aus Helpers/ModePrompts.cs, Temperatur pro Modus hartcodiert
         – Chat-Endpoint via AppSettings.ChatSource: OpenAI | Ollama (lokal) | Ollama (remote)
           alle nutzen POST /v1/chat/completions (Ollama exponiert OpenAI-kompatibel)
            ▼
       TextInsertionService (Backtext/Services/TextInsertionService.cs)
         – ClipboardPaste (mit Backup/Restore) oder SendInput-Keystroke (Unicode)
            ▼
       HistoryService (Backtext/Services/HistoryService.cs)
         – ObservableCollection<TranscriptionResult>, FIFO auf HistoryMaxEntries
```

Begleitende Bausteine:
- `OverlayWindow` (`Backtext/Views/OverlayWindow.xaml`) – unten-rechts schwebendes Status-Widget mit Live-RMS-Pegel, aktualisiert via `Dispatcher.BeginInvoke` (der Audio-Thread feuert `LevelChanged`).
- `TrayIconService` (`Backtext/Services/TrayIconService.cs`) – WinForms `NotifyIcon`, Icon wird programmatisch in `BuildIcon()` gerendert (kein externer Asset-Pfad).
- `SingleInstance` (`Backtext/Helpers/SingleInstance.cs`) – benannter Mutex `"Backtext.Singleton"`.

Post-Processing-Fallback: schlägt ein Non-Raw-Modus bei `PostProcessingService.ProcessAsync` fehl, fügt `WorkflowCoordinator` den **Rohtext** ein (nichts geht verloren). Post-Processing braucht zwingend einen OpenAI-Key – `Raw`-Modus funktioniert auch ohne.

## Ordnerstruktur

```
Backtext.sln
build.ps1                        # dotnet publish-Wrapper
README.md
Backtext/
├─ App.xaml / App.xaml.cs        # WPF-Bootstrap, Service-Registry, ShutdownMode=OnExplicitShutdown
├─ MainWindow.xaml / .xaml.cs    # Einstellungen-Fenster (Tabs: Allgemein/Hotkeys/Vokabular/Erweitert)
├─ Backtext.csproj               # net8.0-windows, WPF+WinForms, publish-single-file
├─ Models/                       # Plain POCOs/Records/Enums (AppSettings, TranscriptionMode, TranscriptionResult)
├─ Services/                     # Gesamte Business-/Infrastruktur-Logik, inkl. IWhisperProvider
├─ Helpers/                      # Win32-Interop, Single-Instance-Mutex, statische ModePrompts
├─ Views/                        # Sekundär-Fenster: OverlayWindow, HistoryWindow
└─ Resources/                    # (zzt. leer – Icon wird programmatisch erzeugt)
```

## Service-Registry & Lifecycle

Es gibt **keinen DI-Container**. Alle Services hängen als `static`-Properties an `App` (`Backtext/App.xaml.cs`) und werden in `App.OnStartup` manuell verdrahtet. Konstruktor-Parameter reichen Abhängigkeiten durch (siehe `WorkflowCoordinator(...)`).

Initialisierungsreihenfolge in `OnStartup` – **unbedingt beibehalten**, sonst landen z. B. Hotkey-Events in einem nicht-verdrahteten Coordinator:

1. `SingleInstance.Acquire("Backtext.Singleton")` – bei `false` sofort `Shutdown()`.
2. `SettingsService.Load()` → `App.Settings` (Datei wird bei Erstaufruf angelegt).
3. `HistoryService` (liest nur von sich selbst).
4. `AudioRecordingService` (NAudio-Initialisierung, noch keine Aufnahme).
5. `TranscriptionService(Settings)` – Provider lazy.
6. `PostProcessingService(Settings)`.
7. `TextInsertionService`.
8. `OverlayWindow` (WPF-Fenster, noch nicht sichtbar).
9. `WorkflowCoordinator(...)` – verdrahtet `Recorder.LevelChanged` → Overlay, `AutoStopRequested` → `ToggleAsync`.
10. `HotkeyService` + `RegisterAll(Settings, Coordinator)` – registriert Win32-Hotkeys gegen ein HWND_MESSAGE-Window.
11. `TrayIconService` mit Callbacks `ShowSettings / ShowHistory / Shutdown` und `.Show()`.
12. Optionaler First-Run: `MainWindow`, falls `OpenAiApiKey` leer und `WhisperSource != Local`.

`OnExit` disposed in umgekehrter Reihenfolge (`Hotkeys`, `Tray`, `Recorder`, `Overlay`) und ruft `SingleInstance.Release()`.

**Wichtig**: Reihenfolge nicht ändern, ohne zu prüfen, ob betroffene Events (LevelChanged/AutoStopRequested/WM_HOTKEY) zum Zeitpunkt der Verdrahtung bereits feuern können. Neue Services vor dem `WorkflowCoordinator` einhängen, wenn er sie braucht.

## Konfiguration

- **Pfad**: `%AppData%\Backtext\settings.json` (ausgelesen via `Environment.SpecialFolder.ApplicationData`).
- **Reader/Writer**: `Backtext/Services/SettingsService.cs`. Verwendet `JsonSerializerOptions` mit `WriteIndented` und `JsonStringEnumConverter` – Enums werden als Strings persistiert, die Datei ist manuell editierbar.
- **Lade-Fallback**: bei Exception oder fehlender Datei → frische `AppSettings`-Instanz mit Defaults aus `Backtext/Models/AppSettings.cs`.

Wichtige Keys (vollständige Liste: `AppSettings`):

| Key | Typ | Default |
|---|---|---|
| `WhisperSource` | `OpenAi \| Local \| Hetzner \| HybridPreferOpenAi \| HybridPreferLocal \| HybridPreferHetzner` | `HybridPreferOpenAi` |
| `OpenAiApiKey` | `string` (Klartext!) | `""` |
| `OpenAiWhisperModel` | `string` | `"whisper-1"` |
| `OpenAiChatModel` | `string` | `"gpt-4o-mini"` |
| `LocalWhisperModelPath` | Pfad zu `ggml-*.bin` | `""` |
| `HetznerBaseUrl` | Base-URL des OpenAI-kompatiblen Custom-Endpoints (ohne `/v1/…`) | `"https://whisper.vbdata-cloud.at"` |
| `HetznerModel` | Modell-Name am Custom-Endpoint | `"large-v3"` |
| `HetznerApiKey` | optionaler Bearer-Token (leer = kein Auth-Header) | `""` |
| `ChatSource` | `OpenAi \| OllamaLocal \| OllamaRemote` – wählt den Chat-Endpoint für Post-Processing | `OpenAi` |
| `OllamaLocalBaseUrl` | Base-URL des lokalen Ollama-Daemons | `"http://localhost:11434"` |
| `OllamaRemoteBaseUrl` | Base-URL des self-hosted Ollama (OpenAI-kompatibles `/v1/chat/completions`) | `"https://ollama.vbdata-cloud.at"` |
| `OllamaModel` | Modell-Tag (siehe `/api/tags`) | `"qwen2.5:7b"` |
| `OllamaApiKey` | optional, nur wenn Reverse-Proxy Auth verlangt | `""` |
| `PreferredLanguage` | ISO 639-1, leer = auto | `"de"` |
| `DefaultInsertion` | `Auto \| ClipboardPaste \| KeystrokeSim` | `Auto` |
| `InputSampleRateHz` | int | `16000` |
| `EnableVad` / `VadSilenceTimeoutMs` / `MaxRecordingSeconds` | | `true` / `1500` / `120` |
| `DeleteAudioAfterTranscription` | bool | `true` |
| `ShowOverlay` | bool | `true` |
| `HistoryMaxEntries` | int | `50` |
| `CustomVocabulary` | `List<string>` – als Whisper-Prompt verkettet | `[]` |
| `Hotkeys` | `List<HotkeyBinding>` (Mode/Hotkey/Enabled) | siehe Modi-Tabelle |

## Modi

Definiert in `Backtext/Models/TranscriptionMode.cs`. System-Prompts in `Backtext/Helpers/ModePrompts.cs`. Temperaturen im `switch` in `PostProcessingService.ProcessAsync`.

| Modus | Default-Hotkey | Verhalten | Temperatur | System-Prompt |
|---|---|---|---|---|
| `Raw` | `Ctrl+Alt+F9` | 1:1-Transkription, kein GPT, kein Key nötig | – | – |
| `MailRewrite` | `Ctrl+Alt+F10` | Geschliffene Mail-Passage, Sprache bleibt | 0.3 | `ModePrompts.cs` |
| `RageMode` | `Ctrl+Alt+F11` | Sarkastisch-pointierte Umformulierung | 0.9 | `ModePrompts.cs` |
| `MeetingNotes` | `Ctrl+Alt+F12` | Markdown mit `## Zusammenfassung/Kernpunkte/Action Items` | 0.2 | `ModePrompts.cs` |
| `TranslateDeEn` | `Ctrl+Alt+F8` | Auto-Richtung DE ↔ EN | 0.2 | `ModePrompts.cs` |
| `CodeComment` | `Ctrl+Alt+F7` | JSDoc/Docstring/Inline je nach Diktat | 0.2 | `ModePrompts.cs` |

`TextInsertionService.ChooseStrategy` zwingt `CodeComment` auf `ClipboardPaste`; alles >300 Zeichen ebenfalls.

## Build & Run

```powershell
# Dev
dotnet run --project Backtext

# Release – Single-File-EXE nach publish\Backtext.exe (~80 MB inkl. Runtime + whisper native libs)
pwsh .\build.ps1
```

`build.ps1` ruft `dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o .\publish`. Es existiert **kein Testprojekt**. Nur `Backtext` ist in der Solution.

## Konventionen

- **Namespaces** spiegeln die Ordnerstruktur: `Backtext.Services`, `Backtext.Models`, `Backtext.Helpers`, `Backtext.Views`. Root ist `Backtext`.
- **Interfaces nur wo austauschbar**: aktuell nur `IWhisperProvider` (`Backtext/Services/IWhisperProvider.cs`). Die anderen Services sind `sealed class` – Interface erst einführen, wenn eine zweite Implementierung konkret ansteht.
- **UI-Thread-Regeln**: alles, was `Clipboard`, `Window`, `NotifyIcon` oder UI-Elemente anfasst, muss auf dem WPF-Dispatcher laufen. Innerhalb eines Fensters: `Dispatcher.Invoke / BeginInvoke`. Von Services/Threads: `App.Current.Dispatcher.InvokeAsync(...)` (Beispiel: `HistoryService.Add`, `WorkflowCoordinator.AutoStopRequested`-Handler).
- **Async**: `CancellationToken` durch die Pipeline durchreichen (`WorkflowCoordinator._cts` → `TranscribeAsync` → `ProcessAsync`). `async void` ist ausschließlich in WPF-Event-Handlern erlaubt (`OnStartup`, Click-Handler).
- **Logging**: projektweit nur `System.Diagnostics.Debug.WriteLine`. Kein Serilog, kein `Microsoft.Extensions.Logging`. Fehler für den User kommen über `OverlayWindow.HideWithMessage(...)` oder `TrayIconService.Notify(...)`.
- **Kommentare**: Deutsche Inline-Kommentare im Business-Kontext sind gängig und sollen bei Änderungen beibehalten werden. XML-Doc-Kommentare auf öffentlichen APIs bleiben knapp (1–2 Sätze).
- **Exceptions in Audio-/UI-Callbacks** werden bewusst `catch { }`-geschluckt, damit der Audio-Thread bzw. das Overlay nicht stirbt – nicht wegrefactorn, ohne einen sauberen Ersatz (z. B. `Debug.WriteLine`) einzubauen.

## Erweiterungspunkte (How-Tos)

### 1. Neuen Transkriptions-Modus hinzufügen
1. Enum-Wert + `DisplayName`-Case in `Backtext/Models/TranscriptionMode.cs`.
2. System-Prompt in `Backtext/Helpers/ModePrompts.cs` (raw string, kein Meta-Text).
3. Optional: Temperatur im `switch` in `PostProcessingService.ProcessAsync` (`Backtext/Services/PostProcessingService.cs`).
4. Default-Hotkey in `AppSettings.Hotkeys` (`Backtext/Models/AppSettings.cs`) – bestehende `settings.json` der Nutzer übernimmt das **nicht** automatisch, sie müssen den Hotkey im Einstellungen-Tab setzen.
5. Optional: Sonderregel in `TextInsertionService.ChooseStrategy` (`Backtext/Services/TextInsertionService.cs`).

### 2. Neuen Whisper-Provider hinzufügen (z. B. Azure Speech)
1. Klasse anlegen, die `IWhisperProvider.TranscribeAsync(wavPath, language, prompt, ct)` implementiert (`Backtext/Services/IWhisperProvider.cs`).
2. In `TranscriptionService` (`Backtext/Services/TranscriptionService.cs`) Lazy-Property + Switch-Case für eine neue `WhisperSource`-Variante verdrahten.
3. Enum-Wert in `WhisperSource` (`Backtext/Models/AppSettings.cs`) ergänzen.
4. Eintrag im Combo-Box-Picker `CbWhisperSource` (`Backtext/MainWindow.xaml`).
5. Konfigurationsfelder (Endpoint, Region …) nach `AppSettings` + UI-Binding in `MainWindow.xaml[.cs]`.

### 3. Neuen Hotkey registrieren
Hotkey-Strings werden von `HotkeyService.TryParse` (`Backtext/Services/HotkeyService.cs`) geparst: plus-separiert, case-insensitive.
- Modifier: `Ctrl`/`Control`, `Alt`, `Shift`, `Win`/`Windows`. Intern immer mit `MOD_NOREPEAT` kombiniert.
- Keys: einzelne Buchstaben (`A`–`Z`), Ziffern (`0`–`9` → `D0`–`D9`), sonst `Enum.TryParse<Key>(…)` – das deckt `F1`–`F24`, `Space`, `Escape`, `PageUp` etc. ab.
- Beispiele: `"Ctrl+Alt+F9"`, `"Win+Alt+R"`, `"Ctrl+Shift+D"`.
- Beim Nicht-Registrieren-Können (Key bereits global belegt) wird **stumm geloggt** (`Debug.WriteLine`) – kein User-Feedback. Für neue Hotkey-Features ggf. besseres Fehlerhandling nachziehen.

### 4. Neues WPF-Fenster hinzufügen
- Neue XAML/`.cs`-Datei unter `Backtext/Views/`, Namespace `Backtext.Views`.
- Statische Opener-Methode auf `App` nach dem Muster von `ShowSettings` / `ShowHistory` (`Backtext/App.xaml.cs`): per `Current.Windows` auf Duplikate prüfen und ggf. nur `Activate()` aufrufen.
- `ShutdownMode="OnExplicitShutdown"` in `App.xaml` bedeutet: Schließen des Fensters beendet die App **nicht**. Das ist gewollt (Tray bleibt aktiv). `Shutdown()` nur aus dem Tray-Exit oder `OnStartup`-Fehlerpfad rufen.
- Visuelle Konsistenz: auf `App.xaml`-Ressourcen (`AccentBrush`, `SurfaceBrush`, `TextBrush` …) zurückgreifen, nicht neue Farbtöne hardcoden.

## Platform & Security

- **Windows-only**: die App verwendet Win32-APIs (`RegisterHotKey`, `SendInput`, `GetForegroundWindow`) in `Backtext/Helpers/NativeMethods.cs`. Portierung auf Linux/macOS nicht vorgesehen.
- **Keine Telemetry**, kein Auto-Update, kein externer Call außerhalb der in `OpenAiWhisperProvider` und `PostProcessingService` expliziten OpenAI-Endpunkte.
- **API-Key liegt im Klartext** in `%AppData%\Backtext\settings.json`. Mögliche Verbesserung: DPAPI-Verschlüsselung (`ProtectedData.Protect`) beim Schreiben und Entschlüsselung beim Laden in `SettingsService`.
- **Temp-Audio**: WAVs landen unter `%TEMP%\backtext-<guid>.wav`. Bei `DeleteAudioAfterTranscription = true` (Default) löscht `WorkflowCoordinator.FinishInternalAsync` die Datei im `finally`-Block. Bei manuellem Abbruch erledigt das `AudioRecordingService.CancelAsync`.
- **Clipboard-Restore** beim `ClipboardPaste`-Pfad funktioniert nur für Text – Bilder/Dateien, die vorher im Clipboard waren, gehen verloren. Fix wäre ein `DataObject`-Snapshot statt `GetText()`.

## Bekannte Lücken / TODO

- Kein Test-Projekt – kein `xUnit`/`NUnit`, keine CI.
- `LocalWhisperProvider.TranscribeAsync` setzt `detectedLang = language` (= Input-Parameter), liest also nicht die tatsächlich erkannte Sprache aus den whisper.cpp-Segmenten – `WhisperTranscript.Language` ist im Local-Pfad damit nur `"auto"` oder der User-Override.
- `OverlayWindow`-Positionierung ist statisch an `SystemParameters.WorkArea` beim Loaded-Event; bei Monitorwechsel/-skalierung zur Laufzeit nicht aktualisiert.
- Hotkey-Registrierungsfehler landen nur in `Debug.WriteLine` – keine sichtbare Rückmeldung im UI.
- `MainWindow.OnSave` mutiert die bereits verdrahtete `App.Settings`-Instanz direkt. Wenn der User abbricht **nachdem** er z. B. das Vokabular geändert hätte, wäre der Zustand trotzdem weg – aktuell unkritisch, da `OnCancel` keine Mutation auslöst, aber bei Erweiterungen beachten.

## Prompt-Vorlagen für Claude Code

Beispiele, wie ich hier sinnvoll angesprochen werde:

- „Füge einen Modus `TranslateFrDe` nach dem Muster von `TranslateDeEn` hinzu."
- „Baue einen `AzureWhisperProvider` als zweite Cloud-Option und verdrahte ihn als neue `WhisperSource`-Variante in Settings und UI."
- „Verschlüssele den `OpenAiApiKey` beim Persistieren mit DPAPI (Current User Scope) in `SettingsService`."
- „Erweitere das Clipboard-Backup im `TextInsertionService` auf ein vollständiges `DataObject`, damit Bilder nicht verloren gehen."
- „Refactor: führe strukturiertes Logging via `Microsoft.Extensions.Logging` ein – ohne das Publish-Single-File-Setup zu brechen."
- „Schreibe xUnit-Tests für `HotkeyService.TryParse` inkl. aller Edge Cases (leerer String, unbekannter Key, nur Modifier)."
