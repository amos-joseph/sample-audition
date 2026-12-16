using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SampleAudition.Core.Listing;
using SampleAudition.Core.Settings;
using SampleAudition.Desktop.ViewModels;

namespace SampleAudition.Desktop.Views;

public partial class MainWindow : Window
{
    /// <summary>Pointer travel (in DIPs) before a press on a sample becomes a drag.</summary>
    private const double DragThreshold = 4;

    /// <summary>
    /// Windows Explorer reads this to pick copy over move. On macOS the allowed-effects mask alone
    /// (copy only) is what makes Finder copy.
    /// </summary>
    private static readonly DataFormat<byte[]> PreferredDropEffect = DataFormat.CreateBytesPlatformFormat("Preferred DropEffect");

    private readonly MainViewModel _viewModel;
    private readonly AppSettings _settings;
    private readonly SettingsStore _settingsStore;

    /// <summary>Set while a navigation key is being handled, so the resulting selection change auto-plays.</summary>
    private bool _keyboardNavigating;

    /// <summary>The sample under the pointer since the last button press, until release or drag.</summary>
    private PressedSample? _press;

    /// <summary>Last size and position while the window was neither maximized nor minimized.</summary>
    private PixelPoint _normalPosition;
    private Size _normalSize;

    private sealed record PressedSample(EntryViewModel Entry, Point Origin, bool WasPlaying, PointerPressedEventArgs Args);

    // Needed by the XAML loader and previewer.
    public MainWindow() : this(null!, new AppSettings(), null!)
    {
    }

    public MainWindow(MainViewModel viewModel, AppSettings settings, SettingsStore settingsStore)
    {
        InitializeComponent();
        _viewModel = viewModel;
        _settings = settings;
        _settingsStore = settingsStore;
        DataContext = viewModel;
        if (viewModel is null) return; // design time

        string command = IsMac ? "⌘" : "Ctrl+";
        FilterBox.PlaceholderText = $"Filter ({command}F)";
        ToolTip.SetTip(FilterBox, $"Filter by name ({command}F, Esc to clear)");
        ToolTip.SetTip(UpButton, IsMac ? "Up one level (⌘↑ or Delete)" : "Up one level (Backspace)");

        RestoreLayout();
        UpdateSortIndicators();

        _viewModel.NavigationCompleted += OnNavigationCompleted;
        _viewModel.PropertyChanged += OnViewModelPropertyChanged;

        AddHandler(KeyDownEvent, Window_KeyDown, RoutingStrategies.Tunnel);
        SampleList.AddHandler(KeyDownEvent, SampleList_KeyDown, RoutingStrategies.Tunnel);
        SampleList.AddHandler(PointerPressedEvent, SampleList_PointerPressed, RoutingStrategies.Tunnel);
        SampleList.AddHandler(PointerMovedEvent, SampleList_PointerMoved, RoutingStrategies.Tunnel);
        SampleList.AddHandler(PointerReleasedEvent, SampleList_PointerReleased, RoutingStrategies.Tunnel);
        SampleList.DoubleTapped += SampleList_DoubleTapped;
        SampleList.SelectionChanged += SampleList_SelectionChanged;
        SampleList.Sorting += SampleList_Sorting;
        FilterBox.AddHandler(KeyDownEvent, FilterBox_KeyDown, RoutingStrategies.Tunnel);
        Waveform.SeekRequested += (_, fraction) => _viewModel.SeekSelected(fraction);

        PositionChanged += (_, _) => RememberNormalBounds();
        Resized += (_, _) => RememberNormalBounds();
        Opened += async (_, _) => await _viewModel.InitializeAsync();
        Closing += OnClosing;
    }

    private static bool IsMac => OperatingSystem.IsMacOS();

    /// <summary>Cmd on macOS, Ctrl elsewhere.</summary>
    private KeyModifiers CommandModifier =>
        Application.Current?.PlatformSettings?.HotkeyConfiguration.CommandModifiers ?? (IsMac ? KeyModifiers.Meta : KeyModifiers.Control);

    private ColumnDefinition TreeColumn => BrowserGrid.ColumnDefinitions[0];
    private RowDefinition WaveformRow => RootGrid.RowDefinitions[3];

    // ---------------------------------------------------------------- Layout persistence

