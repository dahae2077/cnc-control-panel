/*
 * FeaturePanelUiTests.cs - part of GrblPilot UI tests
 *
 * Phase 2 acceptance: the panels that exist are reachable from the shell, and the ones whose host
 * (the Grbl tab's quick panels) is still to come at least load, bind and lay out on their own.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Windows;
using System.Windows.Controls;
using GrblPilot.UI.Features.Goto;
using GrblPilot.UI.Features.Outline;
using GrblPilot.UI.Features.WorkParameters;
using GrblPilot.Wpf.App.Features.Goto;
using GrblPilot.Wpf.App.Features.Outline;
using GrblPilot.Wpf.App.Features.WorkParameters;
using GrblPilot.Wpf.App.Shell;
using Xunit.Abstractions;

namespace GrblPilot.UITests.Scenarios;

/// <summary>
/// A view that parses but never lays out, or whose converters do not resolve, is invisible to a build
/// and to a binding-warning scan. These scenarios put each ported panel on a real window.
/// </summary>
public sealed class FeaturePanelUiTests(ITestOutputHelper output) : UiTestBase(output)
{
    [Fact]
    public void TheProbingTab_ShowsTheProbingView() =>
        RunScenario("panel-probing", (session, _) =>
        {
            session.Ui.Require<TabItem>("shell.tab.probing").Content.Should().BeOfType<ProbingView>();

            session.Ui.SelectTab("shell.tab.probing");

            foreach (string id in new[] { "probing.combo.axis", "probing.box.feed",
                                          "probing.button.start", "probing.button.cancel" })
            {
                session.Ui.IsVisibleAndSized(id).Should().BeTrue($"'{id}' must be on screen");
            }
        });

    [Fact]
    public void TheGotoPanel_LaysOutOnItsOwn() =>
        RunScenario("panel-goto", (session, _) =>
            AssertViewLaysOut<GotoView, GotoViewModel>(session, "goto.view",
                "goto.button.g28", "goto.button.g30", "goto.combo.wcs", "goto.button.move"));

    [Fact]
    public void TheOutlinePanel_LaysOutOnItsOwn() =>
        RunScenario("panel-outline", (session, _) =>
            AssertViewLaysOut<OutlineView, OutlineViewModel>(session, "outline.view",
                "outline.box.feed", "outline.button.move"));

    [Fact]
    public void TheWorkParametersPanel_LaysOutOnItsOwn() =>
        RunScenario("panel-work-parameters", (session, _) =>
            AssertViewLaysOut<WorkParametersView, WorkParametersViewModel>(session, "work.view",
                "work.combo.offsets", "work.combo.tool"));

    /// <summary>
    /// Puts a panel on an inactive window and checks it really laid out. Panels whose host arrives in a
    /// later phase are still verified here, so a broken converter or a mistyped id cannot sit unnoticed.
    /// </summary>
    private static void AssertViewLaysOut<TView, TViewModel>(UiSession session, string rootId,
                                                             params string[] controlIds)
        where TView : UserControl, new()
        where TViewModel : class
    {
        session.Services.GetService(typeof(TViewModel)).Should().NotBeNull(
            $"'{typeof(TViewModel).Name}' must be in the container, or the panel binds to nothing");

        var view = new TView { DataContext = session.Services.GetRequiredService<TViewModel>() };
        var window = new Window
        {
            Content = view,
            Width = 480,
            Height = 360,
            ShowActivated = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
        };

        try
        {
            window.Show();
            session.Ui.Pump();

            var ui = new Ui(window);
            ui.IsVisibleAndSized(rootId).Should().BeTrue($"'{rootId}' must lay out");

            foreach (string id in controlIds)
                ui.IsVisibleAndSized(id).Should().BeTrue($"'{id}' must be on screen");
        }
        finally
        {
            window.Close();
            session.Ui.Pump();
        }
    }
}
