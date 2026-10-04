using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using GrblPilot.Avalonia.App.Services;
using GrblPilot.Avalonia.App.Features.AppConfig;
using GrblPilot.UI.Services;
using GrblPilot.UI.Features.AppConfig;

namespace GrblPilot.IntegrationTests.UI;

/// <summary>
/// Regression tests for the application settings view. Its language combo used to
/// hardcode six <c>ComboBoxItem</c>s against two supported cultures and bind only
/// <c>SelectedIndex</c>, so choosing "English" applied Korean and the four extra
/// languages did nothing (docs/avalonia-app-review.md, finding A-1).
/// </summary>
public class AppConfigViewTests
{
    private static (Window Host, AppConfigViewModel ViewModel, ILocalizationService Localization) Show()
    {
        var localization = Substitute.For<ILocalizationService>();
        localization.SupportedCultures.Returns(new[] { "ko-KR", "en-US" });

        // A path that does not exist yet: the service starts from defaults and never writes.
        var config = new AppConfigService(
            diagnostics: null,
            filePath: Path.Combine(Path.GetTempPath(), $"grblpilot-cfg-{Guid.NewGuid():N}.json"));

        var viewModel = new AppConfigViewModel(config, theme: null, localization: localization);
        var host = new Window
        {
            Content = new AppConfigView { DataContext = viewModel },
            Width = 640,
            Height = 520,
        };
        host.Show();
        return (host, viewModel, localization);
    }

    /// <summary>The language combo is the only one with an item per supported culture.</summary>
    private static ComboBox LanguageCombo(Window host) =>
        host.GetLogicalDescendants().OfType<ComboBox>().Single(c => c.ItemCount == 2);

    [AvaloniaFact]
    public void LanguageCombo_Offers_OneItemPerSupportedCulture()
    {
        var (host, _, _) = Show();

        var combo = LanguageCombo(host);

        combo.Items.OfType<LanguageOption>().Select(o => o.Code)
            .Should().Equal("ko-KR", "en-US");
    }

    [AvaloniaFact]
    public void LanguageCombo_FirstItem_IsKorean()
    {
        var (host, _, _) = Show();

        LanguageCombo(host).Items.OfType<LanguageOption>().First().Name
            .Should().Be("한국어", "index 0 must be the default culture, not a different language");
    }

    [AvaloniaFact]
    public void LanguageCombo_ShowsAndApplies_TheSelectedCulture()
    {
        var (host, viewModel, localization) = Show();
        var combo = LanguageCombo(host);

        combo.SelectedIndex.Should().Be(viewModel.SelectedLanguageIndex,
            "the combo must display the persisted selection");

        combo.SelectedIndex = 1;
        viewModel.SelectedLanguageIndex.Should().Be(1);
        localization.Received(1).Apply("en-US");
    }
}
