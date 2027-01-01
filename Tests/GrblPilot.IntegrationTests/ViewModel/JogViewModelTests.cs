using GrblPilot.Core.Communication;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Machine;
using GrblPilot.Core.Protocol;
using GrblPilot.IntegrationTests.Mocks;
using Microsoft.Extensions.DependencyInjection;

using GrblPilot.UI.Features.Jog;
using NSubstitute;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// E2E tests for JogViewModel: step selection, press/release jogging, cancel.
/// <para>
/// Jogging is a press/release pair. Continuous mode keeps moving until the release, and a
/// fixed step must move exactly once however long the button or key is held — an OS key
/// repeat must not turn into a burst of steps.
/// </para>
/// <para>
/// The ViewModel asks the protocol for a jog; the real <see cref="GrblProtocol"/> turns it into the
/// <c>$J=</c> line, so what the fake stream receives is the wire format as well as the ViewModel's
/// behaviour.
/// </para>
/// </summary>
public class JogViewModelTests : IDisposable
{
    private readonly ServiceProvider _services;
    private readonly MockCommunicationStream _mockStream;

    public JogViewModelTests()
    {
        _mockStream = new MockCommunicationStream();

        _services = new ServiceCollection()
            .AddSingleton<ICommunicationStream>(_mockStream)
            .AddSingleton<IControllerProtocol, GrblProtocol>()
            .AddSingleton<IControllerSettings>(provider => provider.GetRequiredService<IControllerProtocol>())
            .AddSingleton<IMachineState, MachineState>()
            // The panels learn which axes exist when a link comes up (the status ViewModel reads the
            // $I+ axis list on Connected, and the jog panel builds its rows from that). These tests
            // jog without connecting, so the service is a stand-in that never raises the event.
            .AddSingleton(Substitute.For<Infrastructure.ICommunicationService>())
            .AddSingleton<UI.Features.MachineStatus.OverrideViewModel>()
            .AddSingleton<UI.Features.MachineStatus.StatusViewModel>()
            .AddSingleton<JogViewModel>()
            .BuildServiceProvider();
    }

    private JogViewModel Jog => _services.GetRequiredService<JogViewModel>();

    private UI.Features.MachineStatus.StatusViewModel Status =>
        _services.GetRequiredService<UI.Features.MachineStatus.StatusViewModel>();

    private List<string> JogLines => Lines("$J=");

    private List<string> Lines(string fragment) =>
        _mockStream.SentCommands.Where(c => c.Contains(fragment)).ToList();

    [Fact]
    public void JogViewModel_InitialState_IsAFixedStep()
    {
        var vm = Jog;

        vm.JogStepIndex.Should().Be(1, "the selector opens on the smallest step, not on continuous");
        vm.IsContinuous.Should().BeFalse();
        vm.IsJogging.Should().BeFalse();
        vm.CurrentStepDistance.Should().Be(0.001);
    }

    /// <summary>
    /// The step selector lists continuous first and the distances after it, so the index is
    /// the item order. An off-by-one here silently sent the neighbouring distance, and the
    /// top entry sent a zero-length move.
    /// </summary>
    [Fact]
    public void JogViewModel_StepIndex_FollowsTheSelectorOrder()
    {
        var vm = Jog;

        vm.JogStepIndex = JogViewModel.ContinuousIndex;
        vm.IsContinuous.Should().BeTrue();

        double[] expected = [0.001, 0.01, 0.1, 1.0, 10.0];
        for (int index = 0; index < expected.Length; index++)
        {
            vm.JogStepIndex = index + 1;
            vm.IsContinuous.Should().BeFalse();
            vm.CurrentStepDistance.Should().Be(expected[index]);
        }

        vm.JogStepIndex = expected.Length + 2;
        vm.CurrentStepDistance.Should().Be(0.0, "an index past the selector must not move the machine");
    }

    /// <summary>
    /// The typed step sits after the presets, and it is the only entry whose value comes from the
    /// operator rather than from <see cref="JogViewModel.JogSteps"/>.
    /// </summary>
    [Fact]
    public void JogViewModel_CustomStep_SitsAfterThePresets()
    {
        var vm = Jog;

        JogViewModel.CustomStepIndex.Should().Be(JogViewModel.JogSteps.Length + 1);

        vm.JogStepIndex = JogViewModel.CustomStepIndex;
        vm.IsCustomStep.Should().BeTrue();
        vm.IsContinuous.Should().BeFalse();
        vm.CurrentStepDistance.Should().Be(0.001, "the box starts at the default custom step (0.001)");

        vm.JogStepIndex = JogViewModel.CustomStepIndex - 1;
        vm.IsCustomStep.Should().BeFalse();
        vm.CurrentStepDistance.Should().Be(10.0);
    }

