using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using SampleAudition.Core.Settings;
using SampleAudition.Desktop.Platform;
using SampleAudition.Desktop.ViewModels;
using SampleAudition.Desktop.Views;

namespace SampleAudition.Desktop;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // A bad file or a flaky device should never take the whole app down.
            Dispatcher.UIThread.UnhandledException += OnUnhandledException;
            TaskScheduler.UnobservedTaskException += (_, args) => args.SetObserved();

            // Closing the window quits, on macOS too.
            desktop.ShutdownMode = ShutdownMode.OnMainWindowClose;

            var settingsStore = SettingsStore.CreateDefault();
            var settings = settingsStore.Load();
            var viewModel = new MainViewModel(PlatformServices.ForCurrentOs(), settings);
            desktop.MainWindow = new MainWindow(viewModel, settings, settingsStore);
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static void OnUnhandledException(object? sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        _ = MessageDialog.ShowAsync(MainWindowOrNull(), "SampleAudition", $"Something went wrong:\n\n{e.Exception.Message}");
    }

    private void About_Click(object? sender, EventArgs e)
    {
        string version = typeof(App).Assembly.GetName().Version?.ToString(3) ?? "";
        _ = MessageDialog.ShowAsync(MainWindowOrNull(), "About SampleAudition",
            $"SampleAudition {version}\n\nA sample browser with one-click preview.\n\nIcons: Fluent UI System Icons © Microsoft (MIT).");
    }

    private static Window? MainWindowOrNull() =>
        (Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
}
