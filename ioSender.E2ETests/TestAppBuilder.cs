using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using ioSender.Avalonia.App;
using ioSender.Avalonia.App.Services;

[assembly: AvaloniaTestApplication(typeof(ioSender.E2ETests.TestAppBuilder))]

namespace ioSender.E2ETests;

/// <summary>
/// Builds the headless Avalonia application for the end-to-end tests.
/// <para>
/// Headless drawing is turned <b>off</b> and Skia is used so a failing scenario can save a
/// real screenshot (<see cref="Avalonia.Headless.HeadlessWindowExtensions.CaptureRenderedFrame"/>)
/// as a debugging artifact.
/// </para>
/// </summary>
public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<TestApp>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

/// <summary>
/// Headless Avalonia application that installs the same themes, resources and default
/// culture as the production <c>ioSender.Avalonia.App.App</c>.
/// </summary>
public class TestApp : Application
{
    public override void Initialize()
    {
        AppThemes.Install(this);
        LocalizationService.Install(this, LocalizationService.DefaultCulture);
    }
}
