using System.Windows;
using System.Windows.Threading;
using SampleAudition.App.Audio;
using SampleAudition.App.ViewModels;
using SampleAudition.Core.Settings;

namespace SampleAudition.App;

public partial class App : Application
{
    private SettingsStore? _settingsStore;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // A bad file or a flaky device should never take the whole app down.
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        TaskScheduler.UnobservedTaskException += (_, args) => args.SetObserved();

        _settingsStore = SettingsStore.CreateDefault();
        var settings = _settingsStore.Load();

        var viewModel = new MainViewModel(new NAudioPlayer(Dispatcher), settings);
        var window = new MainWindow(viewModel, settings, _settingsStore);
        MainWindow = window;
        window.Show();
    }

    private static void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(
            $"Something went wrong:\n\n{e.Exception.Message}",
            "SampleAudition",
            MessageBoxButton.OK,
            MessageBoxImage.Warning);
        e.Handled = true;
    }
}
