using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using SampleAudition.App.Audio;
using SampleAudition.Core.Browsing;

namespace SampleAudition.App.ViewModels;

/// <summary>
/// A node in the folder tree. Children load lazily the first time the node is expanded.
/// The root "This PC" node has a null <see cref="FullPath"/> and lists drives.
/// </summary>
public sealed partial class FolderNodeViewModel : ObservableObject
{
    private static readonly FolderNodeViewModel Placeholder = new("Loading…", null, "", null, isPlaceholder: true);

    private readonly Action<FolderNodeViewModel>? _onSelected;
    private Task? _loadTask;

    private FolderNodeViewModel(string name, string? fullPath, string glyph, Action<FolderNodeViewModel>? onSelected, bool isPlaceholder = false)
    {
        Name = name;
        FullPath = fullPath;
        Glyph = glyph;
        _onSelected = onSelected;
        if (!isPlaceholder) Children.Add(Placeholder);
    }

    public static FolderNodeViewModel CreateThisPc(Action<FolderNodeViewModel> onSelected) =>
        new("This PC", null, Glyphs.ThisPc, onSelected);

    public string Name { get; }

    /// <summary>Folder path, or null for "This PC".</summary>
    public string? FullPath { get; }

    public string Glyph { get; }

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
            var drives = await Task.Run(DriveList.Get);
            children = drives.Select(d => new FolderNodeViewModel(d.Name, d.RootPath, Glyphs.Drive, _onSelected)).ToList();
        }
        else
        {
            var path = FullPath;
            var folders = await Task.Run(() => FolderBrowser.ListSubfolders(path));
            children = folders.Select(f => new FolderNodeViewModel(f.Name, f.FullPath, Glyphs.Folder, _onSelected)).ToList();
        }

        Children.Clear();
        foreach (var child in children) Children.Add(child);
    }
}
