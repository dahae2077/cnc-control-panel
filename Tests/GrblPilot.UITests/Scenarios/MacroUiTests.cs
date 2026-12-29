/*
 * MacroUiTests.cs - part of GrblPilot UI tests
 *
 * Contract: the macro panel shows the operator's macros, the editor that defines them opens from the
 * panel and its save lands on the buttons, and a press really sends the macro's lines to a controller.
 *
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
 */

using System.Windows;
using System.Windows.Controls;
using GrblPilot.Core.GCode;
using GrblPilot.Core.Macros;
using GrblPilot.UI.Features.Macros;
using GrblPilot.App.Features.Macros;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

namespace GrblPilot.UITests.Scenarios;

/// <summary>
/// The macro feature as the operator meets it, on the real host: buttons built from the stored set, the
/// editor dialog behind the panel's own button, and lines that reach a controller.
/// </summary>
/// <remarks>
/// Every scenario here registers the in-memory store over the real composition root. The macros
/// themselves are the operator's file: a scenario that adds or saves one must not write the file
/// somebody has defined, and "nothing defined yet" has to mean the same thing on every machine.
/// Everything else — the host, the window, the dialog, the link — is production's.
/// </remarks>
[Collection(UiCollection.Name)]
public sealed class MacroUiTests(ITestOutputHelper output) : UiTestBase(output)
{
    /// <summary>The panel, which the shell owns.</summary>
    private static MacroExecuteViewModel Panel(UiSession session) =>
        session.Main.MacroExecute ?? throw new InvalidOperationException(
            "the macro panel must be in the shell's features");

    /// <summary>Where this scenario's macros are kept (the in-memory store it registered).</summary>
    private static IMacroStore Store(UiSession session) =>
        session.Services.GetRequiredService<IMacroStore>();

    [Fact]
    public void ThePanel_ShowsTheOperatorsMacros_OneButtonEach() =>
        RunScenario("macro-panel-list", (session, artifacts) =>
        {
            Panel(session);
            session.Ui.Invoke("macro.button.toggle");

            Store(session).Save([
                new Macro { Name = "홈으로", Code = "G28", ConfirmOnExecute = false },
                new Macro { Name = "스핀들 정지", Code = "M5", ConfirmOnExecute = false },
            ]);
            Panel(session).Reload();
            session.Ui.Pump();

            foreach (string id in new[] { "macro.button.1", "macro.button.2" })
                session.Ui.IsVisibleAndSized(id).Should().BeTrue(
                    $"'{id}' must be on the panel\n{session.Ui.Describe(id)}");

            // The label is the macro's own name: a button the operator cannot tell apart from its
            // neighbour is no better than no button.
            session.Ui.Find("macro.button.1").Should().BeOfType<Button>()
                .Which.Content.Should().Be("홈으로");
            session.Ui.Find("macro.button.2").Should().BeOfType<Button>()
                .Which.Content.Should().Be("스핀들 정지");

            session.Ui.IsVisibleAndSized("macro.text.empty").Should().BeFalse(
                "the panel has macros, so the 'no macros defined' line must be gone");

            // Where the panel and its buttons really are on the page. IsVisibleAndSized only asks
            // whether a control was laid out, and one laid out past the bottom of the page is a
            // button the operator has to go looking for — the panel is the last thing in the widget
            // column, so its own bottom edge is the one at risk.
            var panel = session.Ui.Require<FrameworkElement>("macro.view");
            var page = session.Ui.Require<FrameworkElement>("grbl.tab");
            Point at = panel.TransformToAncestor(page).Transform(new Point(0, 0));

            Output.WriteLine(
                $"macro panel: x={at.X:F0} y={at.Y:F0} {panel.ActualWidth:F0}x{panel.ActualHeight:F0} " +
                $"(bottom {at.Y + panel.ActualHeight:F0}) — page {page.ActualWidth:F0}x" +
                $"{page.ActualHeight:F0}");

            foreach (string id in new[] { "macro.button.manage", "macro.button.1", "macro.button.2" })
            {
                var control = session.Ui.Require<FrameworkElement>(id);
                Point corner = control.TransformToAncestor(page).Transform(new Point(0, 0));
                double bottom = corner.Y + control.ActualHeight;

                bottom.Should().BeLessThanOrEqualTo(page.ActualHeight,
                    $"'{id}' must be on the page, not past its bottom " +
                    $"(y {corner.Y:F0}..{bottom:F0} of {page.ActualHeight:F0})");
            }

            session.Ui.Capture(artifacts.ScreenPath);
        }, UseInMemoryStore);

