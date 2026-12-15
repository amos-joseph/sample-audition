namespace SampleAudition.Core.Metadata;

public static class MetadataReader
{
    /// <summary>
    /// Reads metadata for a supported audio file.
    /// Throws <see cref="InvalidAudioFileException"/> for corrupt or unsupported files,
    /// and <see cref="IOException"/>/<see cref="UnauthorizedAccessException"/> if the file can't be opened.
    /// </summary>
    public static SampleMetadata Read(string path)
    {
        if (!AudioFormats.TryGetFormat(path, out var format))
            throw new InvalidAudioFileException($"Unsupported file type: {Path.GetExtension(path)}");

        using var stream = new FileStream(
            path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete,
            bufferSize: 16 * 1024, FileOptions.RandomAccess);
        return Read(stream, format);
    }

    public static SampleMetadata Read(Stream stream, AudioFormat format)
    {
        try
        {
            return format switch
            {
                AudioFormat.Wav => WavParser.Parse(stream),
                AudioFormat.Aiff => AiffParser.Parse(stream),
                AudioFormat.Flac => FlacParser.Parse(stream),
                AudioFormat.Mp3 => Mp3Parser.Parse(stream),
                _ => throw new InvalidAudioFileException($"Unsupported format: {format}"),
            };
        }
        catch (Exception ex) when (ex is EndOfStreamException or ArgumentOutOfRangeException or ArgumentException or OverflowException or IndexOutOfRangeException)
        {
            // A malformed header that slipped past validation: report it as a bad file, not a crash.
            throw new InvalidAudioFileException("The file header is damaged.", ex);
        }
    }
}
