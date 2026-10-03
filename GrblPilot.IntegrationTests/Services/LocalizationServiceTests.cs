using Avalonia;
using Avalonia.Headless.XUnit;
using GrblPilot.Avalonia.App.Services;

namespace GrblPilot.IntegrationTests.Services;

/// <summary>
/// Language switching happens by swapping the merged string dictionary, so the UI updates
/// without a restart (previously the language dialog only changed a culture field).
/// </summary>
public class LocalizationServiceTests
{
    [AvaloniaFact]
    public void Apply_Switches_Strings_Immediately()
    {
        var service = new LocalizationService();

        try
        {
            service.Apply("ko-KR");
            Resource("Menu_File").Should().Be("파일(_F)");

            service.Apply("en-US");
            service.CurrentCulture.Should().Be("en-US");
            Resource("Menu_File").Should().Be("_File");
            Resource("Grbl_SpindleSection").Should().Be("Spindle");

            service.Apply("ko-KR");
            Resource("Grbl_SpindleSection").Should().Be("주축 (Spindle)");
        }
        finally
        {
            service.Apply(LocalizationService.DefaultCulture);
        }
    }

    [AvaloniaFact]
    public void Unsupported_Culture_Falls_Back_To_The_Default()
    {
        var service = new LocalizationService();

        try
        {
            service.Apply("fr-FR");

            service.CurrentCulture.Should().Be(LocalizationService.DefaultCulture);
            Resource("Menu_File").Should().Be("파일(_F)", "an unsupported language must never leave the UI without strings");
        }
        finally
        {
            service.Apply(LocalizationService.DefaultCulture);
        }
    }

    [AvaloniaFact]
    public void SupportedCultures_Are_All_Available()
    {
        var service = new LocalizationService();

        service.SupportedCultures.Should().Contain("ko-KR").And.Contain("en-US");
        foreach (var culture in service.SupportedCultures)
            LocalizationService.Normalize(culture).Should().Be(culture);
    }

    private static string? Resource(string key) =>
        Application.Current!.TryGetResource(key, null, out var value) ? value as string : null;
}
