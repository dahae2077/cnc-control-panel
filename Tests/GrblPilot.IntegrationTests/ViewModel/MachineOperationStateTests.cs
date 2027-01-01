/*
 * MachineOperationStateTests.cs - part of GrblPilot UnitTests
 *
 * Verifies the unified AppOperationState priority rules and confirmed interlock matrix.
 */

using FluentAssertions;
using GrblPilot.Core.Job;
using GrblPilot.Core.Protocol;
using GrblPilot.UI.Services;
using Xunit;

namespace GrblPilot.IntegrationTests.ViewModel;

public class MachineOperationStateTests
{
    private static MachineOperationState CreateConnectedIdle()
    {
        var state = new MachineOperationState();
        state.SetConnected(true);
        state.SetControllerStatus(ControllerStatus.Idle);
        return state;
    }

    [Fact]
    public void Disconnected_DisablesAllMotionAndZeroCommands_AllowsFileLoad()
    {
        var state = new MachineOperationState();

        state.Current.Should().Be(AppOperationState.Disconnected);
        state.CanStartJob.Should().BeFalse();
        state.CanJog.Should().BeFalse();
        state.CanSendMdi.Should().BeFalse();
        state.CanZeroDro.Should().BeFalse();
        state.CanZeroDroZ.Should().BeFalse();
        state.CanChangeWcs.Should().BeFalse();
        state.CanHome.Should().BeFalse();
        state.CanProbe.Should().BeFalse();
        state.CanControlSpindle.Should().BeFalse();
        state.CanControlCoolant.Should().BeFalse();
        state.CanSoftReset.Should().BeFalse();
        state.CanLoadFile.Should().BeTrue();
    }

    [Fact]
    public void Idle_EnablesStandardOperations()
    {
        var state = CreateConnectedIdle();

        state.Current.Should().Be(AppOperationState.Idle);
        state.CanStartJob.Should().BeTrue();
        state.CanLoadFile.Should().BeTrue();
        state.CanJog.Should().BeTrue();
        state.CanSendMdi.Should().BeTrue();
        state.CanZeroDro.Should().BeTrue();
        state.CanZeroDroZ.Should().BeTrue();
        state.CanChangeWcs.Should().BeTrue();
        state.CanHome.Should().BeTrue();
        state.CanProbe.Should().BeTrue();
        state.CanControlSpindle.Should().BeTrue();
        state.CanControlCoolant.Should().BeTrue();
        state.CanAdjustOverrides.Should().BeTrue();
        state.CanWriteSettings.Should().BeTrue();
        state.CanUnlock.Should().BeFalse();
        state.CanSoftReset.Should().BeTrue();
    }

    [Fact]
    public void JobRunning_BlocksMdiJogDroZeroHomeProbe_AllowsCoolantPauseStop()
    {
        var state = CreateConnectedIdle();
        state.SetJobState(JobState.Running, isAdHoc: false);
        state.SetControllerStatus(ControllerStatus.Run);

        state.Current.Should().Be(AppOperationState.JobRunning);
        state.CanStartJob.Should().BeFalse();
        state.CanPauseJob.Should().BeTrue();
        state.CanStopJob.Should().BeTrue();
        state.CanLoadFile.Should().BeFalse();
        state.CanJog.Should().BeFalse();
        state.CanSendMdi.Should().BeFalse();
        state.CanZeroDro.Should().BeFalse();
        state.CanZeroDroZ.Should().BeFalse();
        state.CanChangeWcs.Should().BeFalse();
        state.CanHome.Should().BeFalse();
        state.CanProbe.Should().BeFalse();
        state.CanControlSpindle.Should().BeFalse();
        state.CanControlCoolant.Should().BeTrue();
        state.CanAdjustOverrides.Should().BeTrue();
        state.CanSoftReset.Should().BeFalse();
    }

    [Fact]
    public void Jogging_BlocksMdiAndJobStartAndDroZero_AllowsCoolant()
    {
        var state = CreateConnectedIdle();
        state.SetJogging(true);

        state.Current.Should().Be(AppOperationState.Jogging);
        state.CanJog.Should().BeTrue();
        state.CanSendMdi.Should().BeFalse();
        state.CanStartJob.Should().BeFalse();
        state.CanZeroDro.Should().BeFalse();
        state.CanZeroDroZ.Should().BeFalse();
        state.CanChangeWcs.Should().BeFalse();
        state.CanHome.Should().BeFalse();
        state.CanProbe.Should().BeFalse();
        state.CanControlSpindle.Should().BeFalse();
        state.CanControlCoolant.Should().BeTrue();
        state.CanStopMdi.Should().BeTrue();
        state.CanSoftReset.Should().BeFalse();
    }

