using Avalonia.Headless.XUnit;
using GrblPilot.E2ETests.Support;
using Xunit.Abstractions;

namespace GrblPilot.E2ETests.Scenarios;

/// <summary>
/// Switching the language must re-render the strings that are already on screen, which only
/// works because the views resolve them as dynamic resources.
/// </summary>
[Collection(E2ECollection.Name)]
public class LanguageE2ETests(ITestOutputHelper output) : E2ETestBase(output)
{
    [AvaloniaFact]
    public void SwitchingLanguage_ReRenders_TheVisibleStrings()
    {
        RunScenario("language-switch-re-renders", session =>
        {
            session.Window.TextDump().Should().Contain("상태:",
                "the default culture is Korean, so the status bar reads '상태:'");

            session.AppConfig.Languages.Should().HaveCount(2, "Korean and English are the supported cultures");
            session.AppConfig.SelectedLanguageIndex = 1; // en-US
            E2EInput.PumpFrame();

            session.Window.TextDump().Should().Contain("State:",
                "switching to English must re-render the already-visible strings");
        });
    }
}
