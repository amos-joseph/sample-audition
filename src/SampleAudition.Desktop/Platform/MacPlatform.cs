using System.Runtime.Versioning;
using SampleAudition.Core.Browsing;
using SampleAudition.Core.Playback;
using SampleAudition.Core.Waveform;
using SampleAudition.Desktop.Audio.Mac;

namespace SampleAudition.Desktop.Platform;

[SupportedOSPlatform("macos")]
internal sealed class MacPlatform : PlatformServices
{
    private const string VolumesFolder = "/Volumes";

    public override string ComputerName => "This Mac";
    public override string LocationNoun => "location";
    public override bool TreeHasComputerNode => false;

    public override IAudioPlayer CreatePlayer() => new CoreAudioPlayer();

    public override WaveformPeaks LoadWaveform(string path, CancellationToken cancellationToken)
    {
        using var reader = new MacAudioFileReader(path);
        return WaveformPeaks.Compute(reader, reader.LengthFrames, WaveformPeaks.DefaultBucketCount, cancellationToken);
    }

    /// <summary>
    /// Home, then the startup disk, then every other mounted volume (external drives, network shares, disk images).
    /// The startup disk appears in /Volumes as a symlink to "/", so it's browsed as "/".
    /// </summary>
    public override IReadOnlyList<ComputerLocation> GetLocations()
    {
        var locations = new List<ComputerLocation>();
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (Directory.Exists(home)) locations.Add(new ComputerLocation(Path.GetFileName(home), home, LocationKind.Home));

        ComputerLocation? startupDisk = null;
        var others = new List<ComputerLocation>();
        try
        {
            var options = new EnumerationOptions { AttributesToSkip = FileAttributes.Hidden | FileAttributes.System, IgnoreInaccessible = true };
            foreach (var volume in new DirectoryInfo(VolumesFolder).EnumerateDirectories("*", options))
            {
                // Time Machine's local snapshot mount and similar system mounts aren't browsable sample locations.
                if (volume.Name.StartsWith("com.apple.", StringComparison.Ordinal)) continue;

                if (volume.LinkTarget is { } target)
                {
                    string resolved = Path.GetFullPath(target, VolumesFolder);
                    if (FolderBrowser.PathsEqual(resolved, "/")) startupDisk = new ComputerLocation(volume.Name, "/", LocationKind.Drive);
                    continue;
                }
                others.Add(new ComputerLocation(volume.Name, volume.FullName, LocationKind.Drive));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // No /Volumes listing: still offer Home and the startup disk.
        }

        locations.Add(startupDisk ?? new ComputerLocation("Macintosh HD", "/", LocationKind.Drive));
        others.Sort((a, b) => NaturalStringComparer.Instance.Compare(a.Name, b.Name));
        locations.AddRange(others);
        return locations;
    }
}
