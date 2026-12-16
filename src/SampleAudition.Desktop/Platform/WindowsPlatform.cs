using System.Runtime.Versioning;
using NAudio.Wave;
using SampleAudition.Core.Playback;
using SampleAudition.Core.Waveform;
using SampleAudition.Desktop.Audio.Windows;

namespace SampleAudition.Desktop.Platform;

[SupportedOSPlatform("windows")]
internal sealed class WindowsPlatform : PlatformServices
{
    public override string ComputerName => "This PC";
    public override string LocationNoun => "drive";
    public override bool TreeHasComputerNode => true;

    public override IAudioPlayer CreatePlayer() => new NAudioPlayer();

    public override WaveformPeaks LoadWaveform(string path, CancellationToken cancellationToken)
    {
        using var reader = new AudioFileReader(path);
        // AudioFileReader outputs 32-bit float, so Length / (4 bytes * channels) is the frame count.
        long frames = reader.Length / (sizeof(float) * Math.Max(1, reader.WaveFormat.Channels));
        return WaveformPeaks.Compute(reader, frames, WaveformPeaks.DefaultBucketCount, cancellationToken);
    }

    /// <summary>Ready drives, e.g. "Local Disk (C:)".</summary>
    public override IReadOnlyList<ComputerLocation> GetLocations()
    {
        var drives = new List<ComputerLocation>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (!drive.IsReady) continue;
                string label = string.IsNullOrWhiteSpace(drive.VolumeLabel) ? DefaultLabel(drive.DriveType) : drive.VolumeLabel;
                drives.Add(new ComputerLocation($"{label} ({drive.Name.TrimEnd('\\')})", drive.RootDirectory.FullName, LocationKind.Drive));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Drive went away while we were looking at it.
            }
        }
        return drives;
    }

    private static string DefaultLabel(DriveType type) => type switch
    {
        DriveType.Fixed => "Local Disk",
        DriveType.Removable => "USB Drive",
        DriveType.Network => "Network Drive",
        DriveType.CDRom => "CD Drive",
        _ => "Drive",
    };
}
