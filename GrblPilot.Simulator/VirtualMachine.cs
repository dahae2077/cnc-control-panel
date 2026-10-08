namespace GrblPilot.Simulator;

/// <summary>
/// Virtual CNC machine state: position, modal state, tool, spindle, coolant.
/// Centralized state transitions with validation.
/// </summary>
public class VirtualMachine
{
    private readonly SimulatorConfig _config;
    private GrblState _state = GrblState.Idle;

    // --- Machine position (absolute) ---
    public double X { get; private set; }
    public double Y { get; private set; }
    public double Z { get; private set; }

    // --- Work coordinate offsets (G54-G59) ---
    public double[] WorkOffsets { get; } = new double[3 * 6]; // G54-G59: 6 offsets of X,Y,Z
    public double G92OffsetX { get; set; }
    public double G92OffsetY { get; set; }
    public double G92OffsetZ { get; set; }

    // --- Modal state ---
    public int ActiveCoordSystem { get; set; } = 1; // 1 = G54, default
    public bool IsAbsoluteMode { get; set; } = true;   // G90
    public bool IsMetric { get; set; } = true;         // G21
    public int Plane { get; set; } = 17;               // G17/G18/G19
    public double FeedRate { get; set; }
    public int SpindleRPM { get; set; }
    public bool SpindleCW { get; set; }
    public bool SpindleCCW { get; set; }
    public bool FloodCoolant { get; set; }
    public bool MistCoolant { get; set; }
    public int ToolIndex { get; set; }

    // --- Tool table ---

    /// <summary>
    /// The lengths a <c>G10 L1 P… Z…</c> put in the tool table, by tool number, in millimetres
    /// (<c>agent/specs/grblhal-protocol.md</c> §7.6). A real controller keeps this in its own
    /// non-volatile storage, so it survives the reset a run begins with — only what a G43 applied
    /// is run state.
    /// </summary>
    public Dictionary<int, double> ToolLengths { get; } = new();

    /// <summary>
    /// The tool length offset a <c>G43</c> applied and a <c>G49</c> takes off, in millimetres.
    /// </summary>
    /// <remarks>
    /// It is part of the work coordinate offset the controller reports — §5.5:
    /// <c>WCO = CoordinateSystemOrigin + G92Offset + ToolOffset</c> — so applying it leaves the tool
    /// where it is and re-reads the work position in the shifted frame, just as selecting another
    /// coordinate system does.
    /// </remarks>
    public double ToolLengthOffset { get; set; }

    // --- Homing ---
    public bool IsHomed { get; set; }
    public bool IsHoming { get; set; }

    /// <summary>
    /// A manual tool change (M6) is waiting for the operator. While set, the controller stays in
    /// the <see cref="GrblState.Tool"/> state and does not acknowledge the M6 line; the
    /// acknowledgement (real-time command 0xA3) is what releases it, like grblHAL.
    /// </summary>
    public bool ToolChangePending { get; set; }

    // --- State (centralized, use SetState to transition) ---
    public GrblState State
    {
        get => _state;
        private set => _state = value;
    }

    /// <summary>Whether Hold deceleration is complete (true = Hold:0, false = Hold:1).</summary>
    public bool IsHoldComplete { get; private set; }

    /// <summary>Active alarm code (0 = no alarm).</summary>
    public int AlarmCode { get; private set; }

    // --- Overrides ---
    public int FeedOverride { get; set; } = 100;
    public int RapidOverride { get; set; } = 100;
    public int SpindleOverride { get; set; } = 100;

    // --- Auto-reporting ---
    public bool AutoReportingEnabled { get; set; }

    // --- Buffer tracking ---
    public int PlanBufferAvailable { get; set; }
    public int RxBufferAvailable { get; set; }

    // --- Toggle states (independent of GrblState) ---
    public bool IsOptionalStopEnabled { get; set; }
    public bool IsSingleBlockEnabled { get; set; }
    public bool IsMpgModeEnabled { get; set; }
    public bool IsProbeConnected { get; set; } = true;
    public bool FanEnabled { get; set; }

    /// <summary>Last motion mode: 0 for G0, 1 for G1 (used for $G response).</summary>
    public bool IsLastMotionG1 { get; set; }

