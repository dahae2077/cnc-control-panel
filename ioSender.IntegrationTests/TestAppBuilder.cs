using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Themes.Fluent;

[assembly: AvaloniaTestApplication(typeof(ioSender.IntegrationTests.TestAppBuilder))]

namespace ioSender.IntegrationTests;

/// <summary>
/// Builds the headless Avalonia application for E2E UI testing.
/// Mirrors the production <c>App</c> (Fluent theme + shared converters) so that
/// views resolve the same <c>StaticResource</c> keys they do at runtime.
/// </summary>
public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<TestApp>()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions());
}

/// <summary>
/// Headless Avalonia Application. Merges the same converter dictionary that the
/// production <c>ioSender.Avalonia.App.App</c> merges, so StaticResource lookups
/// behave exactly as in the real app.
/// </summary>
public class TestApp : Application
{
    /// <summary>URI of the converter dictionary shared with the production App.axaml.</summary>
    public const string SharedConvertersUri =
        "avares://ioSender.Avalonia.App/Converters/Converters.axaml";

    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        var uri = new Uri(SharedConvertersUri);
        Resources.MergedDictionaries.Add(new ResourceInclude(uri) { Source = uri });
    }
}