    /// <summary>
    /// The whole way round: the panel's button opens the editor, a macro added in the dialog is saved,
    /// and it is a button on the panel by the time the dialog is closed.
    /// </summary>
    [Fact]
    public void TheEditor_AddsAMacro_AndThePanelPicksItUp() =>
        RunScenario("macro-editor-add", (session, artifacts) =>
        {
            MacroEditorViewModel editor = session.Services.GetRequiredService<MacroEditorViewModel>();

            Window? dialog = session.Ui.RunModal(
                () => Panel(session).OpenEditorCommand.Execute(null),
                window =>
                {
                    var ui = new Ui(window);

                    // Nothing defined yet: the empty state and every control the operator needs.
                    foreach (string id in new[]
                             {
                                 "macro.editor.list", "macro.editor.text.empty",
                                 "macro.editor.add", "macro.editor.remove",
                                 "macro.editor.name", "macro.editor.code", "macro.editor.confirm",
                                 "macro.editor.save", "macro.editor.close", "macro.editor.status",
                             })
                    {
                        ui.IsVisibleAndSized(id).Should().BeTrue(
                            $"'{id}' must be in the editor\n{ui.Describe(id)}");
                    }

                    ui.Invoke("macro.editor.add");
                    ui.SetValue("macro.editor.name", "홈으로");
                    ui.SetValue("macro.editor.code", "G0 X12.345");
                    ui.Invoke("macro.editor.save");

                    editor.StatusMessage.Should().NotBeNullOrWhiteSpace(
                        "the operator has to see that the set was saved");

                    ui.CaptureElement("macro.editor.view",
                        Path.Combine(artifacts.Root, "macro-editor.png"));

                    ui.Invoke("macro.editor.close");
                });

            dialog.Should().NotBeNull("the panel's edit button must open a dialog");
            Ui.RequireView<MacroManagerView>(dialog!).Should().BeOfType<MacroManagerView>();
            dialog!.Title.Should().NotBeNullOrWhiteSpace("the title comes from the string dictionary");

            // The panel reads the store back when the dialog closes, so the new macro is a button.
            session.Ui.WaitFor(() => Panel(session).Macros.Count == 1, TimeSpan.FromSeconds(5))
                   .Should().BeTrue("what the editor saved must be on the panel\n" + session.DumpState());

            session.Ui.Invoke("macro.button.toggle");
            session.Ui.Pump();

            session.Ui.IsVisibleAndSized("macro.button.1").Should().BeTrue(
                $"the saved macro must be a button\n{session.Ui.Describe("macro.button.1")}");
            session.Ui.Find("macro.button.1").Should().BeOfType<Button>()
                .Which.Content.Should().Be("홈으로");

            session.Ui.Capture(artifacts.ScreenPath);
        }, UseInMemoryStore);

    /// <summary>
    /// Pressing a macro button sends its lines down the real link, one at a time: the second line of a
    /// two-line macro only goes out after the controller answered the first.
    /// </summary>
    [Fact]
    public void PressingAMacro_SendsItsLinesToTheController() =>
        RunScenario("macro-run", (session, artifacts) =>
        {
            using var simulator = new SimulatorFixture(session.Log);
            Connect(session, simulator);

            // A press with the macro's own confirmation off, so the scenario drives the button itself
            // rather than a dialog a real desktop would show.
            Store(session).Save([
                new Macro { Name = "두 줄", Code = "G0 X12.345\nG0 Y67.890", ConfirmOnExecute = false },
            ]);
            Panel(session).Reload();
            session.Ui.Invoke("macro.button.toggle");
            session.Ui.Pump();

            session.Ui.IsVisibleAndSized("macro.button.1").Should().BeTrue(
                $"the stored macro must be a button\n{session.Ui.Describe("macro.button.1")}");
            session.Ui.Invoke("macro.button.1");

            session.Ui.WaitFor(() => SentLines(session, "G0 Y67.890").Count > 0, TimeSpan.FromSeconds(5))
                   .Should().BeTrue("both lines of the macro must reach the controller\n" +
                                    session.DumpState());

            List<string> lines = session.Log.Lines.ToList();
            int first = lines.FindIndex(line => line.Contains("G0 X12.345"));
            int second = lines.FindIndex(line => line.Contains("G0 Y67.890"));

            first.Should().BeGreaterThanOrEqualTo(0, "the first line must go out");
            second.Should().BeGreaterThan(first,
                "a macro's lines are sent one at a time, in order — the second after the controller " +
                "acknowledged the first, never before it");

            session.Ui.Capture(artifacts.ScreenPath);
        }, UseInMemoryStore);

    /// <summary>What every scenario here registers over the real composition root (see the remarks).</summary>
    private static void UseInMemoryStore(IServiceCollection services) =>
        services.AddSingleton<IMacroStore, InMemoryMacroStore>();

    /// <summary>Lines the controller received that contain <paramref name="needle"/>.</summary>
    private static List<string> SentLines(UiSession session, string needle) =>
        session.Log.Lines.Where(line => line.Contains(needle)).ToList();
}