    private void RestoreLayout()
    {
        if (_settings.Window is { Width: > 0, Height: > 0 } w && IsOnScreen(w))
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Position = new PixelPoint((int)w.Left, (int)w.Top);
            Width = w.Width;
            Height = w.Height;
            if (w.Maximized) WindowState = WindowState.Maximized;
        }
        else
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }
        _normalPosition = Position;
        _normalSize = new Size(Width, Height);

        if (_settings.TreeWidth is > 50) TreeColumn.Width = new GridLength(_settings.TreeWidth.Value);
        if (_settings.WaveformHeight is > 40) WaveformRow.Height = new GridLength(_settings.WaveformHeight.Value);

        foreach (var column in SampleList.Columns)
        {
            if (column.SortMemberPath is { } key && _settings.ColumnWidths.TryGetValue(key, out double width) && width > 10)
                column.Width = new DataGridLength(width);
        }
    }

    /// <summary>Guards against restoring onto a monitor that has since been unplugged. Left/Top are screen pixels.</summary>
    private bool IsOnScreen(WindowPlacement w)
    {
        var titleBar = new PixelRect((int)w.Left, (int)w.Top, (int)Math.Max(w.Width, 100), 40);
        return Screens.All.Any(s => s.Bounds.Intersects(titleBar));
    }

    private void RememberNormalBounds()
    {
        if (WindowState != WindowState.Normal) return;
        _normalPosition = Position;
        _normalSize = ClientSize;
    }

    private void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        RememberNormalBounds();
        _settings.Window = new WindowPlacement
        {
            Left = _normalPosition.X,
            Top = _normalPosition.Y,
            Width = _normalSize.Width,
            Height = _normalSize.Height,
            Maximized = WindowState is WindowState.Maximized or WindowState.FullScreen,
        };
        _settings.TreeWidth = TreeColumn.ActualWidth;
        _settings.WaveformHeight = WaveformRow.ActualHeight;
        foreach (var column in SampleList.Columns)
        {
            if (column.SortMemberPath is { } key) _settings.ColumnWidths[key] = column.ActualWidth;
        }
        _viewModel.SaveTo(_settings);

        try
        {
            _settingsStore.Save(_settings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Not worth blocking exit over; the previous settings stay in place.
        }

        _viewModel.Dispose();
    }

    // ---------------------------------------------------------------- Navigation

    private void OnNavigationCompleted(object? sender, NavigationCompletedEventArgs e)
    {
        if (!e.FocusList) return;

        // Wait for the list to generate its rows, then put keyboard focus in it so arrow keys work.
        Dispatcher.UIThread.Post(() =>
        {
            if (e.Selected is { } selected) SampleList.ScrollIntoView(selected, null);
            SampleList.Focus();
        }, DispatcherPriority.Loaded);
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.SortColumn) or nameof(MainViewModel.SortDescending))
            UpdateSortIndicators();
    }

    private async void UpButton_Click(object? sender, RoutedEventArgs e) => await _viewModel.GoUpAsync();

    private async void SampleList_DoubleTapped(object? sender, TappedEventArgs e)
    {
        if (RowEntry(e.Source) is { IsFolder: true } entry)
        {
            e.Handled = true;
            await _viewModel.OpenAsync(entry);
        }
    }

    // ---------------------------------------------------------------- Keyboard

    private void Window_KeyDown(object? sender, KeyEventArgs e)
    {
        var command = CommandModifier;
        bool inTextBox = FocusManager?.GetFocusedElement() is TextBox;

        if (e.Key == Key.F && e.KeyModifiers == command)
        {
            FilterBox.Focus();
            FilterBox.SelectAll();
            e.Handled = true;
        }
        else if (e.Key == Key.Back && e.KeyModifiers == KeyModifiers.None && !inTextBox)
        {
            _ = _viewModel.GoUpAsync();
            e.Handled = true;
        }
        // Finder's shortcuts: Cmd+Up for the enclosing folder, Cmd+Down to open the selection.
        else if (IsMac && e.KeyModifiers == KeyModifiers.Meta && e.Key == Key.Up && !inTextBox)
        {
            _ = _viewModel.GoUpAsync();
            e.Handled = true;
        }
        else if (IsMac && e.KeyModifiers == KeyModifiers.Meta && e.Key == Key.Down && !inTextBox
                 && _viewModel.SelectedEntry is { } selected)
        {
            _ = _viewModel.OpenAsync(selected);
            e.Handled = true;
        }
    }

    private async void SampleList_KeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Up or Key.Down or Key.PageUp or Key.PageDown or Key.Home or Key.End:
                _keyboardNavigating = true;
                // Cleared after the DataGrid has processed the key and changed the selection.
                Dispatcher.UIThread.Post(() => _keyboardNavigating = false, DispatcherPriority.Background);
                break;

            case Key.Space when _viewModel.SelectedEntry is { IsSample: true } sample:
                e.Handled = true;
                await _viewModel.ToggleAsync(sample);
                break;

            // Handled here so the DataGrid doesn't treat Enter as "move to the next row".
            case Key.Enter or Key.Return:
                e.Handled = true;
                if (_viewModel.SelectedEntry is { } entry) await _viewModel.OpenAsync(entry);
                break;
        }
    }

    private async void SampleList_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_keyboardNavigating && _viewModel.SelectedEntry is { IsSample: true } sample)
            await _viewModel.PlayAsync(sample);
    }

    private void FilterBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            _viewModel.FilterText = "";
            SampleList.Focus();
            e.Handled = true;
        }
        else if (e.Key is Key.Down or Key.Enter or Key.Return)
        {
            SampleList.Focus();
            e.Handled = true;
        }
    }

    // ---------------------------------------------------------------- Mouse: click to play, drag to copy

    private void SampleList_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        _press = null;
        if (!e.GetCurrentPoint(SampleList).Properties.IsLeftButtonPressed || e.ClickCount > 1) return;
        if (RowEntry(e.Source) is not { IsSample: true } entry) return;

        bool wasPlaying = _viewModel.IsPlaying(entry);
        _press = new PressedSample(entry, e.GetPosition(SampleList), wasPlaying, e);

        // Play straight away on press. Clicking the sample that's already playing stops it,
        // but only on release, so you can still drag a playing sample out without stopping it.
        if (!wasPlaying) _ = _viewModel.PlayAsync(entry);
    }

    private async void SampleList_PointerMoved(object? sender, PointerEventArgs e)
    {
        if (_press is not { } press || !e.GetCurrentPoint(SampleList).Properties.IsLeftButtonPressed) return;

        var delta = e.GetPosition(SampleList) - press.Origin;
        if (Math.Abs(delta.X) < DragThreshold && Math.Abs(delta.Y) < DragThreshold) return;

        _press = null;
        await StartFileDragAsync(press);
    }

    private async void SampleList_PointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_press is not { } press) return;
        _press = null;
        if (press.WasPlaying && _viewModel.IsPlaying(press.Entry)) await _viewModel.ToggleAsync(press.Entry);
    }

    /// <summary>
    /// Drags the file to Finder, Explorer or a DAW. Only "copy" is offered, so the file manager never
    /// moves it out of the sample library (which both do by default for drags within one disk).
    /// </summary>
    private async Task StartFileDragAsync(PressedSample press)
    {
        string path = press.Entry.FullPath;
        if (!File.Exists(path)) return;
        if (await StorageProvider.TryGetFileFromPathAsync(path) is not { } file) return;

        var item = new DataTransferItem();
        item.SetFile(file);
        if (OperatingSystem.IsWindows()) item.Set(PreferredDropEffect, BitConverter.GetBytes((int)DragDropEffects.Copy));

        var transfer = new DataTransfer();
        transfer.Add(item);
        await DragDrop.DoDragDropAsync(press.Args, transfer, DragDropEffects.Copy);
    }

    /// <summary>The list entry for the row containing <paramref name="source"/>, if any (not headers or empty space).</summary>
    private static EntryViewModel? RowEntry(object? source) =>
        (source as Visual)?.FindAncestorOfType<DataGridRow>(includeSelf: true)?.DataContext as EntryViewModel;

    // ---------------------------------------------------------------- Sorting

    private void SampleList_Sorting(object? sender, DataGridColumnEventArgs e)
    {
        // The view model's comparer does the sorting (folders stay on top); stop the grid applying its own.
        e.Handled = true;
        if (Enum.TryParse<SortColumn>(e.Column.SortMemberPath, out var column)) _viewModel.SortBy(column);
    }

    private void UpdateSortIndicators()
    {
        foreach (var column in SampleList.Columns)
        {
            if (column.SortMemberPath is not { } key) continue;
            string title = HeaderTitle(key);
            bool active = Enum.TryParse<SortColumn>(key, out var c) && c == _viewModel.SortColumn;
            column.Header = active ? $"{title} {(_viewModel.SortDescending ? "▼" : "▲")}" : title;
        }
    }

    private static string HeaderTitle(string key) => key switch
    {
        "Duration" => "Length",
        "SampleRate" => "Rate",
        "BitDepth" => "Bits",
        "Bpm" => "BPM",
        _ => key,
    };
}
