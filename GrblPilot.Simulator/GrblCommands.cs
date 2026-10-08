namespace GrblPilot.Simulator;

/// <summary>
/// Grbl real-time command constants (matching GrblPilot.Core.Grbl.GrblConstants).
/// </summary>
public static class GrblCommands
{
    // --- Real-time command bytes ---
    public const byte CMD_RESET               = 0x18;
    public const byte CMD_STOP                = 0x19;
    public const byte CMD_STATUS_REPORT       = 0x80;  // ?
    public const byte CMD_CYCLE_START         = 0x81;  // ~
    public const byte CMD_FEED_HOLD           = 0x82;  // !
    public const byte CMD_GCODE_REPORT        = 0x83;
    public const byte CMD_SAFETY_DOOR         = 0x84;
    public const byte CMD_JOG_CANCEL          = 0x85;
    public const byte CMD_STATUS_REPORT_ALL   = 0x87;
    public const byte CMD_OPTIONAL_STOP_TOGGLE = 0x88;
    public const byte CMD_SINGLE_BLOCK_TOGGLE = 0x89;
    public const byte CMD_OVERRIDE_FAN0_TOGGLE = 0x8A;
    public const byte CMD_MPG_MODE_TOGGLE     = 0x8B;
    public const byte CMD_AUTO_REPORTING_TOGGLE = 0x8C;
    public const byte CMD_OVERRIDE_FEED_RESET      = 0x90;
    public const byte CMD_OVERRIDE_FEED_COARSE_PLUS  = 0x91;
    public const byte CMD_OVERRIDE_FEED_COARSE_MINUS = 0x92;
    public const byte CMD_OVERRIDE_FEED_FINE_PLUS    = 0x93;
    public const byte CMD_OVERRIDE_FEED_FINE_MINUS   = 0x94;
    public const byte CMD_OVERRIDE_RAPID_RESET     = 0x95;
    public const byte CMD_OVERRIDE_RAPID_MEDIUM    = 0x96;
    public const byte CMD_OVERRIDE_RAPID_LOW       = 0x97;
    public const byte CMD_OVERRIDE_SPINDLE_RESET       = 0x99;
    public const byte CMD_OVERRIDE_SPINDLE_COARSE_PLUS = 0x9A;
    public const byte CMD_OVERRIDE_SPINDLE_COARSE_MINUS = 0x9B;
    public const byte CMD_OVERRIDE_SPINDLE_FINE_PLUS   = 0x9C;
    public const byte CMD_OVERRIDE_SPINDLE_FINE_MINUS  = 0x9D;
    public const byte CMD_OVERRIDE_SPINDLE_STOP        = 0x9E;
    public const byte CMD_OVERRIDE_COOLANT_FLOOD_TOGGLE = 0xA0;
    public const byte CMD_OVERRIDE_COOLANT_MIST_TOGGLE  = 0xA1;
    public const byte CMD_PID_REPORT           = 0xA2;
    public const byte CMD_TOOL_ACK             = 0xA3;
    public const byte CMD_PROBE_CONNECTED_TOGGLE = 0xA4;

    /// <summary>Check if a byte is a real-time command (>= 0x80 or 0x18/0x19/0x03).</summary>
    public static bool IsRealTimeCommand(byte b) => b is >= 0x80 or 0x18 or 0x19 or 0x03;
}
