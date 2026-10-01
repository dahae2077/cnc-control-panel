using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using ioSender.Avalonia.App;
using ioSender.Avalonia.App.Services;

[assembly: AvaloniaTestApplication(typeof(ioSender.IntegrationTests.TestAppBuilder))]

namespace ioSender.IntegrationTests;

/// <summary>
/// Builds the headless Avalonia application for E2E UI testing.
/// </summary>
public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<TestApp>()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions());
}

/// <summary>
/// Headless Avalonia Application. Installs exactly the same themes, resources and default
/// culture as the production <c>ioSender.Avalonia.App.App</c>, so <c>StaticResource</c>
/// lookups, control themes and visible strings behave as they do in the real app.
/// </summary>
public class TestApp : Application
{
    public override void Initialize()
    {
        AppThemes.Install(this);
        LocalizationService.Install(this, LocalizationService.DefaultCulture);
    }
}
