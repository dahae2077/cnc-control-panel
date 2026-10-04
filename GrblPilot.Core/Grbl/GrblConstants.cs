/*
 * GrblConstants.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Grbl;

/// <summary>
/// Grbl real-time command bytes, system command strings, and axis indices.
/// </summary>
public static class GrblConstants
{
    #region Real-time command bytes

    public const byte CMD_EXIT = 0x03;
    public const byte CMD_RESET = 0x18;
    public const byte CMD_STOP = 0x19;
    public const byte CMD_STATUS_REPORT = 0x80;
    public const byte CMD_CYCLE_START = 0x81;
    public const byte CMD_FEED_HOLD = 0x82;
    public const byte CMD_GCODE_REPORT = 0x83;
    public const byte CMD_SAFETY_DOOR = 0x84;
    public const byte CMD_JOG_CANCEL = 0x85;
    public const byte CMD_STATUS_REPORT_ALL = 0x87;
    public const byte CMD_OPTIONAL_STOP_TOGGLE = 0x88;
    public const byte CMD_SINGLE_BLOCK_TOGGLE = 0x89;
    public const byte CMD_OVERRIDE_FAN0_TOGGLE = 0x8A;
    public const byte CMD_MPG_MODE_TOGGLE = 0x8B;
    public const byte CMD_AUTO_REPORTING_TOGGLE = 0x8C;
    public const byte CMD_OVERRIDE_FEED_RESET = 0x90;
    public const byte CMD_OVERRIDE_FEED_COARSE_PLUS = 0x91;
    public const byte CMD_OVERRIDE_FEED_COARSE_MINUS = 0x92;
    public const byte CMD_OVERRIDE_FEED_FINE_PLUS = 0x93;
    public const byte CMD_OVERRIDE_FEED_FINE_MINUS = 0x94;
    public const byte CMD_OVERRIDE_RAPID_RESET = 0x95;
    public const byte CMD_OVERRIDE_RAPID_MEDIUM = 0x96;
    public const byte CMD_OVERRIDE_RAPID_LOW = 0x97;
    public const byte CMD_OVERRIDE_SPINDLE_RESET = 0x99;
    public const byte CMD_OVERRIDE_SPINDLE_COARSE_PLUS = 0x9A;
    public const byte CMD_OVERRIDE_SPINDLE_COARSE_MINUS = 0x9B;
    public const byte CMD_OVERRIDE_SPINDLE_FINE_PLUS = 0x9C;
    public const byte CMD_OVERRIDE_SPINDLE_FINE_MINUS = 0x9D;
    public const byte CMD_OVERRIDE_SPINDLE_STOP = 0x9E;
    public const byte CMD_OVERRIDE_COOLANT_FLOOD_TOGGLE = 0xA0;
    public const byte CMD_OVERRIDE_COOLANT_MIST_TOGGLE = 0xA1;
    public const byte CMD_PID_REPORT = 0xA2;
    public const byte CMD_TOOL_ACK = 0xA3;
    public const byte CMD_PROBE_CONNECTED_TOGGLE = 0xA4;

    #endregion

    #region System command strings

    public const string CMD_STATUS_REPORT_LEGACY = "?";
    public const string CMD_CYCLE_START_LEGACY = "~";
    public const string CMD_FEED_HOLD_LEGACY = "!";
    public const string CMD_UNLOCK = "$X";
    public const string CMD_HOMING = "$H";
    public const string CMD_CHECK = "$C";
    public const string CMD_GETSETTINGS = "$$";
    public const string CMD_GETSETTINGS_ALL = "$+";
    public const string CMD_GETPARSERSTATE = "$G";
    public const string CMD_GETINFO = "$I";
    public const string CMD_GETINFO_EXTENDED = "$I+";
    public const string CMD_GETNGCPARAMETERS = "$#";
    public const string CMD_GETSTARTUPLINES = "$N";
    public const string CMD_GETSETTINGSDETAILS = "$ES";
    public const string CMD_GETSETTINGSGROUPS = "$EG";
    public const string CMD_GETALARMCODES = "$EA";
    public const string CMD_GETERRORCODES = "$EE";
    public const string CMD_GETSPINDLES = "$SPINDLESH";
    public const string CMD_PROGRAM_DEMARCATION = "%";
    public const string CMD_SDCARD_MOUNT = "$FM";
    public const string CMD_SDCARD_DIR = "$F";
    public const string CMD_SDCARD_DIR_ALL = "$F+";
    public const string CMD_SDCARD_REWIND = "$FR";
    public const string CMD_SDCARD_RUN = "$F=";
    public const string CMD_SDCARD_UNLINK = "$FD=";
    public const string CMD_SDCARD_DUMP = "$F<=";
    public const string CMD_FS_PWD = "$PWD";

    #endregion

    #region Constants

    public const string AXISLETTERS = "XYZABCUVW";
    public const string FORMAT_METRIC = "###0.000";
    public const string FORMAT_IMPERIAL = "##0.0000";
    public const string NO_TOOL = "None";
    public const string THCSIGNALS = "AERTOVHDUBF";

    #endregion

    #region Axis indices

    public const int X_AXIS = 0;
    public const int Y_AXIS = 1;
    public const int Z_AXIS = 2;
    public const int A_AXIS = 3;
    public const int B_AXIS = 4;
    public const int C_AXIS = 5;
    public const int U_AXIS = 6;
    public const int V_AXIS = 7;
    public const int W_AXIS = 8;

    #endregion
}