    [Fact]
    public async Task JogViewModel_CustomStep_MovesByTheTypedValue()
    {
        var vm = Jog;
        vm.JogStepIndex = JogViewModel.CustomStepIndex;
        vm.CustomStepText = "0.25";

        vm.CurrentStepDistance.Should().Be(0.25);

        await vm.JogXPlusCommand.ExecuteAsync(null);

        JogLines.Should().ContainSingle().Which.Should().Be("$J=G91 X0.250 F1000");
    }

    /// <summary>
    /// A typed step has to be a positive number. Until it is, the step is not usable — and a jog
    /// that would move nothing is not sent at all.
    /// </summary>
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("0.0")]
    public async Task JogViewModel_CustomStep_RejectsWhatTheMachineCannotUse(string typed)
    {
        var vm = Jog;
        vm.JogStepIndex = JogViewModel.CustomStepIndex;
        vm.CustomStepText = typed;

        vm.CustomStep.Should().Be(0.0);
        vm.CurrentStepDistance.Should().Be(0.0);
        vm.IsStepUsable.Should().BeFalse("the jog buttons go with it");

        await vm.JogXPlusCommand.ExecuteAsync(null);

        _mockStream.SentCommands.Should().BeEmpty();
    }

    [Fact]
    public void JogViewModel_ContinuousAndPresetSteps_AreAlwaysUsable()
    {
        var vm = Jog;

        vm.JogStepIndex = JogViewModel.ContinuousIndex;
        vm.IsStepUsable.Should().BeTrue();

        foreach (int index in Enumerable.Range(1, JogViewModel.JogSteps.Length))
        {
            vm.JogStepIndex = index;
            vm.IsStepUsable.Should().BeTrue();
        }

        // A typed step that is left over from before must not disable the presets.
        vm.CustomStepText = "";
        vm.IsStepUsable.Should().BeTrue();
    }

    [Fact]
    public void JogViewModel_ContinuousStep_HasNoDistanceToShow()
    {
        var vm = Jog;
        vm.JogStepIndex = JogViewModel.ContinuousIndex;

        vm.CurrentStepDistance.Should().Be(0.0,
            "continuous jogging is ended by the release, not by a distance");
    }

    [Fact]
    public async Task JogViewModel_JogXPlus_SendsJogCommand()
    {
        var vm = Jog;
        vm.JogStepIndex = 3; // 0.1mm step
        vm.JogFeedRate = 500;

        await vm.JogXPlusCommand.ExecuteAsync(null);

        _mockStream.SentCommands.Should().Contain(c => c.StartsWith("$J=G91 X") && c.Contains("0.100"));
    }

    /// <summary>
    /// The configuration screen stores the default step as a 0-based index into its five presets,
    /// while the jog selector is 1-based and puts continuous first. Applying the default must map
    /// between the two, or picking 10 mm in the dialog would move 1 mm.
    /// </summary>
    [Fact]
    public void JogViewModel_ApplyDefaults_MapsTheConfigIndexAndFeed()
    {
        var vm = Jog;

        vm.ApplyDefaults(defaultStepIndex: 4, feedRate: 2500, stepMode: true);

        vm.JogStepIndex.Should().Be(5, "config index 4 is the 10 mm preset");
        vm.CurrentStepDistance.Should().Be(10.0);
        vm.JogFeedRate.Should().Be(2500);
        vm.IsContinuous.Should().BeFalse();

        vm.ApplyDefaults(defaultStepIndex: 1, feedRate: 800, stepMode: false);

        vm.IsContinuous.Should().BeTrue("the configuration's continuous mode is the selector's first entry");
        vm.JogFeedRate.Should().Be(800);
    }

    [Fact]
    public void JogViewModel_FiveStepSlots_DefaultOrderAndInlineCustomCommit()
    {
        var vm = Jog;
        string? persisted = null;
        vm.CustomStepCommitted = value => persisted = value;

        vm.IsStepSlot1Continuous.Should().BeTrue();
        vm.StepSlot2Text.Should().Be("0.01");
        vm.StepSlot3Text.Should().Be("0.1");
        vm.StepSlot4Text.Should().Be("1");
        vm.CustomStepText.Should().Be("0.001");

        vm.SetStepSlotCommand.Execute("0");
        vm.IsContinuous.Should().BeTrue();
        vm.IsStepSlot1Selected.Should().BeTrue();

        vm.SetStepSlotCommand.Execute("1");
        vm.CurrentStepDistance.Should().Be(0.01);
        vm.IsStepSlot2Selected.Should().BeTrue();

        vm.SetStepSlotCommand.Execute("2");
        vm.CurrentStepDistance.Should().Be(0.1);
        vm.IsStepSlot3Selected.Should().BeTrue();

        vm.SetStepSlotCommand.Execute("3");
        vm.CurrentStepDistance.Should().Be(1.0);
        vm.IsStepSlot4Selected.Should().BeTrue();

        vm.SetStepSlotCommand.Execute("4");
        vm.CurrentStepDistance.Should().Be(0.001);
        vm.IsStepSlotCustomSelected.Should().BeTrue();

        // Switch away, edit custom step inline, commit -> updates value, persists option, activates custom slot.
        vm.SetStepSlotCommand.Execute("2");
        vm.BeginEditCustomStepCommand.Execute(null);
        vm.IsEditingCustomStep.Should().BeTrue();
        vm.EditingCustomStepText = "2.5";
        vm.CommitEditCustomStepCommand.Execute(null);

        vm.IsEditingCustomStep.Should().BeFalse();
        vm.CustomStepText.Should().Be("2.5");
        persisted.Should().Be("2.5");
        vm.IsStepSlotCustomSelected.Should().BeTrue();
        vm.CurrentStepDistance.Should().Be(2.5);

        // Negative edit is silently converted to its absolute value.
        vm.BeginEditCustomStepCommand.Execute(null);
        vm.EditingCustomStepText = "-3";
        vm.CommitEditCustomStepCommand.Execute(null);

        vm.IsEditingCustomStep.Should().BeFalse();
        vm.CustomStepText.Should().Be("3");
        persisted.Should().Be("3");
        vm.IsStepSlotCustomSelected.Should().BeTrue();

        // Invalid edit keeps previous value and still exits edit mode into custom slot.
        vm.BeginEditCustomStepCommand.Execute(null);
        vm.EditingCustomStepText = "abc";
        vm.CommitEditCustomStepCommand.Execute(null);

        vm.IsEditingCustomStep.Should().BeFalse();
        vm.CustomStepText.Should().Be("3");
        vm.IsStepSlotCustomSelected.Should().BeTrue();
    }

    [Fact]
    public void JogViewModel_ApplyStepSlots_SupportsArbitraryCustomPresetValues()
    {
        var vm = Jog;

        vm.ApplyStepSlots(["continuous", "0.05", "0.5", "5"]);

        vm.StepSlot2Text.Should().Be("0.05");
        vm.StepSlot3Text.Should().Be("0.5");
        vm.StepSlot4Text.Should().Be("5");

        vm.SetStepSlotCommand.Execute("2");
        vm.IsContinuous.Should().BeFalse();
        vm.CurrentStepDistance.Should().Be(0.5);
        vm.IsStepSlot3Selected.Should().BeTrue();
    }

    [Fact]
    public void JogViewModel_FiveFeedSlots_DefaultOrderAndInlineCustomCommit()
    {
        var vm = Jog;
        string? persisted = null;
        vm.CustomFeedCommitted = value => persisted = value;

        vm.FeedSlot1Text.Should().Be("100");
        vm.FeedSlot2Text.Should().Be("500");
        vm.FeedSlot3Text.Should().Be("1000");
        vm.FeedSlot4Text.Should().Be("2000");
        vm.CustomFeedText.Should().Be("1500");

        vm.SetFeedSlotCommand.Execute("0");
        vm.JogFeedRate.Should().Be(100);
        vm.IsFeedSlot1Selected.Should().BeTrue();

        vm.SetFeedSlotCommand.Execute("3");
        vm.JogFeedRate.Should().Be(2000);
        vm.IsFeedSlot4Selected.Should().BeTrue();

        vm.SetFeedSlotCommand.Execute("4");
        vm.JogFeedRate.Should().Be(1500);
        vm.IsFeedSlotCustomSelected.Should().BeTrue();

        vm.SetFeedSlotCommand.Execute("1");
        vm.BeginEditCustomFeedCommand.Execute(null);
        vm.IsEditingCustomFeed.Should().BeTrue();
        vm.EditingCustomFeedText = "3200";
        vm.CommitEditCustomFeedCommand.Execute(null);

        // Without a connected controller, FeedSliderMaxValue defaults to 3000 so out-of-range values clamp.
        vm.IsEditingCustomFeed.Should().BeFalse();
        vm.CustomFeedText.Should().Be("3000");
        persisted.Should().Be("3000");
        vm.JogFeedRate.Should().Be(3000);
        vm.JogFeedSliderValue.Should().Be(3000);

        // Negative input is silently converted to its absolute value within range.
        vm.BeginEditCustomFeedCommand.Execute(null);
        vm.EditingCustomFeedText = "-1250";
        vm.CommitEditCustomFeedCommand.Execute(null);

        vm.IsEditingCustomFeed.Should().BeFalse();
        vm.CustomFeedText.Should().Be("1250");
        persisted.Should().Be("1250");
        vm.JogFeedRate.Should().Be(1250);
        vm.JogFeedSliderValue.Should().Be(1250);

        // Invalid edit keeps previous value.
        vm.BeginEditCustomFeedCommand.Execute(null);
        vm.EditingCustomFeedText = "0";
        vm.CommitEditCustomFeedCommand.Execute(null);

        vm.IsEditingCustomFeed.Should().BeFalse();
        vm.CustomFeedText.Should().Be("1250");
    }

    [Fact]
    public void JogViewModel_ApplyFeedSlots_SupportsArbitraryCustomPresetValues()
    {
        var vm = Jog;

        vm.ApplyFeedSlots(["250", "750", "1250", "2500"]);

        vm.FeedSlot1Text.Should().Be("250");
        vm.FeedSlot2Text.Should().Be("750");
        vm.FeedSlot3Text.Should().Be("1250");
        vm.FeedSlot4Text.Should().Be("2500");

        vm.SetFeedSlotCommand.Execute("1");
        vm.JogFeedRate.Should().Be(750);
        vm.IsFeedSlot2Selected.Should().BeTrue();
    }

    /// <summary>
    /// The center press is a jog to the work origin, not a G0: it sends the distance back to X0/Y0
    /// through the same jog contract as the arrow keys, so the controller's jog handling and the
    /// sender's one-command-at-a-time path both stay in force.
    /// </summary>
    [Fact]
    public async Task JogViewModel_JogCenter_MovesBothAxesToWorkZero()
    {
        var vm = Jog;
        var status = Status;

        status.IsControllerConnected = true;
        status.PosX = 2.5;
        status.PosY = -1.0;
        vm.JogFeedRate = 500;

        await vm.JogCenterCommand.ExecuteAsync(null);

        JogLines.Should().HaveCount(2, "X and Y each need their own jog move");
        JogLines[0].Should().Contain("X-2.500").And.EndWith("F500");
        JogLines[1].Should().Contain("Y1.000").And.EndWith("F500");
        vm.IsJogging.Should().BeFalse("the center move is a fixed step, finished when it is sent");
    }

    [Fact]
    public async Task JogViewModel_JogCenter_DoesNothingWhenAlreadyAtTheOrigin()
    {
        var vm = Jog;
        var status = Status;

        status.IsControllerConnected = true;
        status.PosX = 0d;
        status.PosY = 0d;

        await vm.JogCenterCommand.ExecuteAsync(null);

        JogLines.Should().BeEmpty("a zero-length jog would only make the controller reject the line");
    }

    /// <summary>Holding the button (or a repeating key) must not queue a second step.</summary>
    [Fact]
    public async Task JogViewModel_HeldStepJog_SendsOneMoveOnly()
    {
        var vm = Jog;
        vm.JogStepIndex = 4; // 1.0mm step

        await vm.JogXPlusCommand.ExecuteAsync(null);
        await vm.JogXPlusCommand.ExecuteAsync(null);
        await vm.JogXPlusCommand.ExecuteAsync(null);

        JogLines.Should().ContainSingle("holding a fixed step must move the machine once");
        JogLines[0].Should().Contain("X1.000");
        vm.IsJogging.Should().BeFalse("a fixed step is finished as soon as it is sent");
    }

    /// <summary>A held key repeats at the OS rate: the repeats must not push more steps.</summary>
    [Fact]
    public async Task JogViewModel_AfterRelease_ANewPressJogsAgain()
    {
        var vm = Jog;
        vm.JogStepIndex = 4; // 1.0mm step

        await vm.JogXPlusCommand.ExecuteAsync(null);
        await vm.JogStopCommand.ExecuteAsync(null);
        await vm.JogXPlusCommand.ExecuteAsync(null);

        JogLines.Should().HaveCount(2, "each press is one step");
        Lines("0x85").Should().BeEmpty("a fixed step must not be cancelled on release");
    }

    [Fact]
    public async Task JogViewModel_ContinuousPress_MovesUntilTheRelease()
    {
        var vm = Jog;
        vm.JogStepIndex = JogViewModel.ContinuousIndex;
        vm.JogFeedRate = 800;

        await vm.JogXPlusCommand.ExecuteAsync(null);

        JogLines.Should().ContainSingle();
        JogLines[0].Should().StartWith("$J=G91 X1000").And.EndWith("F800",
            "a continuous jog moves far and is ended by the cancel, so the release decides where it stops");
        vm.IsContinuous.Should().BeTrue();
        vm.IsJogging.Should().BeTrue("the machine is still moving");
        vm.JogAxis.Should().Be("X");

        await vm.JogStopCommand.ExecuteAsync(null);

        Lines("0x85").Should().ContainSingle("releasing a continuous jog must stop it");
        vm.IsJogging.Should().BeFalse();
        vm.JogAxis.Should().BeEmpty();
    }

    [Fact]
    public async Task JogViewModel_ContinuousHold_SendsNoExtraMoves()
    {
        var vm = Jog;
        vm.JogStepIndex = JogViewModel.ContinuousIndex;

        await vm.JogXPlusCommand.ExecuteAsync(null);
        await vm.JogXPlusCommand.ExecuteAsync(null);

        JogLines.Should().ContainSingle("holding must not restart the jog");
    }

    /// <summary>Releasing a key must not cancel a jog the panel never started.</summary>
    [Fact]
    public async Task JogViewModel_ReleaseWithoutPress_SendsNothing()
    {
        var vm = Jog;

        await vm.JogStopCommand.ExecuteAsync(null);

        _mockStream.SentCommands.Should().BeEmpty();
    }

    [Fact]
    public async Task JogViewModel_JogCancel_SendsCancelCommand()
    {
        var vm = Jog;
        vm.JogStepIndex = JogViewModel.ContinuousIndex;
        await vm.JogXPlusCommand.ExecuteAsync(null);
        int movesBefore = JogLines.Count;

        await vm.JogCancelCommand.ExecuteAsync(null);

        Lines("0x85").Should().ContainSingle();
        vm.IsJogging.Should().BeFalse();

        // The cancel also frees a stuck axis, so the next press jogs again.
        await vm.JogXPlusCommand.ExecuteAsync(null);
        JogLines.Should().HaveCount(movesBefore + 1);
    }

    [Theory]
    [InlineData("JogXPlusCommand", "X", true)]
    [InlineData("JogXMinusCommand", "X", false)]
    [InlineData("JogYPlusCommand", "Y", true)]
    [InlineData("JogYMinusCommand", "Y", false)]
    [InlineData("JogZPlusCommand", "Z", true)]
    [InlineData("JogZMinusCommand", "Z", false)]
    [InlineData("JogAPlusCommand", "A", true)]
    [InlineData("JogAMinusCommand", "A", false)]
    public async Task JogViewModel_EachAxisButton_SendsItsOwnAxis(string commandName, string axis, bool positive)
    {
        var vm = Jog;
        vm.JogStepIndex = 4; // 1.0mm step

        var command = commandName switch
        {
            "JogXPlusCommand" => vm.JogXPlusCommand,
            "JogXMinusCommand" => vm.JogXMinusCommand,
            "JogYPlusCommand" => vm.JogYPlusCommand,
            "JogYMinusCommand" => vm.JogYMinusCommand,
            "JogZPlusCommand" => vm.JogZPlusCommand,
            "JogZMinusCommand" => vm.JogZMinusCommand,
            "JogAPlusCommand" => vm.JogAPlusCommand,
            _ => vm.JogAMinusCommand,
        };
        await command.ExecuteAsync(null);

        JogLines.Should().ContainSingle()
            .Which.Should().Be($"$J=G91 {axis}{(positive ? "" : "-")}1.000 F1000");
        vm.IsJogging.Should().BeFalse("a fixed step is over as soon as it is sent");
    }

    public void Dispose()
    {
        _services.Dispose();
    }
}
