using System.Collections.ObjectModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using SampleAudition.Core.Browsing;
using SampleAudition.Desktop.Platform;

namespace SampleAudition.Desktop.ViewModels;

/// <summary>
/// A node in the folder tree. Children load lazily the first time the node is expanded.
/// The computer node ("This PC" on Windows) has a null <see cref="FullPath"/> and lists locations.
/// </summary>
public sealed partial class FolderNodeViewModel : ObservableObject
{
    private static readonly FolderNodeViewModel Placeholder = new("Loading…", null, null, null, null, isPlaceholder: true);

    private readonly PlatformServices? _platform;
    private readonly Action<FolderNodeViewModel>? _onSelected;
    private Task? _loadTask;

    private FolderNodeViewModel(string name, string? fullPath, Geometry? glyph, PlatformServices? platform,
        Action<FolderNodeViewModel>? onSelected, bool isPlaceholder = false)
    {
        Name = name;
        FullPath = fullPath;
        Glyph = glyph;
        _platform = platform;
        _onSelected = onSelected;
        if (!isPlaceholder) Children.Add(Placeholder);
    }

    public static FolderNodeViewModel CreateComputer(PlatformServices platform, Action<FolderNodeViewModel> onSelected) =>
        new(platform.ComputerName, null, Glyphs.ThisPc, platform, onSelected);

    public static FolderNodeViewModel CreateLocation(ComputerLocation location, Action<FolderNodeViewModel> onSelected) =>
        new(location.Name, location.Path, location.Kind == LocationKind.Home ? Glyphs.Home : Glyphs.Drive, null, onSelected);

    public string Name { get; }

    /// <summary>Folder path, or null for the computer node.</summary>
    public string? FullPath { get; }

    public Geometry? Glyph { get; }

    public ObservableCollection<FolderNodeViewModel> Children { get; } = [];

    [ObservableProperty]
    public partial bool IsExpanded { get; set; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    partial void OnIsExpandedChanged(bool value)
    {
        if (value) _ = EnsureChildrenLoadedAsync();
    }

    partial void OnIsSelectedChanged(bool value)
    {
        if (value) _onSelected?.Invoke(this);
    }

    public Task EnsureChildrenLoadedAsync() => _loadTask ??= LoadChildrenAsync();

    private async Task LoadChildrenAsync()
    {
        IReadOnlyList<FolderNodeViewModel> children;
        if (FullPath is null)
        {
            var platform = _platform!;
            var locations = await Task.Run(platform.GetLocations);
            children = locations.Select(l => CreateLocation(l, _onSelected!)).ToList();
        }
        else
        {
            var path = FullPath;
            var folders = await Task.Run(() => FolderBrowser.ListSubfolders(path));
            children = folders.Select(f => new FolderNodeViewModel(f.Name, f.FullPath, Glyphs.Folder, null, _onSelected)).ToList();
        }

        Children.Clear();
        foreach (var child in children) Children.Add(child);
    }
}
