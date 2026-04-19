using System;
using System.Threading;
using System.Threading.Tasks;
using Backtext.Models;

namespace Backtext.Services;

/// <summary>
/// Fassade, die je nach Setting OpenAI-Cloud oder lokalen Whisper nutzt – und bei Hybrid den Fallback.
/// </summary>
public sealed class TranscriptionService
{
    private readonly AppSettings _settings;
    private OpenAiWhisperProvider? _openAi;
    private LocalWhisperProvider? _local;
    private HetznerWhisperProvider? _hetzner;

    public TranscriptionService(AppSettings settings)
    {
        _settings = settings;
    }

    private OpenAiWhisperProvider OpenAi =>
        _openAi ??= new OpenAiWhisperProvider(_settings.OpenAiApiKey, _settings.OpenAiWhisperModel);

    private LocalWhisperProvider Local =>
        _local ??= new LocalWhisperProvider(_settings.LocalWhisperModelPath);

    private HetznerWhisperProvider Hetzner =>
        _hetzner ??= new HetznerWhisperProvider(_settings.HetznerBaseUrl, _settings.HetznerModel, _settings.HetznerApiKey);

    public async Task<WhisperTranscript> TranscribeAsync(string wavPath, CancellationToken ct, string? languageOverride = null)
    {
        string? language = !string.IsNullOrWhiteSpace(languageOverride)
            ? languageOverride
            : (string.IsNullOrWhiteSpace(_settings.PreferredLanguage) ? null : _settings.PreferredLanguage);
        var prompt = BuildVocabularyPrompt();

        async Task<WhisperTranscript> TryOpenAi()  => await OpenAi .TranscribeAsync(wavPath, language, prompt, ct);
        async Task<WhisperTranscript> TryLocal()   => await Local  .TranscribeAsync(wavPath, language, prompt, ct);
        async Task<WhisperTranscript> TryHetzner() => await Hetzner.TranscribeAsync(wavPath, language, prompt, ct);

        switch (_settings.WhisperSource)
        {
            case WhisperSource.OpenAi:
                return await TryOpenAi();

            case WhisperSource.Local:
                return await TryLocal();

            case WhisperSource.Hetzner:
                return await TryHetzner();

            case WhisperSource.HybridPreferOpenAi:
                try { return await TryOpenAi(); }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"OpenAI fehlgeschlagen, Fallback auf lokal: {ex.Message}");
                    return await TryLocal();
                }

            case WhisperSource.HybridPreferLocal:
                try { return await TryLocal(); }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Lokal fehlgeschlagen, Fallback auf OpenAI: {ex.Message}");
                    return await TryOpenAi();
                }

            case WhisperSource.HybridPreferHetzner:
                try { return await TryHetzner(); }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Hetzner fehlgeschlagen, Fallback auf OpenAI: {ex.Message}");
                    return await TryOpenAi();
                }

            default:
                return await TryOpenAi();
        }
    }

    private string? BuildVocabularyPrompt()
    {
        if (_settings.CustomVocabulary == null || _settings.CustomVocabulary.Count == 0) return null;
        // Whisper-Prompts dürfen ~244 Tokens lang sein. Wir geben einfach kommagetrennte Begriffe rein,
        // was die Erkennung seltener Eigennamen/Fachbegriffe stark verbessert.
        return "Eigennamen und Fachbegriffe: " + string.Join(", ", _settings.CustomVocabulary);
    }
}
