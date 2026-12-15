namespace SampleAudition.Core.Browsing;

public sealed record FolderEntry(string Name, string FullPath);

public sealed record AudioFileEntry(string Name, string FullPath, long SizeBytes);

public sealed record FolderListing(
    string Path,
    IReadOnlyList<FolderEntry> Folders,
    IReadOnlyList<AudioFileEntry> Files);

/// <summary>Lists the visible subfolders and supported audio files directly inside a folder.</summary>
public static class FolderBrowser
{
    private const FileAttributes HiddenOrSystem = FileAttributes.Hidden | FileAttributes.System;

    private static readonly EnumerationOptions Options = new()
    {
        RecurseSubdirectories = false,
        IgnoreInaccessible = true,
        AttributesToSkip = HiddenOrSystem,
        ReturnSpecialDirectories = false,
    };

    /// <summary>
    /// Lists <paramref name="path"/>. Throws <see cref="DirectoryNotFoundException"/> or
    /// <see cref="UnauthorizedAccessException"/> when the folder itself can't be read.
    /// </summary>
    public static FolderListing List(string path, CancellationToken cancellationToken = default)
    {
        var dir = new DirectoryInfo(path);

        var folders = new List<FolderEntry>();
        foreach (var sub in dir.EnumerateDirectories("*", Options))
        {
            cancellationToken.ThrowIfCancellationRequested();
            folders.Add(new FolderEntry(sub.Name, sub.FullName));
        }

        var files = new List<AudioFileEntry>();
        foreach (var file in dir.EnumerateFiles("*", Options))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (AudioFormats.IsSupported(file.Name))
                files.Add(new AudioFileEntry(file.Name, file.FullName, file.Length));
        }

        folders.Sort((a, b) => NaturalStringComparer.Instance.Compare(a.Name, b.Name));
        files.Sort((a, b) => NaturalStringComparer.Instance.Compare(a.Name, b.Name));
        return new FolderListing(dir.FullName, folders, files);
    }

    /// <summary>Visible subfolders only (used to fill the folder tree).</summary>
    public static IReadOnlyList<FolderEntry> ListSubfolders(string path, CancellationToken cancellationToken = default)
    {
        var folders = new List<FolderEntry>();
        try
        {
            foreach (var sub in new DirectoryInfo(path).EnumerateDirectories("*", Options))
            {
                cancellationToken.ThrowIfCancellationRequested();
                folders.Add(new FolderEntry(sub.Name, sub.FullName));
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            // An unreadable folder simply shows no children in the tree.
        }

        folders.Sort((a, b) => NaturalStringComparer.Instance.Compare(a.Name, b.Name));
        return folders;
    }

    /// <summary>
    /// The chain of folders from the root down to <paramref name="path"/>, inclusive.
    /// For example C:\A\B gives [C:\, C:\A, C:\A\B].
    /// </summary>
    public static IReadOnlyList<string> GetPathChain(string path)
    {
        var chain = new List<string>();
        string? current = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (current.Length == 0) return chain;

        while (!string.IsNullOrEmpty(current))
        {
            // Roots keep their trailing separator ("C:\" or "/").
            var root = Path.GetPathRoot(current);
            if (root is not null && Path.TrimEndingDirectorySeparator(root) == Path.TrimEndingDirectorySeparator(current))
            {
                chain.Add(root);
                break;
            }

            chain.Add(current);
            current = Path.GetDirectoryName(current);
        }

        chain.Reverse();
        return chain;
    }

    /// <summary>The parent folder, or null when <paramref name="path"/> is a drive root.</summary>
    public static string? GetParent(string path) =>
        Directory.GetParent(Path.TrimEndingDirectorySeparator(path))?.FullName;

    public static bool PathsEqual(string? a, string? b)
    {
        if (a is null || b is null) return a is null && b is null;
        return string.Equals(
            Path.TrimEndingDirectorySeparator(a),
            Path.TrimEndingDirectorySeparator(b),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }
}
