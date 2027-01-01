/*
 * GrblConstants.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Grbl;

/// <summary>
/// Grbl real-time command bytes, system command strings, and axis indices.
/// </summary>
/// <remarks>
/// 아래 표면은 <c>agent/specs/grbl-protocol.md</c> 와 1:1 로 대응한다. 앱이 지금 쓰지 않는 항목도
/// 프로토콜이 정의한 이름 그대로 남긴다 — 지우면 "이 컨트롤러 기능을 앱이 안다"는 사실이 코드에서 사라진다.
/// 쓰이지 않는 항목에는 대응 절(§)을 각주로 달아 두었다.
/// </remarks>
public static class GrblConstants
{
    #region Real-time command bytes

    public const byte CMD_EXIT = 0x03;
    public const byte CMD_RESET = 0x18;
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

    public const string CMD_STATUS_REPORT_LEGACY = "?";     // §4.2 — 한 글자 상태 보고(클래식 Grbl 도 안다)
    public const string CMD_CYCLE_START_LEGACY = "~";       // §4.2 — 사이클 시작/재개
    public const string CMD_FEED_HOLD_LEGACY = "!";         // §4.2 — 피드 홀드
    public const string CMD_UNLOCK = "$X";
    public const string CMD_HOMING = "$H";
    public const string CMD_CHECK = "$C";
    public const string CMD_GETSETTINGS = "$$";
    public const string CMD_GETSETTINGS_ALL = "$+";         // §9 — `$$` 의 확장판(설정 전체)
    public const string CMD_GETPARSERSTATE = "$G";          // §9 — 파서 모달 상태 보고
    public const string CMD_GETINFO = "$I";
    public const string CMD_GETINFO_EXTENDED = "$I+";
    public const string CMD_GETNGCPARAMETERS = "$#";
    public const string CMD_GETSTARTUPLINES = "$N";         // §9 — 시작 블록 조회
    public const string CMD_GETSETTINGSDETAILS = "$ES";
    public const string CMD_GETSETTINGSGROUPS = "$EG";
    public const string CMD_GETALARMCODES = "$EA";          // §9 — 알람 코드 목록(grblHAL)
    public const string CMD_GETERRORCODES = "$EE";          // §9 — 에러 코드 목록(grblHAL)
    public const string CMD_GETSPINDLES = "$SPINDLESH";     // §9 — 스핀들 목록(grblHAL)
    public const string CMD_PROGRAM_DEMARCATION = "%";

    /// <summary>
    /// True only when <paramref name="command"/> is a single-byte Grbl real-time command
    /// (legacy <c>?</c>/<c>~</c>/<c>!</c> or a control/extended byte). Ordinary 1-character
    /// line inputs such as <c>X</c>, <c>G</c>, or <c>$</c> must keep their line terminator so
    /// the controller does not hold the fragment in its RX buffer and merge it with the next line.
    /// </summary>
    public static bool IsRealTimeSingleChar(string command)
    {
        if (command.Length != 1)
            return false;

        char c = command[0];
        return c is '?' or '~' or '!' or (char)CMD_EXIT or (char)CMD_RESET || c >= 0x80;
    }

    #endregion

    #region Constants

    public const string AXISLETTERS = "XYZABCUVW";
    public const string FORMAT_METRIC = "###0.000";         // §5.2 — 미터법 좌표 표기(소수 3자리)
    public const string FORMAT_IMPERIAL = "##0.0000";       // §5.2 — 인치 좌표 표기(소수 4자리)
    public const string THCSIGNALS = "AERTOVHDUBF";

    #endregion

    #region Axis indices

    // §5.2 의 축 순서(XYZABCUVW)와 같은 인덱스다. 앱은 X/Y/Z 만 쓰지만, 회전·추가 축을 가진
    // 컨트롤러도 같은 이름으로 읽어야 하므로 프로토콜이 정의한 만큼 남긴다.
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
