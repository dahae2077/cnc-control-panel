/*
 * GrblMessageCatalog.cs - part of GrblPilot Core library
 *
 * Operator-facing descriptions (and localization keys) for Grbl/grblHAL alarm and error codes.
 */

namespace GrblPilot.Core.Grbl;

/// <summary>
/// Maps numeric Grbl/grblHAL alarm and error codes to localization resource keys and
/// human-readable fallback descriptions without exposing internal code numbers to operators.
/// </summary>
public static class GrblMessageCatalog
{
    public const string UnknownAlarmKey = "Alarm_Unknown";
    public const string UnknownAlarmFallback = "Machine alarm occurred";

    public const string UnknownErrorKey = "Error_Unknown";
    public const string UnknownErrorFallback = "Command error occurred";

    private static readonly IReadOnlyDictionary<int, string> AlarmFallbacks = new Dictionary<int, string>
    {
        [1] = "Hard limit triggered",
        [2] = "Soft limit triggered",
        [3] = "Reset while in motion",
        [4] = "Probe fail — already triggered before move",
        [5] = "Probe fail — no contact within travel",
        [6] = "Homing fail — reset during homing",
        [7] = "Homing fail — safety door opened",
        [8] = "Homing fail — pull-off did not clear switch",
        [9] = "Homing fail — could not find limit switch",
        [10] = "Emergency stop triggered",
        [11] = "Homing required",
        [12] = "Limit switch engaged",
        [13] = "Probe protection triggered",
        [14] = "Spindle at speed timeout",
    };

    private static readonly IReadOnlyDictionary<int, string> ErrorFallbacks = new Dictionary<int, string>
    {
        [1] = "Expected command letter",
        [2] = "Bad number format",
        [3] = "Invalid statement",
        [4] = "Negative value not allowed",
        [5] = "Setting disabled",
        [6] = "Step pulse time too short",
        [7] = "Settings read failed — defaults restored",
        [8] = "Command only allowed while idle",
        [9] = "G-code locked during alarm or jog",
        [10] = "Soft limits require homing to be enabled",
        [11] = "Command line too long",
        [12] = "Maximum step rate exceeded",
        [13] = "Safety door is open",
        [14] = "Line length exceeded",
        [15] = "Jog target exceeds machine travel",
        [16] = "Invalid jog command",
        [17] = "Laser mode requires PWM output",
        [18] = "Homing not enabled",
        [20] = "Unsupported or invalid G-code command",
        [21] = "Conflicting modal commands in line",
        [22] = "Feed rate has not been set",
        [23] = "Command requires an integer value",
        [24] = "Multiple axis commands in line",
        [25] = "Repeated G-code word in line",
        [26] = "No axis words in line",
        [27] = "Invalid line number",
        [28] = "Missing value word in line",
        [29] = "Unsupported work coordinate system",
        [30] = "Invalid G-code for G53 move",
        [31] = "Axis words not allowed in line",
        [32] = "No axis words in arc command",
        [33] = "Invalid motion target",
        [34] = "Invalid arc radius",
        [35] = "Missing arc offset words",
        [36] = "Unused value words in line",
        [37] = "Invalid tool offset axis",
        [38] = "Tool number exceeds maximum",
        [40] = "Tool change in progress — finish tool change first",
    };

    /// <summary>Returns the localization resource key for an alarm code.</summary>
    public static string GetAlarmResourceKey(int code) =>
        AlarmFallbacks.ContainsKey(code) ? $"Alarm_{code}" : UnknownAlarmKey;

    /// <summary>Returns the English operator-facing fallback description for an alarm code.</summary>
    public static string GetAlarmFallback(int code) =>
        AlarmFallbacks.TryGetValue(code, out string? text) ? text : UnknownAlarmFallback;

    /// <summary>Returns the localization resource key for an error code.</summary>
    public static string GetErrorResourceKey(int code) =>
        ErrorFallbacks.ContainsKey(code) ? $"Error_{code}" : UnknownErrorKey;

    /// <summary>Returns the English operator-facing fallback description for an error code.</summary>
    public static string GetErrorFallback(int code) =>
        ErrorFallbacks.TryGetValue(code, out string? text) ? text : UnknownErrorFallback;

    /// <summary>
    /// Attempts to parse an <c>ALARM:N</c> or <c>error:N</c> line and resolve its localization key
    /// and fallback description.
    /// </summary>
    public static bool TryDescribeProtocolLine(string? line, out string resourceKey, out string fallback)
    {
        if (!string.IsNullOrWhiteSpace(line))
        {
            string trimmed = line.Trim();
            if (trimmed.StartsWith("ALARM:", StringComparison.OrdinalIgnoreCase))
            {
                int code = GrblStateParser.ParseAlarmCode(trimmed);
                resourceKey = GetAlarmResourceKey(code);
                fallback = GetAlarmFallback(code);
                return true;
            }

            if (trimmed.StartsWith("error:", StringComparison.OrdinalIgnoreCase))
            {
                int code = GrblStateParser.ParseErrorCode(trimmed);
                resourceKey = GetErrorResourceKey(code);
                fallback = GetErrorFallback(code);
                return true;
            }
        }

        resourceKey = string.Empty;
        fallback = string.Empty;
        return false;
    }

    /// <summary>Returns all known alarm codes in ascending order.</summary>
    public static IReadOnlyList<int> KnownAlarmCodes => AlarmFallbacks.Keys.OrderBy(k => k).ToArray();

    /// <summary>Returns all known error codes in ascending order.</summary>
    public static IReadOnlyList<int> KnownErrorCodes => ErrorFallbacks.Keys.OrderBy(k => k).ToArray();
}
