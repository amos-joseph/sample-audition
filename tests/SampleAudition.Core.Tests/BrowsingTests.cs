using SampleAudition.Core.Browsing;

namespace SampleAudition.Core.Tests;

public class NaturalStringComparerTests
{
    [Theory]
    [InlineData("Kick 2", "Kick 10")]
    [InlineData("kick", "Kick 1")]
    [InlineData("Snare", "snare 01")]
    [InlineData("a1b2", "a1b10")]
    [InlineData("01", "1a")]
    [InlineData("Clap", "hat")]
    public void Orders_first_before_second(string first, string second)
    {
        Assert.True(NaturalStringComparer.Instance.Compare(first, second) < 0);
        Assert.True(NaturalStringComparer.Instance.Compare(second, first) > 0);
    }

    [Fact]
    public void Sorts_like_explorer()
    {
        string[] names = ["Kick 10.wav", "kick 2.wav", "Kick 1.wav", "Hat.wav", "kick 02b.wav"];

        var sorted = names.Order(NaturalStringComparer.Instance).ToArray();

        Assert.Equal(["Hat.wav", "Kick 1.wav", "kick 2.wav", "kick 02b.wav", "Kick 10.wav"], sorted);
    }

    [Fact]
    public void Handles_numbers_longer_than_long()
    {
        Assert.True(NaturalStringComparer.Instance.Compare("x99999999999999999999", "x100000000000000000000") < 0);
    }
}

public class FolderBrowserTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("sa-browse-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private void Touch(string relative, int bytes = 0)
    {
        string path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[bytes]);
    }

    [Fact]
    public void Lists_only_direct_audio_files_and_visible_subfolders_in_natural_order()
    {
        Touch("Kick 10.wav", 10);
        Touch("Kick 2.WAV", 20);
        Touch("loop.flac");
        Touch("vox.aif");
        Touch("lead.mp3");
        Touch("readme.txt");
        Touch("cover.jpg");
        Touch("Snares/snare.wav");   // in a subfolder: not listed directly
        Touch("Hats/hat.wav");
        Touch(".hidden/secret.wav"); // dot-folders are hidden on Unix
        Touch(".hidden.wav");

        var listing = FolderBrowser.List(_root);

        Assert.Equal(["Hats", "Snares"], listing.Folders.Select(f => f.Name));
        Assert.Equal(["Kick 2.WAV", "Kick 10.wav", "lead.mp3", "loop.flac", "vox.aif"], listing.Files.Select(f => f.Name));
        Assert.Equal(20, listing.Files[0].SizeBytes);
        Assert.Equal(Path.Combine(_root, "Snares"), listing.Folders[1].FullPath);
    }

    [Fact]
    public void Missing_folder_throws()
    {
        Assert.Throws<DirectoryNotFoundException>(() => FolderBrowser.List(Path.Combine(_root, "nope")));
    }

    [Fact]
    public void ListSubfolders_returns_empty_for_missing_folder()
    {
        Assert.Empty(FolderBrowser.ListSubfolders(Path.Combine(_root, "nope")));
    }

    [Fact]
    public void Path_chain_runs_from_root_to_folder()
    {
        string deep = Path.Combine(_root, "a", "b");

        var chain = FolderBrowser.GetPathChain(deep + Path.DirectorySeparatorChar);

        Assert.Equal(Path.GetPathRoot(_root), chain[0]);
        Assert.Equal(Path.Combine(_root, "a"), chain[^2]);
        Assert.Equal(deep, chain[^1]);
        for (int i = 1; i < chain.Count; i++)
            Assert.True(FolderBrowser.PathsEqual(FolderBrowser.GetParent(chain[i]), chain[i - 1]));
    }

    [Fact]
    public void Path_chain_of_root_is_just_root()
    {
        string root = Path.GetPathRoot(_root)!;

        Assert.Equal([root], FolderBrowser.GetPathChain(root));
        Assert.Null(FolderBrowser.GetParent(root));
    }

    [Fact]
    public void PathsEqual_ignores_trailing_separator()
    {
        Assert.True(FolderBrowser.PathsEqual(_root, _root + Path.DirectorySeparatorChar));
        Assert.False(FolderBrowser.PathsEqual(_root, Path.Combine(_root, "x")));
        Assert.True(FolderBrowser.PathsEqual(null, null));
        Assert.False(FolderBrowser.PathsEqual(_root, null));
    }

    [Fact]
    public void IsSameOrUnder_matches_the_folder_itself_and_its_descendants_only()
    {
        string music = Path.Combine(_root, "Music");
        Assert.True(FolderBrowser.IsSameOrUnder(music, music));
        Assert.True(FolderBrowser.IsSameOrUnder(music + Path.DirectorySeparatorChar, music));
        Assert.True(FolderBrowser.IsSameOrUnder(Path.Combine(music, "Drums", "Kicks"), music));
        Assert.False(FolderBrowser.IsSameOrUnder(_root, music));
        // A sibling that merely shares the name as a prefix is not inside it.
        Assert.False(FolderBrowser.IsSameOrUnder(Path.Combine(_root, "Music Library"), music));
    }

    [Fact]
    public void IsSameOrUnder_a_filesystem_root_contains_everything_on_it()
    {
        string root = Path.GetPathRoot(_root)!;
        Assert.True(FolderBrowser.IsSameOrUnder(_root, root));
        Assert.True(FolderBrowser.IsSameOrUnder(root, root));
    }

    [Fact]
    public void FindClosestRoot_picks_the_deepest_root_containing_the_path()
    {
        string home = Path.Combine(_root, "Users", "me");
        string fsRoot = Path.GetPathRoot(_root)!;
        string[] roots = [fsRoot, home, Path.Combine(_root, "Volumes", "USB")];

        Assert.Equal(home, FolderBrowser.FindClosestRoot(Path.Combine(home, "Music"), roots));
        Assert.Equal(fsRoot, FolderBrowser.FindClosestRoot(Path.Combine(_root, "Users"), roots));
        Assert.Null(FolderBrowser.FindClosestRoot(Path.Combine(_root, "x"), [home]));
    }
}
