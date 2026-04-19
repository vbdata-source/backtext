using System.Threading;
using System.Threading.Tasks;

namespace Backtext.Services;

public interface IWhisperProvider
{
    /// <summary>
    /// Transkribiert eine WAV-Datei. Rückgabe = Rohtext + ggf. erkannte Sprache.
    /// </summary>
    Task<WhisperTranscript> TranscribeAsync(string wavPath, string? language, string? prompt, CancellationToken ct);
}

public record WhisperTranscript(string Text, string? Language);
