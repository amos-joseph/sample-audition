using Avalonia;
using Avalonia.Headless;
using SampleAudition.Desktop;
using SampleAudition.Desktop.Tests;

[assembly: AvaloniaTestApplication(typeof(TestApp))]

namespace SampleAudition.Desktop.Tests;

/// <summary>Runs the real App (theme, DataGrid styles, icons) on Avalonia's headless platform.</summary>
public static class TestApp
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UseHeadless(new AvaloniaHeadlessPlatformOptions());
}