    public VirtualMachine(SimulatorConfig config)
    {
        _config = config;
        PlanBufferAvailable = config.PlanBufferSize;
        RxBufferAvailable = config.RxBufferSize;
        AutoReportingEnabled = config.EnableAutoReporting;
    }

    // --- Centralized state transitions ---

    /// <summary>
    /// Transition to a new state with validation.
    /// Returns true if the transition is valid and was applied.
    /// </summary>
    public bool SetState(GrblState newState, int alarmCode = 0)
    {
        // Alarm can be entered from most states
        if (newState == GrblState.Alarm)
        {
            _state = GrblState.Alarm;
            AlarmCode = alarmCode > 0 ? alarmCode : 1;
            IsHoldComplete = false;
            return true;
        }

        // Validate transition based on current state
        var valid = (_state, newState) switch
        {
            (GrblState.Idle, GrblState.Hold) => true,
            (GrblState.Idle, GrblState.Run) => true,
            (GrblState.Idle, GrblState.Home) => true,
            (GrblState.Idle, GrblState.Check) => true,
            (GrblState.Idle, GrblState.Jog) => true,
            (GrblState.Idle, GrblState.Tool) => true,
            (GrblState.Idle, GrblState.Sleep) => true,

            // From Run: can go to Idle, Hold, Door, Alarm
            (GrblState.Run, GrblState.Idle) => true,
            (GrblState.Run, GrblState.Hold) => true,
            (GrblState.Run, GrblState.Door) => true,
            // A manual tool change parks a *running* program: M6 while cycling enters Tool
            // (agent/specs/grbl-protocol.md §8). Without this the state stayed Run and the sender never
            // saw the change.
            (GrblState.Run, GrblState.Tool) => true,

            // From Hold: can go to Idle (cycle start), Run (resume not supported yet), Alarm
            (GrblState.Hold, GrblState.Idle) => true,
            (GrblState.Hold, GrblState.Run) => true,

            // From Home: can go to Idle
            (GrblState.Home, GrblState.Idle) => true,

            // From Check: can go to Idle
            (GrblState.Check, GrblState.Idle) => true,

            // From Jog: can go to Idle
            (GrblState.Jog, GrblState.Idle) => true,

            // From Tool: can go to Idle
            (GrblState.Tool, GrblState.Idle) => true,

            // From Door: can go to Idle (door closed, resume), Hold, Alarm
            (GrblState.Door, GrblState.Idle) => true,
            (GrblState.Door, GrblState.Hold) => true,

            // From Sleep: can go to Idle
            (GrblState.Sleep, GrblState.Idle) => true,

            // From Alarm: can go to Idle (unlock via $X)
            (GrblState.Alarm, GrblState.Idle) => true,

            // Any state can go to Alarm (handled above)
            // Same state is always valid
            _ when _state == newState => true,

            _ => false
        };

        if (!valid)
            return false;

        _state = newState;

        // Handle state entry actions
        switch (newState)
        {
            case GrblState.Hold:
                IsHoldComplete = false; // Start in decelerating state (Hold:1)
                break;
            case GrblState.Idle:
                IsHoldComplete = false;
                if (_state != GrblState.Alarm) // Alarm stays until $X
                    AlarmCode = 0;
                break;
        }

        return true;
    }

    /// <summary>Mark hold deceleration as complete (Hold:0).</summary>
    public void CompleteHold()
    {
        if (_state == GrblState.Hold)
            IsHoldComplete = true;
    }

    /// <summary>Check if machine is in a state that allows motion.</summary>
    public bool CanExecuteMotion =>
        _state is GrblState.Idle or GrblState.Run or GrblState.Check or GrblState.Jog;

    /// <summary>Check if machine is in a state that allows GCode streaming.</summary>
    public bool CanStreamGCode =>
        _state is GrblState.Idle or GrblState.Run or GrblState.Check;

    // --- Work position calculation ---

    /// <summary>Work position = MachinePosition - WorkOffset - G92Offset - the applied tool length.</summary>
    public double WorkX => X - WorkOffsetX - G92OffsetX;
    public double WorkY => Y - WorkOffsetY - G92OffsetY;
    public double WorkZ => Z - WorkOffsetZ - G92OffsetZ - ToolLengthOffset;

