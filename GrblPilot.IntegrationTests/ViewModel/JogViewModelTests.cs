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
        vm.CurrentStepDistance.Should().Be(0.5, "the box starts at a usable step");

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
    [InlineData("-1")]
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
