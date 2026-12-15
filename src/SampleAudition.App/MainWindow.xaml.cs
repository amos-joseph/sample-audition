using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using SampleAudition.App.ViewModels;
using SampleAudition.Core.Listing;
using SampleAudition.Core.Settings;

namespace SampleAudition.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly AppSettings _settings;
    private readonly SettingsStore _settingsStore;

    /// <summary>Set while a navigation key is being handled, so the resulting selection change auto-plays.</summary>
    private bool _keyboardNavigating;

    /// <summary>The sample under the mouse since the last button press, until release or drag.</summary>
    private PressedSample? _press;

    private sealed record PressedSample(EntryViewModel Entry, Point Origin, bool WasPlaying);

    public MainWindow(MainViewModel viewModel, AppSettings settings, SettingsStore settingsStore)
    {
        InitializeComponent();
        _viewModel = viewModel;
        _settings = settings;
        _settingsStore = settingsStore;
        DataContext = viewModel;

        RestoreLayout();
        UpdateSortIndicators();

        _viewModel.NavigationCompleted += OnNavigationCompleted;
        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        PreviewKeyDown += Window_PreviewKeyDown;
        Loaded += async (_, _) => await _viewModel.InitializeAsync();
        Closing += OnClosing;
    }

    // ---------------------------------------------------------------- Layout persistence

    private void RestoreLayout()
    {
        if (_settings.Window is { Width: > 0, Height: > 0 } w && IsOnScreen(w))
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = w.Left;
            Top = w.Top;
            Width = w.Width;
            Height = w.Height;
            if (w.Maximized) WindowState = WindowState.Maximized;
        }
        else
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        if (_settings.TreeWidth is > 50) TreeColumn.Width = new GridLength(_settings.TreeWidth.Value);
        if (_settings.WaveformHeight is > 40) WaveformRow.Height = new GridLength(_settings.WaveformHeight.Value);

        foreach (var column in SampleGrid.Columns)
        {
            if (ColumnKey(column) is { } key && _settings.ColumnWidths.TryGetValue(key, out double width) && width > 10)
                column.Width = width;
        }
    }

    /// <summary>Guards against restoring onto a monitor that has since been unplugged.</summary>
    private static bool IsOnScreen(WindowPlacement w)
    {
        var screen = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        return screen.IntersectsWith(new Rect(w.Left, w.Top, Math.Max(w.Width, 100), 40));
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        var bounds = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
        _settings.Window = new WindowPlacement
        {
            Left = bounds.Left,
            Top = bounds.Top,
            Width = bounds.Width,
            Height = bounds.Height,
            Maximized = WindowState == WindowState.Maximized,
        };
        _settings.TreeWidth = TreeColumn.ActualWidth;
        _settings.WaveformHeight = WaveformRow.ActualHeight;
        foreach (var column in SampleGrid.Columns)
        {
            if (ColumnKey(column) is { } key) _settings.ColumnWidths[key] = column.ActualWidth;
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

    private static string? ColumnKey(GridViewColumn column) => (column.Header as GridViewColumnHeader)?.Tag as string;

    // ---------------------------------------------------------------- Navigation

    private void OnNavigationCompleted(object? sender, NavigationCompletedEventArgs e)
    {
        if (!e.FocusList) return;

        // Wait for the list to generate its rows, then put keyboard focus in it so arrow keys work.
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (e.Selected is { } selected)
            {
                SampleList.ScrollIntoView(selected);
                SampleList.UpdateLayout();
                if (SampleList.ItemContainerGenerator.ContainerFromItem(selected) is ListViewItem item)
                {
                    item.Focus();
                    return;
                }
            }
            SampleList.Focus();
        });
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.SortColumn) or nameof(MainViewModel.SortDescending))
            UpdateSortIndicators();
    }

    private async void UpButton_Click(object sender, RoutedEventArgs e) => await _viewModel.GoUpAsync();

    private void TreeViewItem_Selected(object sender, RoutedEventArgs e)
    {
        // Selected bubbles: only react for the item that was actually selected.
        if (e.OriginalSource is TreeViewItem item && ReferenceEquals(sender, item))
        {
            item.BringIntoView();
            e.Handled = true;
        }
    }

    private async void ListViewItem_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is ListViewItem { DataContext: EntryViewModel { IsFolder: true } entry })
        {
            e.Handled = true;
            await _viewModel.OpenAsync(entry);
        }
    }

    // ---------------------------------------------------------------- Keyboard

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        {
            FilterBox.Focus();
            FilterBox.SelectAll();
            e.Handled = true;
        }
        else if (e.Key == Key.Back && Keyboard.FocusedElement is not TextBox)
        {
            _ = _viewModel.GoUpAsync();
            e.Handled = true;
        }
    }

    private async void SampleList_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Up or Key.Down or Key.PageUp or Key.PageDown or Key.Home or Key.End:
                _keyboardNavigating = true;
                // Cleared after the ListView has processed the key and changed the selection.
                _ = Dispatcher.BeginInvoke(DispatcherPriority.Background, () => _keyboardNavigating = false);
                break;

            case Key.Space when _viewModel.SelectedEntry is { IsSample: true } sample:
                e.Handled = true;
                await _viewModel.ToggleAsync(sample);
                break;

            case Key.Enter when _viewModel.SelectedEntry is { } entry:
                e.Handled = true;
                await _viewModel.OpenAsync(entry);
                break;
        }
    }

    private async void SampleList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_keyboardNavigating && _viewModel.SelectedEntry is { IsSample: true } sample)
            await _viewModel.PlayAsync(sample);
    }

    private void FilterBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            _viewModel.FilterText = "";
            SampleList.Focus();
            e.Handled = true;
        }
        else if (e.Key is Key.Down or Key.Enter)
        {
            SampleList.Focus();
            e.Handled = true;
        }
    }

    // ---------------------------------------------------------------- Mouse: click to play, drag to copy

    private void SampleList_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _press = null;
        if (FindAncestor<ListViewItem>(e.OriginalSource as DependencyObject) is not { DataContext: EntryViewModel entry }
            || !entry.IsSample)
            return;

        bool wasPlaying = _viewModel.IsPlaying(entry);
        _press = new PressedSample(entry, e.GetPosition(SampleList), wasPlaying);

        // Play straight away on press. Clicking the sample that's already playing stops it,
        // but only on release, so you can still drag a playing sample out without stopping it.
        if (!wasPlaying) _ = _viewModel.PlayAsync(entry);
    }

    private void SampleList_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (_press is not { } press || e.LeftButton != MouseButtonState.Pressed) return;

        var delta = e.GetPosition(SampleList) - press.Origin;
        if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;

        _press = null;
        StartFileDrag(press.Entry.FullPath);
    }

    private async void SampleList_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_press is not { } press) return;
        _press = null;
        if (press.WasPlaying && _viewModel.IsPlaying(press.Entry)) await _viewModel.ToggleAsync(press.Entry);
    }

    /// <summary>
    /// Drags the file to Explorer or a DAW. Only "copy" is offered, so Explorer never moves
    /// the file out of the sample library (its default for same-drive drags).
    /// </summary>
    private void StartFileDrag(string path)
    {
        if (!File.Exists(path)) return;

        var data = new DataObject(DataFormats.FileDrop, new[] { path });
        // Tells Explorer the preferred action is copy, not move.
        data.SetData("Preferred DropEffect", new MemoryStream(BitConverter.GetBytes((int)DragDropEffects.Copy)));
        DragDrop.DoDragDrop(SampleList, data, DragDropEffects.Copy);
    }

    private static T? FindAncestor<T>(DependencyObject? element) where T : DependencyObject
    {
        while (element is not null and not T)
        {
            element = element is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(element)
                : LogicalTreeHelper.GetParent(element);
        }
        return element as T;
    }

    // ---------------------------------------------------------------- Sorting

    private void ColumnHeader_Click(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is GridViewColumnHeader { Tag: string tag } && Enum.TryParse<SortColumn>(tag, out var column))
            _viewModel.SortBy(column);
    }

    private void UpdateSortIndicators()
    {
        foreach (var column in SampleGrid.Columns)
        {
            if (column.Header is not GridViewColumnHeader { Tag: string tag } header) continue;
            string title = HeaderTitle(tag);
            bool active = Enum.TryParse<SortColumn>(tag, out var c) && c == _viewModel.SortColumn;
            header.Content = active ? $"{title} {(_viewModel.SortDescending ? "▼" : "▲")}" : title;
        }
    }

    private static string HeaderTitle(string tag) => tag switch
    {
        "Duration" => "Length",
        "SampleRate" => "Rate",
        "BitDepth" => "Bits",
        "Bpm" => "BPM",
        _ => tag,
    };

    // ---------------------------------------------------------------- Waveform

    private void Waveform_SeekRequested(object? sender, double fraction) => _viewModel.SeekSelected(fraction);
}
