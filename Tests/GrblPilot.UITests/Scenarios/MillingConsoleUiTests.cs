/*
 * MillingConsoleUiTests.cs - part of GrblPilot UI tests
 *
 * The milling console as the operator gets it: the tab that leads with it, the eight-step band, the
 * talk, the picture, the answer board, and the keys that answer a question without a keyboard.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

using System.IO;
using GrblPilot.Core.Milling;
using GrblPilot.UI.Features.Milling;
using Xunit.Abstractions;

namespace GrblPilot.UITests.Scenarios;

/// <summary>
/// The console's own page, driven through the real shell.
/// </summary>
/// <remarks>
/// What only a rendered page can show is checked here: that the band, the talk, the question, the
/// picture, the answer board and the keys are laid out and on screen together, that pressing a big
/// word moves the conversation, and that a number can be answered with the keypad alone — no field,
/// no keyboard, no G-word.
/// </remarks>
[Collection(UiCollection.Name)]
public sealed class MillingConsoleUiTests(ITestOutputHelper output) : UiTestBase(output)
{
    /// <summary>Everything the operator sees and presses on the page as it opens, by automation id.</summary>
    private static readonly string[] ConsoleIds =
    [
        "milling.console",
        // The eight-step band, first and last: what it is and where it ends.
        "milling.band", "milling.band.1", "milling.band.8",
        // The talk, the question pending at its foot, and the picture beside it.
        "milling.text.talk", "milling.text.question",
        "milling.preview", "milling.text.state", "milling.text.progress",
        // ①'s answers, and the keys that are always in the same place.
        "milling.answers",
        "milling.choice.stock:recommended", "milling.choice.stock:last", "milling.choice.stock:custom",
        "milling.button.undo", "milling.button.help", "milling.button.emergency",
    ];

    [Fact]
    public void TheConsole_LeadsTheMillingTab_WithItsBandTalkAndKeys() =>
        RunScenario("milling-console-panel", (session, artifacts) =>
        {
            session.Ui.SelectTab("shell.tab.milling");
            session.Ui.SelectTab("milling.tab.console");

            session.Main.MainTabIndex.Should().Be(2, "the console is on the rail's milling tab");
            session.Main.MillingConsole.Step.Should().Be(MillingConsoleStep.Stock,
                "the conversation opens on the stock");

            foreach (string id in ConsoleIds)
            {
                session.Ui.IsVisibleAndSized(id).Should().BeTrue(
                    $"'{id}' must be on screen: {session.Ui.Describe(id)}");
            }

            // A page shot of its own, so the page can be looked at rather than only counted.
            string page = Path.Combine(artifacts.Root, "milling-console.png");
            session.Ui.CaptureElement("milling.console", page);
            Output.WriteLine($"milling console page: {page}");

            session.Ui.Capture(artifacts.ScreenPath);
        });

    /// <summary>
    /// A big word is a command, not a label: pressing ①'s recommendation reads it back, moves the band
    /// to ②, and offers the cutters in the board's place.
    /// </summary>
    [Fact]
    public void PressingTheRecommendedStock_MovesTheConversationToTheCutter() =>
        RunScenario("milling-console-answer", (session, _) =>
        {
            session.Ui.SelectTab("shell.tab.milling");
            session.Ui.SelectTab("milling.tab.console");

            session.Ui.Invoke("milling.choice.stock:recommended");
            session.Ui.Pump();

            session.Main.MillingConsole.Step.Should().Be(MillingConsoleStep.Tool);
            session.Main.MillingConsole.Job.Stock.Width.Should().Be(100);

            session.Ui.WaitFor(() => session.Ui.Find("milling.choice.tool:EndMill:6") is not null,
                    TimeSpan.FromSeconds(5))
                .Should().BeTrue($"the cutter keys must be realized\n{session.DumpState()}");
            session.Ui.IsVisibleAndSized("milling.choice.tool:EndMill:6").Should().BeTrue(
                "the cutter the console recommends is the first big word of ②");
            session.Ui.Find("milling.choice.stock:recommended").Should().BeNull(
                "①'s answers are gone: a step takes only its own");
        });

    /// <summary>
    /// A number is answered on the keypad: a field to choose, digits to press, "확인" to say it. ② asks
    /// for one number, so the same keypad serves every step that takes one — and nothing is typed.
    /// </summary>
    [Fact]
    public void TheKeypad_AnswersANumberWithNoKeyboard() =>
        RunScenario("milling-console-keypad", (session, _) =>
        {
            session.Ui.SelectTab("shell.tab.milling");
            session.Ui.SelectTab("milling.tab.console");

            session.Ui.WaitFor(() => session.Ui.Find("milling.choice.stock:recommended") is not null,
                    TimeSpan.FromSeconds(5))
                .Should().BeTrue($"① must offer its answers\n{session.DumpState()}");
            session.Ui.Invoke("milling.choice.stock:recommended");

            session.Ui.WaitFor(() => session.Ui.Find("milling.key.field.diameter") is not null,
                    TimeSpan.FromSeconds(5))
                .Should().BeTrue($"② must ask for its one number\n{session.DumpState()}");
            session.Ui.IsVisibleAndSized("milling.key.confirm").Should().BeTrue();

            session.Ui.Invoke("milling.key.field.diameter");
            session.Ui.Invoke("milling.key.clear");
            session.Ui.Invoke("milling.key.4");
            session.Ui.Invoke("milling.key.confirm");
            session.Ui.Pump();

            session.Main.MillingConsole.Tool.Diameter.Should().Be(4, "the keypad said four millimetres");
            session.Main.MillingConsole.Step.Should().Be(MillingConsoleStep.Origin,
                "the cutter has been answered, so the zero is next");
        });
}
