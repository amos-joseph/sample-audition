using SampleAudition.Core.Playback;
using SampleAudition.Core.Waveform;

namespace SampleAudition.Desktop.Platform;

public enum LocationKind
{
    Home,
    Drive,
}

/// <summary>A top-level place to browse: a Windows drive, the macOS home folder, or a mounted volume.</summary>
public sealed record ComputerLocation(string Name, string Path, LocationKind Kind);

/// <summary>
/// Everything that differs between Windows and macOS, chosen once at startup.
/// The rest of the app (views, view models, Core) is shared.
/// </summary>
public abstract class PlatformServices
{
    /// <summary>Name of the list shown above all locations: "This PC" or "This Mac".</summary>
    public abstract string ComputerName { get; }

    /// <summary>What the status bar calls the entries in that list ("drive", "location").</summary>
    public abstract string LocationNoun { get; }

    /// <summary>
    /// True: the tree has a single computer node with the locations under it (Windows' "This PC").
    /// False: the locations are the tree's top-level nodes (macOS, like Finder's sidebar).
    /// </summary>
    public abstract bool TreeHasComputerNode { get; }

    /// <summary>Lists locations. Called off the UI thread: network volumes can be slow to answer.</summary>
    public abstract IReadOnlyList<ComputerLocation> GetLocations();

    public abstract IAudioPlayer CreatePlayer();

    /// <summary>Decodes the whole file and reduces it to peaks. Called off the UI thread.</summary>
    public abstract WaveformPeaks LoadWaveform(string path, CancellationToken cancellationToken);

    public static PlatformServices ForCurrentOs()
    {
        if (OperatingSystem.IsWindows()) return new WindowsPlatform();
        if (OperatingSystem.IsMacOS()) return new MacPlatform();
        throw new PlatformNotSupportedException("SampleAudition runs on Windows and macOS.");
    }
}