    [Fact]
    public void MdiRunning_ViaAdHocJob_BlocksJobStartAndJogAndDroZero_AllowsCoolant()
    {
        var state = CreateConnectedIdle();
        state.SetJobState(JobState.Running, isAdHoc: true);
        state.SetControllerStatus(ControllerStatus.Run);

        state.Current.Should().Be(AppOperationState.MdiRunning);
        state.CanSendMdi.Should().BeFalse();
        state.CanStopMdi.Should().BeTrue();
        state.CanStartJob.Should().BeFalse();
        state.CanJog.Should().BeFalse();
        state.CanZeroDro.Should().BeFalse();
        state.CanZeroDroZ.Should().BeFalse();
        state.CanChangeWcs.Should().BeFalse();
        state.CanHome.Should().BeFalse();
        state.CanProbe.Should().BeFalse();
        state.CanControlSpindle.Should().BeFalse();
        state.CanControlCoolant.Should().BeTrue();
        state.CanPauseJob.Should().BeTrue();
        state.CanStopJob.Should().BeTrue();
        state.CanSoftReset.Should().BeFalse();
    }

    [Fact]
    public void MdiRunning_ViaIsMdiSending_TakesPriorityOverIdle()
    {
        var state = CreateConnectedIdle();
        state.SetMdiSending(true);

        state.Current.Should().Be(AppOperationState.MdiRunning);
        state.CanJog.Should().BeFalse();
        state.CanStartJob.Should().BeFalse();
        state.CanZeroDro.Should().BeFalse();
    }

    [Fact]
    public void JobPaused_Policy2_AllowsJogSpindleCoolantResume_BlocksMdiAndDroZero()
    {
        var state = CreateConnectedIdle();
        state.SetJobState(JobState.Paused, isAdHoc: false);
        state.SetControllerStatus(ControllerStatus.Hold);

        state.Current.Should().Be(AppOperationState.JobPaused);
        state.CanStartJob.Should().BeTrue();
        state.CanStopJob.Should().BeTrue();
        state.CanJog.Should().BeTrue();
        state.CanControlSpindle.Should().BeTrue();
        state.CanControlCoolant.Should().BeTrue();
        state.CanSendMdi.Should().BeFalse();
        state.CanZeroDro.Should().BeFalse();
        state.CanZeroDroZ.Should().BeFalse();
        state.CanChangeWcs.Should().BeFalse();
        state.CanHome.Should().BeFalse();
        state.CanSoftReset.Should().BeFalse();
    }

    [Fact]
    public void AwaitingToolChange_Policy1_AllowsJogProbeZeroZCoolant_BlocksXyZeroAndMdi()
    {
        var state = CreateConnectedIdle();
        state.SetJobState(JobState.AwaitingToolChange, isAdHoc: false);

        state.Current.Should().Be(AppOperationState.AwaitingToolChange);
        state.CanStartJob.Should().BeTrue();
        state.CanStopJob.Should().BeTrue();
        state.CanJog.Should().BeTrue();
        state.CanProbe.Should().BeTrue();
        state.CanZeroDroZ.Should().BeTrue();
        state.CanZeroDro.Should().BeFalse();
        state.CanSendMdi.Should().BeFalse();
        state.CanControlCoolant.Should().BeTrue();
        state.CanHome.Should().BeFalse();
        state.CanChangeWcs.Should().BeFalse();
        state.CanSoftReset.Should().BeFalse();
    }

    [Fact]
    public void Alarm_OnlyAllowsUnlockSoftResetAndFileLoad()
    {
        var state = CreateConnectedIdle();
        state.SetControllerStatus(ControllerStatus.Alarm);

        state.Current.Should().Be(AppOperationState.Alarm);
        state.CanUnlock.Should().BeTrue();
        state.CanHome.Should().BeTrue();
        state.CanSoftReset.Should().BeTrue();
        state.CanLoadFile.Should().BeTrue();
        state.CanStartJob.Should().BeFalse();
        state.CanJog.Should().BeFalse();
        state.CanSendMdi.Should().BeFalse();
        state.CanZeroDro.Should().BeFalse();
        state.CanZeroDroZ.Should().BeFalse();
        state.CanControlSpindle.Should().BeFalse();
        state.CanControlCoolant.Should().BeFalse();
    }
}