    internal double WorkOffsetX => ActiveCoordSystem == 0 ? 0 : WorkOffsets[(ActiveCoordSystem - 1) * 3];
    internal double WorkOffsetY => ActiveCoordSystem == 0 ? 0 : WorkOffsets[(ActiveCoordSystem - 1) * 3 + 1];
    internal double WorkOffsetZ => ActiveCoordSystem == 0 ? 0 : WorkOffsets[(ActiveCoordSystem - 1) * 3 + 2];

    // --- Position methods ---

    /// <summary>Resolve target position based on G90/G91, relative to the machine position.</summary>
    public (double x, double y, double z) ResolveTarget(double x, double y, double z) =>
        ResolveTargetFrom(X, Y, Z, x, y, z);

    /// <summary>
    /// Resolve a target against an explicit base position. The planner plans ahead of the machine,
    /// so a relative move must be resolved against where the program will be, not where the
    /// machine is (`agent/specs/grbl-protocol.md` §6.2).
    /// </summary>
    public (double x, double y, double z) ResolveTargetFrom(
        double baseX, double baseY, double baseZ, double x, double y, double z)
    {
        if (IsAbsoluteMode && IsMetric)
            return (x, y, z);
        if (!IsAbsoluteMode && IsMetric)
            return (baseX + x, baseY + y, baseZ + z);
        // Imperial: convert inches to mm (simplified)
        double scale = 25.4;
        if (IsAbsoluteMode)
            return (x * scale, y * scale, z * scale);
        else
            return (baseX + x * scale, baseY + y * scale, baseZ + z * scale);
    }

    /// <summary>
    /// The machine coordinate where the probe trips on <paramref name="axis"/>, or <c>null</c> when
    /// none is configured — see <see cref="SimulatorConfig.ProbeSurfaceZ"/>.
    /// </summary>
    public double? ProbeSurface(char axis) => char.ToUpperInvariant(axis) switch
    {
        'X' => _config.ProbeSurfaceX,
        'Y' => _config.ProbeSurfaceY,
        'Z' => _config.ProbeSurfaceZ,
        _ => null,
    };

    /// <summary>Move to position (machine coordinates). Clamps to travel limits.</summary>
    public void MoveTo(double mx, double my, double mz)
    {
        X = Math.Clamp(mx, 0, _config.MaxTravelX);
        Y = Math.Clamp(my, 0, _config.MaxTravelY);
        Z = Math.Clamp(mz, 0, _config.MaxTravelZ);
    }

    public void ResetPosition() => MoveTo(0, 0, 0);

    public void SetSpindleState(bool cw, bool ccw)
    {
        SpindleCW = cw;
        SpindleCCW = ccw;
    }

    public void Reset()
    {
        X = Y = Z = 0;
        G92OffsetX = G92OffsetY = G92OffsetZ = 0;
        // What a G43 applied is run state; the table itself is the controller's own storage and
        // outlives a reset, exactly as it does on a real controller.
        ToolLengthOffset = 0;
        Array.Clear(WorkOffsets);
        ActiveCoordSystem = 1;
        IsAbsoluteMode = true;
        IsMetric = true;
        Plane = 17;
        FeedRate = 0;
        SpindleRPM = 0;
        SpindleCW = false;
        SpindleCCW = false;
        FloodCoolant = false;
        MistCoolant = false;
        IsHomed = false;
        IsHoming = false;
        IsHoldComplete = false;
        AlarmCode = 0;
        _state = GrblState.Idle;
        FeedOverride = 100;
        RapidOverride = 100;
        SpindleOverride = 100;
        PlanBufferAvailable = _config.PlanBufferSize;
        RxBufferAvailable = _config.RxBufferSize;
        IsOptionalStopEnabled = false;
        IsSingleBlockEnabled = false;
        IsMpgModeEnabled = false;
        IsProbeConnected = true;
        FanEnabled = false;
    }
}

/// <summary>Mirrors GrblPilot.Core.Grbl.GrblStates.</summary>
public enum GrblState
{
    Unknown = 0,
    Idle,
    Run,
    Tool,
    Hold,
    Home,
    Check,
    Jog,
    Alarm,
    Door,
    Sleep
}
