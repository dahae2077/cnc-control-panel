/*
 * MachineUpdateGuard.cs - part of GrblPilot Core library
 *
 * Refuses update apply/rollback while a job is active or the machine reports motion/hold state.
 */

using GrblPilot.Core.GCode.Enums;
using GrblPilot.Core.Job;
using GrblPilot.Core.Machine;

namespace GrblPilot.Core.Updates;

/// <summary>
/// Safety guard ensuring the sender is never closed for update or rollback while machining.
/// </summary>
public sealed class MachineUpdateGuard : IUpdateGuard
{
    private readonly IJobRunner _jobRunner;
    private readonly IMachineState _machineState;

    public MachineUpdateGuard(IJobRunner jobRunner, IMachineState machineState)
    {
        _jobRunner = jobRunner ?? throw new ArgumentNullException(nameof(jobRunner));
        _machineState = machineState ?? throw new ArgumentNullException(nameof(machineState));
    }

    public UpdateGuardResult EvaluateSafety()
    {
        if (_jobRunner.State is JobState.Running or JobState.Paused or JobState.AwaitingToolChange)
            return UpdateGuardResult.Blocked($"작업 진행 중에는 업데이트/롤백할 수 없습니다 (JobState: {_jobRunner.State}).");

        if (_machineState.FeedHold)
            return UpdateGuardResult.Blocked("피드 홀드 상태에서는 업데이트/롤백할 수 없습니다.");

        if (_machineState.SpindleState != SpindleState.Off)
            return UpdateGuardResult.Blocked($"스핀들 회전 중에는 업데이트/롤백할 수 없습니다 ({_machineState.SpindleState}).");

        return UpdateGuardResult.Allowed;
    }
}
