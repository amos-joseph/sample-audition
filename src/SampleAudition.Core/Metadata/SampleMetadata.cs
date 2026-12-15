namespace SampleAudition.Core.Metadata;

/// <summary>
/// Information read from an audio file's headers and embedded tags.
/// Any value can be null when the file doesn't record it.
/// BPM and key only come from embedded tags (ID3, ACID, Vorbis comments); they are never detected from audio.
/// </summary>
public sealed record SampleMetadata(
    AudioFormat Format,
    TimeSpan? Duration,
    int? SampleRate,
    int? BitDepth,
    int? Channels,
    double? Bpm = null,
    string? Key = null);

/// <summary>Thrown when a file is not a valid file of its claimed format.</summary>
public sealed class InvalidAudioFileException(string message, Exception? inner = null) : Exception(message, inner);
