/*
 * MillingConsoleMachine.cs - part of ioSender UI library
 *
 * What the console asks of the machine: the zero, a slow jog, and the job that streams a program.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode.Enums;
using GrblPilot.Core.Job;
using GrblPilot.Core.Machine;
using GrblPilot.Core.Milling;
using GrblPilot.Core.Protocol;

namespace GrblPilot.UI.Features.Milling;

/// <summary>
/// The console's one door to the machine: the work zero, the slow jog, and the job runner.
/// </summary>
/// <remarks>
/// <para>
/// Program lines leave through <see cref="IJobRunner"/> like every other program in the app — nothing
/// here streams by hand, so the air run and the cut keep the sender's flow control, progress and stop.
/// The zero and the jog are single commands and go down the link on their own, which is what they are:
/// the operator is standing at the tool and pressing a button once.
/// </para>
/// <para>
/// The jog is deliberately slow (100 mm/min): the operator is bringing the tool down onto a corner by
/// eye, and the machine is read in <see cref="IMachineState"/>'s terms — travel and machine position —
/// so the console never has to know the protocol.
/// </para>
/// </remarks>
public sealed class MillingConsoleMachine
{
    /// <summary>The feed a jog down onto the corner is made at, in millimetres per minute.</summary>
    private const double JogFeedRate = 100;

    private readonly IControllerProtocol _controller;
    private readonly IMachineState _state;
    private readonly IJobRunner _jobs;

    /// <summary>Builds the console's door to the machine.</summary>
    /// <param name="controller">The link's commands: the zero, the jog, the hold.</param>
    /// <param name="state">Where the machine is and how far it can go.</param>
    /// <param name="jobs">The one place in the app that streams lines.</param>
    public MillingConsoleMachine(IControllerProtocol controller, IMachineState state, IJobRunner jobs)
    {
        _controller = controller ?? throw new ArgumentNullException(nameof(controller));
        _state = state ?? throw new ArgumentNullException(nameof(state));
        _jobs = jobs ?? throw new ArgumentNullException(nameof(jobs));

        _jobs.LineCompleted += (sender, line) => LineCompleted?.Invoke(sender, line);
    }

    /// <summary>Raised as each line of the loaded program is acknowledged — the progress line reads it.</summary>
    public event EventHandler<int>? LineCompleted;

    /// <summary>How far each axis can travel, in millimetres, as the checks read it.</summary>
    /// <remarks>
    /// Grbl's Z travel comes back as a negative reach (the head hangs below the machine origin); the
    /// safety checks are written in positive distances, so Z is given as its magnitude.
    /// </remarks>
    public MillingTravel Travel => new()
    {
        X = _state.MaxTravel.X,
        Y = _state.MaxTravel.Y,
        Z = Math.Abs(_state.MaxTravel.Z),
    };

    /// <summary>Where the tool is now, in work coordinates.</summary>
    public MillingPosition Current => new(_state.WorkPosition.X, _state.WorkPosition.Y, _state.WorkPosition.Z);

    /// <summary>Where the machine stands now, in machine coordinates.</summary>
    public MillingPosition Position => new(_state.MachinePosition.X, _state.MachinePosition.Y,
                                          _state.MachinePosition.Z);

    /// <summary>How many lines of the loaded program the sender has finished.</summary>
    public int CurrentLine => _jobs.CurrentLine;

    /// <summary>How many lines the loaded program has.</summary>
    public int TotalLines => _jobs.TotalLines;

    /// <summary>What the job runner is doing.</summary>
    public JobState State => _jobs.State;

    /// <summary>Whether the job runner is in the middle of a program.</summary>
    public bool IsRunning => _jobs.State is JobState.Running or JobState.Paused or JobState.AwaitingToolChange;

    /// <summary>Zero the given axes where the machine stands now.</summary>
    public Task ZeroAsync(AxisFlags axes, CancellationToken ct = default) =>
        _controller.SetWorkZeroAsync(axes, ct);

    /// <summary>Move one axis a signed distance, slowly enough to watch.</summary>
    public Task JogAsync(char axis, double distance, CancellationToken ct = default) =>
        _controller.JogAsync(new JogCommand(axis, distance, JogFeedRate), ct);

    /// <summary>Load a program into the job and run it; the task is the whole run.</summary>
    public Task RunAsync(IReadOnlyList<string> lines, string name, CancellationToken ct = default)
    {
        _jobs.LoadProgram(lines, name);
        return _jobs.StartAsync(ct);
    }

    /// <summary>Hold the feed where the machine stands.</summary>
    public Task PauseAsync(CancellationToken ct = default) => _jobs.PauseAsync(ct);

    /// <summary>Carry on from a hold.</summary>
    public Task ResumeAsync(CancellationToken ct = default) => _jobs.ResumeAsync(ct);

    /// <summary>Stop the program.</summary>
    public Task StopAsync(CancellationToken ct = default) => _jobs.StopAsync(ct);

    /// <summary>The work zero in machine coordinates, from where the machine stands at the press.</summary>
    /// <remarks>
    /// <c>G10 L20</c> does not move the machine: it says "this place is the zero". So the place the
    /// machine stands at the press <em>is</em> the work zero in machine coordinates. Z is given as a
    /// positive reach for <see cref="MillingSafety"/>'s own convention (its unit tests pin the same).
    /// </remarks>
    public MillingPosition ZeroHere() => new(_state.MachinePosition.X, _state.MachinePosition.Y,
                                             Math.Abs(_state.MachinePosition.Z));
}
