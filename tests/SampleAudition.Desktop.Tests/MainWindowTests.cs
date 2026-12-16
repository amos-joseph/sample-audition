using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SampleAudition.Core.Listing;
using SampleAudition.Core.Settings;
using SampleAudition.Desktop.Platform;
using SampleAudition.Desktop.ViewModels;
using SampleAudition.Desktop.Views;

namespace SampleAudition.Desktop.Tests;

/// <summary>
/// Drives the real window headlessly over a temporary folder tree laid out like a Mac:
/// a Home location and a "disk" location that also contains Home.
/// </summary>
public sealed class MainWindowTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("sa-ui-").FullName;
    private readonly string _home;
    private readonly string _music;
    private readonly string _drums;
    private readonly string _kick;
    private readonly string _snare;
    private readonly string _settingsPath;

    public MainWindowTests()
    {
        _home = Path.Combine(_root, "home");
        _music = Path.Combine(_home, "Music");
        _drums = Path.Combine(_music, "Drums");
        Directory.CreateDirectory(_drums);
        _kick = Path.Combine(_music, "kick.wav");
        _snare = Path.Combine(_music, "snare.wav");
        TestSignals.WriteWav(_kick, 44100, 1, 4410);
        TestSignals.WriteWav(_snare, 44100, 2, 44100);
        _settingsPath = Path.Combine(_root, "settings", "settings.json");
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private sealed record Harness(MainWindow Window, MainViewModel ViewModel, FakePlatform Platform)
    {
        public DataGrid List => Window.FindControl<DataGrid>("SampleList")!;
    }

    private async Task<Harness> OpenAsync(string? lastFolder = null)
    {
        var platform = new FakePlatform([
            new ComputerLocation("home", _home, LocationKind.Home),
            new ComputerLocation("Disk", _root, LocationKind.Drive),
        ]);
        var settings = new AppSettings { LastFolder = lastFolder ?? _music };
        var viewModel = new MainViewModel(platform, settings);
        var window = new MainWindow(viewModel, settings, new SettingsStore(_settingsPath));
        window.Show();
        var harness = new Harness(window, viewModel, platform);
        await WaitUntil(() => viewModel.Entries.Count > 0 && viewModel.Entries.All(e => !e.IsSample || e.Metadata is not null));
        return harness;
    }

    private static async Task WaitUntil(Func<bool> condition, int timeoutMs = 5000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException("Condition not met in time.");
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10);
        }
        Dispatcher.UIThread.RunJobs();
    }

    private static Point CenterOfRow(Harness h, string name)
    {
        h.Window.UpdateLayout();
        var row = h.List.GetVisualDescendants().OfType<DataGridRow>()
            .Single(r => r.DataContext is EntryViewModel e && e.Name == name);
        return row.TranslatePoint(new Point(40, row.Bounds.Height / 2), h.Window)!.Value;
    }

    private static void Press(Harness h, Key key, PhysicalKey physical, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        h.Window.KeyPress(key, modifiers, physical, null);
        h.Window.KeyRelease(key, modifiers, physical, null);
        Dispatcher.UIThread.RunJobs();
    }

    // ---------------------------------------------------------------- Startup and listing

    [AvaloniaFact]
    public async Task Opens_the_last_folder_with_subfolders_above_samples()
    {
        var h = await OpenAsync();

        Assert.Equal(_music, h.ViewModel.CurrentFolder);
        Assert.Equal(["Drums", "kick.wav", "snare.wav"], h.ViewModel.EntriesView.Cast<EntryViewModel>().Select(e => e.Name));
        Assert.Equal("2 samples · 1 folder", h.ViewModel.StatusText);
        Assert.Equal("0:00.10", h.ViewModel.Entries.Single(e => e.Name == "kick.wav").DurationText);
    }

    [AvaloniaFact]
    public async Task Tree_reveals_a_home_folder_under_Home_not_under_the_disk()
    {
        var h = await OpenAsync();
        await WaitUntil(() => h.ViewModel.TreeRoots.Count == 2 && h.ViewModel.TreeRoots[0].Children.Any(c => c.IsSelected));

        var home = h.ViewModel.TreeRoots[0];
        Assert.Equal("home", home.Name);
        Assert.True(home.IsExpanded);
        Assert.Equal(_music, home.Children.Single(c => c.IsSelected).FullPath);
        Assert.False(h.ViewModel.TreeRoots[1].IsExpanded);
    }

    [AvaloniaFact]
    public async Task Going_up_from_a_location_root_lists_the_locations()
    {
        var h = await OpenAsync();
        string fsRoot = Path.GetPathRoot(_root)!;

        await h.ViewModel.NavigateToAsync(fsRoot);
        await h.ViewModel.GoUpAsync();

        Assert.Null(h.ViewModel.CurrentFolder);
        Assert.Equal("This Mac", h.ViewModel.LocationText);
        Assert.Equal(["home", "Disk"], h.ViewModel.Entries.Select(e => e.Name));
        Assert.Equal(EntryKind.Home, h.ViewModel.Entries[0].Kind);
        Assert.Equal("2 locations", h.ViewModel.StatusText);
        Assert.False(h.ViewModel.CanGoUp);
    }

    // ---------------------------------------------------------------- Mouse

    [AvaloniaFact]
    public async Task Clicking_a_sample_plays_it_and_clicking_it_again_stops_it()
    {
        var h = await OpenAsync();
        var point = CenterOfRow(h, "kick.wav");

        h.Window.MouseDown(point, MouseButton.Left);
        Assert.Equal(_kick, h.Platform.Player.Playing); // plays on press
        h.Window.MouseUp(point, MouseButton.Left);
        Assert.Equal(_kick, h.Platform.Player.Playing);

        await Task.Delay(600); // not a double-click
        h.Window.MouseDown(point, MouseButton.Left);
        Assert.Equal(_kick, h.Platform.Player.Playing); // a playing sample only stops on release...
        h.Window.MouseUp(point, MouseButton.Left);
        Assert.Null(h.Platform.Player.Playing);          // ...so it can be dragged out while playing
    }

    [AvaloniaFact]
    public async Task Clicking_a_column_header_sorts_but_keeps_folders_on_top()
    {
        var h = await OpenAsync();
        h.Window.UpdateLayout();
        var sizeHeader = h.List.GetVisualDescendants().OfType<DataGridColumnHeader>()
            .Single(c => c.Content as string == "Size");
        var point = sizeHeader.TranslatePoint(new Point(sizeHeader.Bounds.Width / 2, sizeHeader.Bounds.Height / 2), h.Window)!.Value;
        int sortingEvents = 0;
        h.List.Sorting += (_, _) => sortingEvents++;

        h.Window.MouseMove(point);
        h.Window.MouseDown(point, MouseButton.Left);
        h.Window.MouseUp(point, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.True(sortingEvents > 0, $"no Sorting event; header bounds {sizeHeader.Bounds}, point {point}, hit {h.Window.InputHitTest(point)}");
        Assert.Equal(SortColumn.Size, h.ViewModel.SortColumn);
        Assert.False(h.ViewModel.SortDescending);
        Assert.Equal("Size ▲", sizeHeader.Content);

        h.Window.MouseDown(point, MouseButton.Left);
        h.Window.MouseUp(point, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.True(h.ViewModel.SortDescending);
        // Largest sample first, but the folder still leads.
        Assert.Equal(["Drums", "snare.wav", "kick.wav"], h.ViewModel.EntriesView.Cast<EntryViewModel>().Select(e => e.Name));
    }

    // ---------------------------------------------------------------- Keyboard

    [AvaloniaFact]
    public async Task Arrow_keys_move_the_selection_and_play_it()
    {
        var h = await OpenAsync();
        h.ViewModel.SelectedEntry = h.ViewModel.Entries.Single(e => e.Name == "kick.wav");
        h.List.Focus();
        Dispatcher.UIThread.RunJobs();

        Press(h, Key.Down, PhysicalKey.ArrowDown);

        Assert.Equal("snare.wav", h.ViewModel.SelectedEntry?.Name);
        Assert.Equal(_snare, h.Platform.Player.Playing);
    }

    [AvaloniaFact]
    public async Task Space_toggles_the_selected_sample()
    {
        var h = await OpenAsync();
        h.ViewModel.SelectedEntry = h.ViewModel.Entries.Single(e => e.Name == "snare.wav");
        h.List.Focus();

        Press(h, Key.Space, PhysicalKey.Space);
        Assert.Equal(_snare, h.Platform.Player.Playing);

        Press(h, Key.Space, PhysicalKey.Space);
        Assert.Null(h.Platform.Player.Playing);
    }

    [AvaloniaFact]
    public async Task Enter_opens_a_folder_and_Backspace_comes_back_with_it_selected()
    {
        var h = await OpenAsync();
        h.ViewModel.SelectedEntry = h.ViewModel.Entries.Single(e => e.Name == "Drums");
        h.List.Focus();

        Press(h, Key.Enter, PhysicalKey.Enter);
        await WaitUntil(() => h.ViewModel.CurrentFolder == _drums);

        Press(h, Key.Back, PhysicalKey.Backspace);
        await WaitUntil(() => h.ViewModel.CurrentFolder == _music);
        Assert.Equal("Drums", h.ViewModel.SelectedEntry?.Name);
    }

    [AvaloniaFact]
    public async Task Typing_in_the_filter_narrows_the_list_and_Escape_clears_it()
    {
        var h = await OpenAsync();
        var filter = h.Window.FindControl<TextBox>("FilterBox")!;
        filter.Focus();

        h.Window.KeyTextInput("kick");
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["kick.wav"], h.ViewModel.EntriesView.Cast<EntryViewModel>().Select(e => e.Name));
        Assert.EndsWith("1 match filter", h.ViewModel.StatusText);

        Press(h, Key.Escape, PhysicalKey.Escape);
        Assert.Equal("", h.ViewModel.FilterText);
        Assert.Equal(3, h.ViewModel.EntriesView.Count);
    }

    // ---------------------------------------------------------------- Waveform and settings

    [AvaloniaFact]
    public async Task Selecting_a_sample_loads_its_waveform()
    {
        var h = await OpenAsync();

        h.ViewModel.SelectedEntry = h.ViewModel.Entries.Single(e => e.Name == "kick.wav");
        await WaitUntil(() => h.ViewModel.SelectedPeaks is not null);

        Assert.Equal(2, h.ViewModel.SelectedPeaks!.BucketCount);
        Assert.Null(h.ViewModel.WaveformMessage);
    }

    [AvaloniaFact]
    public async Task Closing_saves_folder_playback_and_layout_settings()
    {
        var h = await OpenAsync();
        h.ViewModel.Volume = 0.3;
        h.ViewModel.Loop = true;
        h.ViewModel.SortBy(SortColumn.Duration);

        h.Window.Close();

        var saved = new SettingsStore(_settingsPath).Load();
        Assert.Equal(_music, saved.LastFolder);
        Assert.Equal(0.3, saved.Volume, precision: 3);
        Assert.True(saved.Loop);
        Assert.Equal("Duration", saved.SortColumn);
        Assert.NotNull(saved.Window);
        Assert.True(saved.TreeWidth > 50);
        Assert.Contains("Name", saved.ColumnWidths.Keys);
    }
}
