using System.IO;

namespace SampleAudition.App.Audio;

internal sealed record DriveItem(string Name, string RootPath, DriveType Type);

internal static class DriveList
{
    /// <summary>Ready drives, e.g. "Local Disk (C:)". Call off the UI thread: network drives can be slow to answer.</summary>
    public static IReadOnlyList<DriveItem> Get()
    {
        var drives = new List<DriveItem>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (!drive.IsReady) continue;
                string label = string.IsNullOrWhiteSpace(drive.VolumeLabel) ? DefaultLabel(drive.DriveType) : drive.VolumeLabel;
                drives.Add(new DriveItem($"{label} ({drive.Name.TrimEnd('\\')})", drive.RootDirectory.FullName, drive.DriveType));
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
