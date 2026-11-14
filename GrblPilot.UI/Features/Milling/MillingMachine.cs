/*
 * MillingMachine.cs - part of ioSender UI library
 *
 * What the milling screen asks of the machine: where its travel ends, where the work zero sits, and the
 * job that streams a program.
 *
 * v0.02 / 2026-11-14 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Job;
using GrblPilot.Core.Machine;
using GrblPilot.Core.Milling;

namespace GrblPilot.UI.Features.Milling;

/// <summary>
/// The milling screen's one door to the machine: the travel, the work zero and the job runner.
/// </summary>
/// <remarks>
/// <para>
/// Program lines leave through <see cref="IJobRunner"/> like every other program in the app — nothing here
/// streams by hand, so the air run keeps the sender's flow control, progress and stop.
/// </para>
/// <para>
/// The work zero is read off the link rather than remembered from the buttons that set it: the controller
/// already knows the offset between machine and work coordinates, so the screen sees the zero the main
/// screen set (and survives a restart) instead of a copy that can drift from it.
/// </para>
/// </remarks>
public sealed class MillingMachine
{
    /// <summary>How far an axis has to be off the machine origin to count as zeroed, in millimetres.</summary>
    private const double ZeroTolerance = 0.01;

    private readonly IMachineState _state;
    private readonly IJobRunner _jobs;

    /// <summary>Builds the screen's door to the machine.</summary>
    /// <param name="state">Where the machine is and how far it can go.</param>
    /// <param name="jobs">The one place in the app that streams lines.</param>
    public MillingMachine(IMachineState state, IJobRunner jobs)
    {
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

    /// <summary>
    /// Where the work zero sits in machine coordinates: the distance the controller has come off the
    /// machine origin, which is what <see cref="MillingSafety"/> measures the program's box against.
    /// </summary>
    /// <remarks>
    /// Z is given as a positive reach because that is how the checks are written — the same convention the
    /// zero's own unit tests pin. Its magnitude is taken rather than its sign: a controller may hang the
    /// head below the machine origin (a real router, Z negative) or above it (the simulator, Z positive),
    /// and the zero is the same distance from that origin either way.
    /// </remarks>
    public MillingPosition WorkZero
    {
        get
        {
            double x = _state.MachinePosition.X - _state.WorkPosition.X;
            double y = _state.MachinePosition.Y - _state.WorkPosition.Y;
            double z = _state.MachinePosition.Z - _state.WorkPosition.Z;

            return new MillingPosition(x, y, Math.Abs(z));
        }
    }

    /// <summary>
    /// Which axes of the work zero have been set: an axis whose zero sits on the machine origin has not
    /// been zeroed anywhere, and the operator has to do it before anything may move.
    /// </summary>
    public MillingOriginState Origin
    {
        get
        {
            MillingPosition zero = WorkZero;

            return new MillingOriginState
            {
                XSet = Math.Abs(zero.X) > ZeroTolerance,
                YSet = Math.Abs(zero.Y) > ZeroTolerance,
                ZSet = Math.Abs(zero.Z) > ZeroTolerance,
            };
        }
    }

    /// <summary>How many lines of the loaded program the sender has finished.</summary>
    public int CurrentLine => _jobs.CurrentLine;

    /// <summary>How many lines the loaded program has.</summary>
    public int TotalLines => _jobs.TotalLines;

    /// <summary>What the job runner is doing.</summary>
    public JobState State => _jobs.State;

    /// <summary>Whether the job runner is in the middle of a program.</summary>
    public bool IsRunning => _jobs.State is JobState.Running or JobState.Paused or JobState.AwaitingToolChange;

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
}
