using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.IO;
using System.Security;
using System.Windows.Data;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using SampleAudition.App.Audio;
using SampleAudition.Core.Browsing;
using SampleAudition.Core.Listing;
using SampleAudition.Core.Metadata;
using SampleAudition.Core.Playback;
using SampleAudition.Core.Settings;
using SampleAudition.Core.Waveform;

namespace SampleAudition.App.ViewModels;

public sealed class NavigationCompletedEventArgs(EntryViewModel? selected, bool focusList) : EventArgs
{
    public EntryViewModel? Selected { get; } = selected;

    /// <summary>False when the user navigated from the folder tree, so focus should stay there.</summary>
    public bool FocusList { get; } = focusList;
}

public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private const int MetadataWorkers = 4;

    private readonly IAudioPlayer _player;
    private readonly PlaybackController _playback;
    private readonly DispatcherTimer _progressTimer;

    private CancellationTokenSource? _navigationCts;
    private CancellationTokenSource? _waveformCts;
    private EntryViewModel? _playingEntry;
    private int _revealVersion;
    private bool _revealing;

    public MainViewModel(IAudioPlayer player, AppSettings settings)
    {
        _player = player;
        _playback = new PlaybackController(player);
        _playback.StateChanged += OnPlaybackStateChanged;
        _playback.PlaybackFailed += OnPlaybackFailed;

        _progressTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(30) };
        _progressTimer.Tick += (_, _) => UpdateProgress();

        ThisPc = FolderNodeViewModel.CreateThisPc(OnTreeNodeSelected);
        TreeRoots = [ThisPc];

        Volume = Math.Clamp(settings.Volume, 0, 1);
        Loop = settings.Loop;
        if (Enum.TryParse<SortColumn>(settings.SortColumn, out var column)) SortColumn = column;
        SortDescending = settings.SortDescending;

        _startFolder = settings.LastFolder;
        Entries = [];
        EntriesView = CreateView(Entries);
    }

    private readonly string? _startFolder;

    // ---------------------------------------------------------------- State

    public FolderNodeViewModel ThisPc { get; }
    public ObservableCollection<FolderNodeViewModel> TreeRoots { get; }

    [ObservableProperty]
    public partial ObservableCollection<EntryViewModel> Entries { get; private set; }

    [ObservableProperty]
    public partial ListCollectionView EntriesView { get; private set; }

    /// <summary>The folder being shown, or null for "This PC" (the drive list).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LocationText), nameof(CanGoUp))]
    public partial string? CurrentFolder { get; private set; }

    public string LocationText => CurrentFolder ?? "This PC";
    public bool CanGoUp => CurrentFolder is not null;

    [ObservableProperty]
    public partial string FilterText { get; set; } = "";

    [ObservableProperty]
    public partial EntryViewModel? SelectedEntry { get; set; }

    [ObservableProperty]
    public partial WaveformPeaks? SelectedPeaks { get; private set; }

    /// <summary>Text shown over the waveform area ("Loading…", errors, hints).</summary>
    [ObservableProperty]
    public partial string? WaveformMessage { get; private set; }

    /// <summary>0 to 1 through the selected sample, while it's playing.</summary>
    [ObservableProperty]
    public partial double PlaybackProgress { get; private set; }

    [ObservableProperty]
    public partial bool SelectedIsPlaying { get; private set; }

    [ObservableProperty]
    public partial double Volume { get; set; }

    [ObservableProperty]
    public partial bool Loop { get; set; }

    [ObservableProperty]
    public partial SortColumn SortColumn { get; private set; } = SortColumn.Name;

    [ObservableProperty]
    public partial bool SortDescending { get; private set; }

    [ObservableProperty]
    public partial string StatusText { get; private set; } = "";

    public event EventHandler<NavigationCompletedEventArgs>? NavigationCompleted;

    // ---------------------------------------------------------------- Startup / shutdown

    public async Task InitializeAsync()
    {
        string? start = _startFolder is not null && Directory.Exists(_startFolder)
            ? _startFolder
            : Environment.GetFolderPath(Environment.SpecialFolder.MyMusic) is { Length: > 0 } music && Directory.Exists(music)
                ? music
                : null;

        ThisPc.IsExpanded = true;
        await NavigateToAsync(start, focusList: true);
    }

    public void SaveTo(AppSettings settings)
    {
        settings.LastFolder = CurrentFolder;
        settings.Volume = Volume;
        settings.Loop = Loop;
        settings.SortColumn = SortColumn.ToString();
        settings.SortDescending = SortDescending;
    }

    public void Dispose()
    {
        _progressTimer.Stop();
        _navigationCts?.Cancel();
        _waveformCts?.Cancel();
        _playback.Dispose();
        _player.Dispose();
    }

    // ---------------------------------------------------------------- Navigation

    /// <param name="folder">Folder to show, or null for This PC.</param>
    /// <param name="selectPath">Entry to select afterwards (e.g. the folder we just came up out of).</param>
    public async Task NavigateToAsync(string? folder, string? selectPath = null, bool focusList = true, bool fromTree = false)
    {
        _navigationCts?.Cancel();
        var cts = new CancellationTokenSource();
        _navigationCts = cts;
        var token = cts.Token;

        StatusText = $"Opening {folder ?? "This PC"}…";

        string? resolvedFolder;
        List<EntryViewModel> items;
        try
        {
            if (folder is null)
            {
                var drives = await Task.Run(DriveList.Get, token);
                resolvedFolder = null;
                items = drives.Select(d => new EntryViewModel(EntryKind.Drive, d.Name, d.RootPath)).ToList();
            }
            else
            {
                var listing = await Task.Run(() => FolderBrowser.List(folder, token), token);
                resolvedFolder = listing.Path;
                items = [
                    .. listing.Folders.Select(f => new EntryViewModel(EntryKind.Folder, f.Name, f.FullPath)),
                    .. listing.Files.Select(f => new EntryViewModel(EntryKind.Sample, f.Name, f.FullPath, f.SizeBytes)),
                ];
            }
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException or ArgumentException)
        {
            if (!token.IsCancellationRequested) StatusText = $"Can't open {folder}: {ex.Message}";
            return;
        }

        if (token.IsCancellationRequested) return;

        CurrentFolder = resolvedFolder;
        Entries = new ObservableCollection<EntryViewModel>(items);
        EntriesView = CreateView(Entries);
        _playingEntry = null;
        MarkPlayingEntry();

        var selected = selectPath is null ? null : items.FirstOrDefault(e => FolderBrowser.PathsEqual(e.FullPath, selectPath));
        SelectedEntry = selected;
        UpdateStatus();
        NavigationCompleted?.Invoke(this, new NavigationCompletedEventArgs(selected, focusList));

        if (!fromTree) _ = RevealInTreeAsync(resolvedFolder);
        await LoadMetadataAsync(items.Where(e => e.IsSample).ToList(), token);
    }

    public Task GoUpAsync()
    {
        if (CurrentFolder is not { } current) return Task.CompletedTask;
        return NavigateToAsync(FolderBrowser.GetParent(current), selectPath: current);
    }

    public Task OpenAsync(EntryViewModel entry) =>
        entry.IsFolder ? NavigateToAsync(entry.FullPath) : PlayAsync(entry);

    private void OnTreeNodeSelected(FolderNodeViewModel node)
    {
        if (_revealing || FolderBrowser.PathsEqual(node.FullPath, CurrentFolder)) return;
        _ = NavigateToAsync(node.FullPath, focusList: false, fromTree: true);
    }

    /// <summary>Expands the tree down to <paramref name="folder"/> and selects it, without triggering navigation.</summary>
    private async Task RevealInTreeAsync(string? folder)
    {
        int version = ++_revealVersion;
        var node = ThisPc;
        ThisPc.IsExpanded = true;

        if (folder is not null)
        {
            foreach (var path in FolderBrowser.GetPathChain(folder))
            {
                await node.EnsureChildrenLoadedAsync();
                if (version != _revealVersion) return;
                var child = node.Children.FirstOrDefault(c => FolderBrowser.PathsEqual(c.FullPath, path));
                if (child is null) break; // e.g. a network path that isn't under a drive letter
                node.IsExpanded = true;
                node = child;
            }
        }

        _revealing = true;
        try
        {
            node.IsSelected = true;
        }
        finally
        {
            _revealing = false;
        }
    }

    // ---------------------------------------------------------------- List: filter, sort, status

    private ListCollectionView CreateView(ObservableCollection<EntryViewModel> entries) =>
        new(entries)
        {
            CustomSort = new EntryComparerAdapter(new EntryComparer(SortColumn, SortDescending)),
            Filter = o => NameFilter.Matches(((EntryViewModel)o).Name, FilterText),
        };

    partial void OnFilterTextChanged(string value)
    {
        EntriesView.Refresh();
        UpdateStatus();
    }

    public void SortBy(SortColumn column)
    {
        SortDescending = column == SortColumn && !SortDescending;
        SortColumn = column;
        EntriesView.CustomSort = new EntryComparerAdapter(new EntryComparer(SortColumn, SortDescending));
    }

    private void UpdateStatus()
    {
        int folders = Entries.Count(e => e.IsFolder);
        int samples = Entries.Count - folders;
        int broken = Entries.Count(e => e.IsBroken);
        int visible = EntriesView.Count;

        var parts = new List<string>();
        if (CurrentFolder is null) parts.Add(Plural(folders, "drive"));
        else
        {
            parts.Add(Plural(samples, "sample"));
            parts.Add(Plural(folders, "folder"));
        }
        if (broken > 0) parts.Add($"{broken} unreadable");
        if (!string.IsNullOrWhiteSpace(FilterText)) parts.Add($"{visible} match filter");
        StatusText = string.Join(" · ", parts);
    }

    private static string Plural(int n, string noun) => $"{n} {noun}{(n == 1 ? "" : "s")}";

    // ---------------------------------------------------------------- Background metadata

    private async Task LoadMetadataAsync(IReadOnlyList<EntryViewModel> samples, CancellationToken token)
    {
        var queue = new ConcurrentQueue<EntryViewModel>(samples);

        async Task Worker()
        {
            while (!token.IsCancellationRequested && queue.TryDequeue(out var entry))
            {
                try
                {
                    var metadata = await Task.Run(() => MetadataReader.Read(entry.FullPath), token);
                    entry.Metadata = metadata; // back on the UI thread here
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (Exception ex)
                {
                    entry.Error = DescribeError(ex);
                }
            }
        }

        await Task.WhenAll(Enumerable.Range(0, MetadataWorkers).Select(_ => Worker()));
        if (token.IsCancellationRequested) return;

        // Sorting by a metadata column: re-sort now that the values are in.
        if (SortColumn is not (SortColumn.Name or SortColumn.Size)) EntriesView.Refresh();
        UpdateStatus();
    }

    private static string DescribeError(Exception ex) => ex switch
    {
        InvalidAudioFileException => ex.Message,
        UnauthorizedAccessException => "Access denied.",
        FileNotFoundException => "The file no longer exists.",
        IOException => $"Can't read the file: {ex.Message}",
        _ => $"Can't read the file: {ex.Message}",
    };

    // ---------------------------------------------------------------- Waveform

    partial void OnSelectedEntryChanged(EntryViewModel? value)
    {
        _ = LoadWaveformAsync(value);
        UpdateProgress();
    }

    private async Task LoadWaveformAsync(EntryViewModel? entry)
    {
        _waveformCts?.Cancel();
        _waveformCts = null;
        SelectedPeaks = null;
        WaveformMessage = null;

        if (entry is not { IsSample: true }) return;
        if (entry.Peaks is { } cached)
        {
            SelectedPeaks = cached;
            return;
        }

        var cts = new CancellationTokenSource();
        _waveformCts = cts;
        WaveformMessage = "Loading waveform…";
        try
        {
            var peaks = await Task.Run(() => WaveformLoader.Load(entry.FullPath, cts.Token), cts.Token);
            entry.Peaks = peaks;
            if (SelectedEntry == entry)
            {
                SelectedPeaks = peaks;
                WaveformMessage = null;
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            entry.Error ??= $"Can't decode: {ex.Message}";
            if (SelectedEntry == entry) WaveformMessage = entry.Error;
            UpdateStatus();
        }
    }

    // ---------------------------------------------------------------- Playback

    public bool IsPlaying(EntryViewModel entry) => _playback.IsPlayingPath(entry.FullPath);

    public Task ToggleAsync(EntryViewModel entry) =>
        entry.IsSample ? _playback.ToggleAsync(entry.FullPath) : Task.CompletedTask;

    public Task PlayAsync(EntryViewModel entry) =>
        entry.IsSample ? _playback.PlayAsync(entry.FullPath) : Task.CompletedTask;

    public void Stop() => _playback.Stop();

    /// <summary>Click on the waveform: jump there if the sample is playing, otherwise start playing from there.</summary>
    public void SeekSelected(double fraction)
    {
        if (SelectedEntry is not { IsSample: true } entry) return;
        fraction = Math.Clamp(fraction, 0, 1);

        if (IsPlaying(entry))
        {
            _playback.Seek(_playback.Duration * fraction);
            return;
        }

        var start = entry.Metadata?.Duration is { } d ? d * fraction : TimeSpan.Zero;
        _ = _playback.PlayAsync(entry.FullPath, start);
    }

    partial void OnVolumeChanged(double value) => _player.Volume = (float)value;

    partial void OnLoopChanged(bool value) => _player.Loop = value;

    private void OnPlaybackStateChanged(object? sender, EventArgs e)
    {
        MarkPlayingEntry();
        if (_playback.IsPlaying) _progressTimer.Start();
        else _progressTimer.Stop();
        UpdateProgress();
    }

    private void MarkPlayingEntry()
    {
        var path = _playback.CurrentPath;
        var entry = path is null ? null : Entries.FirstOrDefault(e => FolderBrowser.PathsEqual(e.FullPath, path));
        if (entry == _playingEntry) return;
        if (_playingEntry is not null) _playingEntry.IsPlaying = false;
        _playingEntry = entry;
        if (entry is not null) entry.IsPlaying = true;
    }

    private void OnPlaybackFailed(object? sender, PlaybackFailedEventArgs e)
    {
        var entry = Entries.FirstOrDefault(x => FolderBrowser.PathsEqual(x.FullPath, e.Path));
        string message = e.Error.Message;
        if (entry is not null)
        {
            entry.Error ??= $"Can't play: {message}";
            if (SelectedEntry == entry && SelectedPeaks is null) WaveformMessage = entry.Error;
        }
        StatusText = $"Couldn't play {Path.GetFileName(e.Path)}: {message}";
    }

    private void UpdateProgress()
    {
        bool playingSelected = SelectedEntry is { } s && IsPlaying(s);
        SelectedIsPlaying = playingSelected;
        if (!playingSelected)
        {
            PlaybackProgress = 0;
            return;
        }

        var duration = _playback.Duration;
        PlaybackProgress = duration > TimeSpan.Zero ? Math.Clamp(_playback.Position / duration, 0, 1) : 0;
    }

    /// <summary>ListCollectionView.CustomSort needs the non-generic IComparer.</summary>
    private sealed class EntryComparerAdapter(EntryComparer inner) : System.Collections.IComparer
    {
        public int Compare(object? x, object? y) => inner.Compare(x as ISortableEntry, y as ISortableEntry);
    }
}
