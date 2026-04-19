using System;

namespace Backtext.Models;

public record TranscriptionResult(
    string RawText,
    string ProcessedText,
    TranscriptionMode Mode,
    DateTime Timestamp,
    TimeSpan Duration,
    string? Language = null
);
