/*
 * NumericFieldUiTests.cs - part of GrblPilot UI tests
 *
 * Acceptance for the NumericUpDown replacement: the field on screen parses what is
 * typed, clamps it, and the spinner commands step it — driven through the control's public API, the
 * way JogButton's press/release is.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using GrblPilot.App.Controls;
using GrblPilot.App.Features.Probing;
using Xunit.Abstractions;

namespace GrblPilot.UITests.Scenarios;

/// <summary>
/// The probing widget's numeric fields, wired through the shared control. Probing is a widget on the
/// main screen now (it was a rail tab), so the fields are on screen with no tab to select first.
/// </summary>
[Collection(UiCollection.Name)]
public sealed class NumericFieldUiTests(ITestOutputHelper output) : UiTestBase(output)
{
    private const string FeedRate = "probing.field.feedRate";
    private const string MaxDistance = "probing.field.maxDistance";

    [Fact]
    public void TheProbingFields_AreOnScreenAndWired() =>
        RunScenario("numeric-field-surface", (session, artifacts) =>
        {
            // The fields live in the probing dialog (the jog panel's button opens it).
            session.OpenProbing(ui =>
            {
                ui.Require<ProbingPanelView>("probing.view");

                foreach (string id in new[] { FeedRate, MaxDistance })
                    ui.IsVisibleAndSized(id).Should().BeTrue($"'{id}' must be on screen");

                var feed = ui.Require<NumericField>(FeedRate);

                feed.Value.Should().Be(50);
                feed.Minimum.Should().Be(1);
                feed.Maximum.Should().Be(5000);
                feed.Text.Should().Be("50", "the field shows its value in the box");

                // The spinner buttons bind to these; without them the field would look dead.
                feed.StepUpCommand.Should().NotBeNull();
                feed.StepDownCommand.Should().NotBeNull();

                // The field itself, for the vision pass: the text box and its two spinner glyphs are
                // what a scenario can only measure as "present". A modal window is not drawn by a
                // RenderTargetBitmap, so the panel is what is captured.
                ui.CaptureElement("probing.view", artifacts.ScreenPath);
            });
        });

    [Fact]
    public void TypingIntoTheField_MovesTheValue_AndClampingIsVisibleOnCommit() =>
        RunScenario("numeric-field-typing", (session, _) =>
        {
            session.OpenProbing(ui =>
            {
                var feed = ui.Require<NumericField>(FeedRate);

                feed.Text = "1200";
                feed.Value.Should().Be(1200, "the value follows typing");
                feed.Text.Should().Be("1200", "and the box is not rewritten under the operator's fingers");

                feed.Text = "7000";
                feed.Value.Should().Be(5000, "the value is clamped as far as the bounds allow");

                feed.CommitCommand.Execute(null);
                feed.Text.Should().Be("5000", "committing shows the number that will be used");

                feed.Text = "abc";
                feed.Value.Should().Be(5000, "text that is not a number leaves the value alone");

                feed.CommitCommand.Execute(null);
                feed.Text.Should().Be("5000");
            });
        });

    [Fact]
    public void TheSpinnerCommands_StepAndStopAtTheBounds() =>
        RunScenario("numeric-field-stepping", (session, _) =>
        {
            session.OpenProbing(ui =>
            {
                var feed = ui.Require<NumericField>(FeedRate);

                feed.Value = 50;
                feed.StepUpCommand.Execute(null);
                feed.Value.Should().Be(51, "no Increment means a step of one");

                var distance = ui.Require<NumericField>(MaxDistance);
                distance.Value.Should().Be(10);
                distance.Increment.Should().Be(0.1);
                distance.DecimalPlaces.Should().Be(1);
                distance.Text.Should().Be("10.0");

                distance.StepUpCommand.Execute(null);
                distance.Value.Should().Be(10.1);
                distance.Text.Should().Be("10.1");

                distance.Value = 500;
                distance.StepUpCommand.Execute(null);
                distance.Value.Should().Be(500, "the spinner stops at the maximum");

                distance.Value = 0.1;
                distance.StepDownCommand.Execute(null);
                distance.Value.Should().Be(0.1, "and at the minimum");

                Output.WriteLine($"feed={feed.Value}, distance={distance.Value}");
            });
        });
}
