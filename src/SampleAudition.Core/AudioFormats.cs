namespace SampleAudition.Core;

/// <summary>The audio file formats the app lists and plays.</summary>
public enum AudioFormat
{
    Wav,
    Aiff,
    Mp3,
    Flac,
}

public static class AudioFormats
{
    private static readonly Dictionary<string, AudioFormat> ByExtension = new(StringComparer.OrdinalIgnoreCase)
    {
        [".wav"] = AudioFormat.Wav,
        [".wave"] = AudioFormat.Wav,
        [".aif"] = AudioFormat.Aiff,
        [".aiff"] = AudioFormat.Aiff,
        [".aifc"] = AudioFormat.Aiff,
        [".mp3"] = AudioFormat.Mp3,
        [".flac"] = AudioFormat.Flac,
    };

    public static bool IsSupported(string path) => TryGetFormat(path, out _);

    public static bool TryGetFormat(string path, out AudioFormat format) =>
        ByExtension.TryGetValue(Path.GetExtension(path), out format);
}
