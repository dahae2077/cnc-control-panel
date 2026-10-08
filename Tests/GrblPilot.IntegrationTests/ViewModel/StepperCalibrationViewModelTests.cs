using GrblPilot.Core.Protocol;
using GrblPilot.UI.Features.ToolWindows;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// Tests for the steps/mm calibration wizard: the jog it sends, the correction it computes
/// (<c>current × commanded ÷ measured</c>) and the setting it writes back.
/// </summary>
public class StepperCalibrationViewModelTests
{
    // The protocol implements the settings half too, so one substitute stands in for both.
    private readonly IControllerProtocol _controller = Substitute.For<IControllerProtocol>();
    private readonly StepperCalibrationViewModel _vm;

    public StepperCalibrationViewModelTests() =>
        _vm = new StepperCalibrationViewModel(_controller, _controller);

    [Fact]
    public async Task GoPositiveCommand_JogsTheSelectedAxisByTheCommandedDistance()
    {
        _vm.Distance = 10;

        await _vm.GoPositiveCommand.ExecuteAsync(null);

        await _controller.Received(1).JogAsync(new JogCommand('X', 10d, 500d), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GoNegativeCommand_JogsTheOtherWay()
    {
        _vm.Distance = 10;

        await _vm.GoNegativeCommand.ExecuteAsync(null);

        await _controller.Received(1).JogAsync(new JogCommand('X', -10d, 500d), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TheJogMove_FollowsTheSelectedAxis()
    {
        _vm.SelectedAxis = "Z";
        _vm.Distance = 25;

        await _vm.GoPositiveCommand.ExecuteAsync(null);

        await _controller.Received(1).JogAsync(new JogCommand('Z', 25d, 500d), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void SettingIndex_MapsEachAxisToItsStepsPerMillimetreSetting()
    {
        _vm.SelectedAxis = "X";
        _vm.SettingIndex.Should().Be(100);

        _vm.SelectedAxis = "Y";
        _vm.SettingIndex.Should().Be(101);

        _vm.SelectedAxis = "Z";
        _vm.SettingIndex.Should().Be(102);

        _vm.SelectedAxis = "A";
        _vm.SettingIndex.Should().Be(103);
    }

    [Fact]
    public async Task ReadCommand_LoadsTheSelectedAxisSettingFromTheController()
    {
        _controller.LoadSettingsAsync(Arg.Any<CancellationToken>())
            .Returns(new List<ControllerSetting> { new(100, "80.000"), new(101, "79.500") });

        await _vm.ReadCommand.ExecuteAsync(null);

        _vm.CurrentStepsPerMillimetre.Should().Be(80, "the X axis setting is $100");
        _vm.StatusMessage.Should().Contain("100");
    }

    [Fact]
    public async Task ReadCommand_WithoutTheSetting_ReportsItInstead_OfAssumingAValue()
    {
        _controller.LoadSettingsAsync(Arg.Any<CancellationToken>())
            .Returns(new List<ControllerSetting> { new(101, "79.500") });

        await _vm.ReadCommand.ExecuteAsync(null);

        _vm.CurrentStepsPerMillimetre.Should().Be(0);
        _vm.CorrectedStepsPerMillimetre.Should().Be(0, "a missing reading must not become a save");
    }

    [Fact]
    public void CorrectedSteps_ScalesTheCurrentValueByCommandedOverMeasured()
    {
        _vm.CurrentStepsPerMillimetre = 80;
        _vm.Distance = 10;
        _vm.MeasuredDistance = 8; // asked for 10 mm, machine moved 8 mm → too few steps

        _vm.CorrectedStepsPerMillimetre.Should().Be(100);
    }

    [Fact]
    public void CorrectedSteps_IsZero_UntilThereIsBothAReadingAndAMeasurement()
    {
        _vm.Distance = 10;
        _vm.CorrectedStepsPerMillimetre.Should().Be(0, "the current value has not been read yet");

        _vm.CurrentStepsPerMillimetre = 80;
        _vm.CorrectedStepsPerMillimetre.Should().Be(0, "nothing has been measured yet");
    }

    [Fact]
    public async Task SaveCommand_WritesTheCorrectedValueToTheAxisSetting()
    {
        _vm.CurrentStepsPerMillimetre = 80;
        _vm.Distance = 10;
        _vm.MeasuredDistance = 8;

        await _vm.SaveCommand.ExecuteAsync(null);

        await _controller.Received(1).SaveSettingAsync(100, 100, Arg.Any<CancellationToken>());
        _vm.MeasuredDistance.Should().Be(0, "the next measurement starts clean for a re-check");
    }

    [Fact]
    public async Task SaveCommand_WithoutAReading_WritesNothing()
    {
        _vm.Distance = 10;
        _vm.MeasuredDistance = 8;

        await _vm.SaveCommand.ExecuteAsync(null);

        await _controller.DidNotReceive()
            .SaveSettingAsync(Arg.Any<int>(), Arg.Any<double>(), Arg.Any<CancellationToken>());
        _vm.StatusMessage.Should().NotBeEmpty("the operator is told why nothing was written");
    }

    [Fact]
    public void SwitchingAxis_InvalidatesTheReading()
    {
        _vm.CurrentStepsPerMillimetre = 80;

        _vm.SelectedAxis = "Z";

        _vm.CurrentStepsPerMillimetre.Should().Be(0, "the reading belonged to the previous axis");
        _vm.CorrectedStepsPerMillimetre.Should().Be(0);
    }
}
