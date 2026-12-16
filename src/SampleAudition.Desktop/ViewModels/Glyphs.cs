using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace SampleAudition.Desktop.ViewModels;

/// <summary>Icon shapes from Assets/Icons.axaml (Fluent UI System Icons), looked up by key.</summary>
internal static class Glyphs
{
    public static Geometry? ThisPc => Get("ThisPcIcon");
    public static Geometry? Home => Get("HomeIcon");
    public static Geometry? Drive => Get("DriveIcon");
    public static Geometry? Folder => Get("FolderIcon");
    public static Geometry? Audio => Get("AudioIcon");
    public static Geometry? Playing => Get("PlayingIcon");
    public static Geometry? Warning => Get("WarningIcon");

    // Null outside a running app (e.g. unit tests), where nothing draws icons anyway.
    private static Geometry? Get(string key) =>
        Application.Current is { } app && app.TryFindResource(key, out var value) ? value as Geometry : null;
}
