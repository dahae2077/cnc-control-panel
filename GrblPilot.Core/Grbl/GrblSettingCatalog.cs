/*
 * GrblSettingCatalog.cs - part of GrblPilot Core library
 *
 * Reference metadata (localization keys, default group, unit, and English fallback text)
 * for standard Grbl v1.1 and grblHAL $ settings.
 */

using GrblPilot.Core.Protocol;

namespace GrblPilot.Core.Grbl;

/// <summary>Editor control kind used for a controller setting row.</summary>
public enum GrblSettingEditorKind
{
    Text,
    Boolean,
    Bitmask,
    Enum,
}

/// <summary>Semantic value input type for a controller setting.</summary>
public enum GrblSettingValueKind
{
    Text,
    Integer,
    Decimal,
    Boolean,
    Bitmask,
    Enum,
}

/// <summary>One selectable bit flag or enum option for a setting.</summary>
public sealed record GrblSettingOption(int Value, string LabelKey, string EnglishLabel);

/// <summary>
/// Metadata entry describing a standard Grbl/grblHAL <c>$</c> setting.
/// </summary>
public sealed record GrblSettingMetadata(
    int Id,
    string GroupKey,
    string DefaultUnit,
    string EnglishName,
    string EnglishDescription);

/// <summary>
/// Top-level category grouping multiple setting subcategories (<see cref="GrblSettingMetadata.GroupKey"/>)
/// for the two-level navigation tree in the controller settings dialog.
/// </summary>
public sealed record GrblSettingCategoryDefinition(
    string Key,
    string EnglishName,
    IReadOnlyList<string> GroupKeys);

/// <summary>
/// Maps numeric Grbl/grblHAL <c>$</c> setting IDs to localization resource keys and
/// human-readable fallback names, units, groups, and descriptions.
/// </summary>
/// <remarks>
/// Controllers that support <c>$ES</c>/<c>$EG</c> provide their own short names and grouping,
/// while legacy Grbl v1.1 or firmware without descriptions omit metadata entirely. This catalog
/// supplies operator-friendly names and explanations in both Korean and English regardless of
/// whether the controller sent <c>$ES</c> metadata.
/// </remarks>
public static class GrblSettingCatalog
{
    public const string DefaultGroupKey = "General";
    public const string AllCategoryKey = "All";

    /// <summary>Two-level category tree definitions: top-level category -> child group keys.</summary>
    public static IReadOnlyList<GrblSettingCategoryDefinition> Categories { get; } =
    [
        new("Motion", "Motion & Axes", ["Axes", "Homing"]),
        new("SafetySignals", "Safety & Signals", ["Limits", "Signals", "Safety"]),
        new("Machining", "Machining & Tools", ["Spindle", "ToolChange"]),
        new("System", "System & Comms", ["General", "Reporting", "IO", "Network"]),
    ];

    /// <summary>
    /// Returns the catalog group keys included by a subcategory node.
    /// The unified <c>Axes</c> node combines per-axis settings (<c>Axes</c>) with common
    /// motor/stepper timing settings (<c>Stepper</c>).
    /// </summary>
    public static IReadOnlyList<string> GetSubcategoryGroupKeys(string groupKey) =>
        string.Equals(groupKey, "Axes", StringComparison.OrdinalIgnoreCase)
            ? ["Axes", "Stepper"]
            : [groupKey];

    /// <summary>Localization resource key for a top-level category name.</summary>
    public static string GetCategoryResourceKey(string categoryKey) => $"Setting_Category_{categoryKey}";

    /// <summary>English fallback label for a top-level category key.</summary>
    public static string GetCategoryFallback(string categoryKey)
    {
        if (categoryKey == AllCategoryKey)
            return "All Settings";

        return Categories.FirstOrDefault(c => string.Equals(c.Key, categoryKey, StringComparison.OrdinalIgnoreCase))
            ?.EnglishName ?? categoryKey;
    }

    private static readonly IReadOnlyDictionary<string, string> GroupFallbacks =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["General"] = "General",
            ["Stepper"] = "Stepper & Timing",
            ["Signals"] = "Signals & Invert",
            ["Limits"] = "Limits",
            ["Homing"] = "Homing",
            ["Spindle"] = "Spindle & Laser",
            ["Axes"] = "Axes",
            ["ToolChange"] = "Tool Change",
            ["Safety"] = "Safety & Delays",
            ["IO"] = "Auxiliary I/O",
            ["Network"] = "Network",
            ["Reporting"] = "Status Reporting",
        };

    private static readonly IReadOnlyDictionary<int, GrblSettingMetadata> Entries =
        BuildCatalog();

    /// <summary>All known standard setting IDs in ascending order.</summary>
    public static IReadOnlyList<int> KnownIds { get; } = Entries.Keys.OrderBy(id => id).ToArray();

    /// <summary>All known group keys.</summary>
    public static IReadOnlyList<string> KnownGroupKeys { get; } = GroupFallbacks.Keys.ToArray();

    /// <summary>Returns the recommended editor kind for a setting ID.</summary>
    public static GrblSettingEditorKind GetEditorKind(int id, ControllerSettingDataType reportedType)
    {
        if (BooleanSettingIds.Contains(id))
            return GrblSettingEditorKind.Boolean;

        if (EnumOptionsById.ContainsKey(id))
            return GrblSettingEditorKind.Enum;

        if (BitmaskOptionsById.ContainsKey(id))
            return GrblSettingEditorKind.Bitmask;

        return reportedType switch
        {
            ControllerSettingDataType.BOOL => GrblSettingEditorKind.Boolean,
            _ => GrblSettingEditorKind.Text,
        };
    }

    /// <summary>
    /// Returns the semantic value input kind for a setting ID (<see cref="GrblSettingValueKind.Integer"/>,
    /// <see cref="GrblSettingValueKind.Decimal"/>, <see cref="GrblSettingValueKind.Text"/>, etc.).
    /// </summary>
    public static GrblSettingValueKind GetValueKind(int id, ControllerSettingDataType reportedType = ControllerSettingDataType.TEXT)
    {
        if (BooleanSettingIds.Contains(id) || reportedType == ControllerSettingDataType.BOOL)
            return GrblSettingValueKind.Boolean;

        if (EnumOptionsById.ContainsKey(id))
            return GrblSettingValueKind.Enum;

        if (BitmaskOptionsById.ContainsKey(id))
            return GrblSettingValueKind.Bitmask;

        if (TextSettingIds.Contains(id))
            return GrblSettingValueKind.Text;

        if (IntegerSettingIds.Contains(id) || reportedType == ControllerSettingDataType.INTEGER)
            return GrblSettingValueKind.Integer;

        if (reportedType == ControllerSettingDataType.FLOAT)
            return GrblSettingValueKind.Decimal;

        return Entries.ContainsKey(id) ? GrblSettingValueKind.Decimal : GrblSettingValueKind.Text;
    }

    /// <summary>
    /// True if a numeric setting allows a leading minus sign (signed offset or machine coordinate).
    /// </summary>
    public static bool AllowsNegativeValue(int id) =>
        id == 58 || (id >= 170 && id <= 175) || id == 95;

    /// <summary>Returns bitmask or enum options for a setting ID, or an empty list if none.</summary>
    public static IReadOnlyList<GrblSettingOption> GetOptions(int id)
    {
        if (EnumOptionsById.TryGetValue(id, out IReadOnlyList<GrblSettingOption>? enumOpts))
            return enumOpts;

        if (BitmaskOptionsById.TryGetValue(id, out IReadOnlyList<GrblSettingOption>? maskOpts))
            return maskOpts;

        return [];
    }

    /// <summary>
    /// Returns true if <paramref name="id"/> is a per-axis bitmask setting whose bits 0–5
    /// correspond to axes X, Y, Z, A, B, and C.
    /// </summary>
    public static bool IsAxisBitmaskSetting(int id) =>
        BitmaskOptionsById.TryGetValue(id, out IReadOnlyList<GrblSettingOption>? options) &&
        ReferenceEquals(options, AxisOptions);

    private static readonly HashSet<int> HiddenSettingIds =
    [
        307, // WebSocket port — intentionally unsupported and hidden from UI.
    ];

    /// <summary>Returns true if a setting ID should be hidden from the controller settings UI.</summary>
    public static bool IsHidden(int id) => HiddenSettingIds.Contains(id);

    private static readonly HashSet<int> DetailSettingIds =
    [
        301, 302, 303, 304, 305, // Network detail settings collapsed by default.
    ];

    /// <summary>Returns true if a setting ID belongs in the collapsible Detail settings section.</summary>
    public static bool IsDetailSetting(int id) => DetailSettingIds.Contains(id);

    private static readonly HashSet<int> BooleanSettingIds =
    [
        6, 13, 19, 20, 39, 40, 62, 64, 384, 484, 485, 534,
    ];

    /// <summary>Free-form text settings (hostname, IPv4 addresses).</summary>
    private static readonly HashSet<int> TextSettingIds =
    [
        300, 302, 303, 304,
    ];

    /// <summary>Whole-number integer settings (must not accept decimal points).</summary>
    private static readonly HashSet<int> IntegerSettingIds =
    [
        // Timing (µs, ms)
        0,                               // Step pulse time (µs)
        1,                               // Step idle delay (ms)
        26,                              // Homing switch debounce (ms)
        29,                              // Step pulse delay (µs)
        481,                             // Auto report interval (ms)
        680,                             // Motor enable delay (ms)

        // Counts, indices, ports, and integer %
        38,                              // Spindle encoder PPR
        43,                              // Homing passes (1-128)
        305, 306, 307,                   // TCP / HTTP / WebSocket ports
        347,                             // Dual axis length fail (%)
        395,                             // Default spindle index
        398,                             // Planner buffer blocks
        519,                             // Encoder spindle index

        // Motor driver current & microsteps
        140, 141, 142, 143, 144, 145,    // Axis motor current (mA)
        150, 151, 152, 153, 154, 155,    // Axis microsteps (steps)

        // Rates, RPM, PWM frequency, and acceleration
        24, 25,                          // Homing locate / seek rate (mm/min)
        30, 31,                          // Max / min spindle speed (rpm)
        33,                              // Spindle PWM frequency (Hz)
        57, 59,                          // Parking pull-out / fast rate (mm/min)
        110, 111, 112, 113, 114, 115,    // Axis max rate (mm/min)
        120, 121, 122, 123, 124, 125,    // Axis acceleration (mm/s²)
        180, 181, 182, 183, 184, 185,    // Axis homing locate rate (mm/min)
        190, 191, 192, 193, 194, 195,    // Axis homing seek rate (mm/min)
        343, 344, 345,                   // Tool change probe rates (mm/min)
    ];

    private static readonly IReadOnlyList<GrblSettingOption> AxisOptions =
    [
        new(1, "Setting_Opt_AxisX", "X"),
        new(2, "Setting_Opt_AxisY", "Y"),
        new(4, "Setting_Opt_AxisZ", "Z"),
        new(8, "Setting_Opt_AxisA", "A"),
        new(16, "Setting_Opt_AxisB", "B"),
        new(32, "Setting_Opt_AxisC", "C"),
    ];

    private static readonly IReadOnlyList<GrblSettingOption> ControlPinOptions =
    [
        new(1, "Setting_Opt_Ctrl_Reset", "Reset"),
        new(2, "Setting_Opt_Ctrl_Hold", "Hold"),
        new(4, "Setting_Opt_Ctrl_Start", "Start"),
        new(8, "Setting_Opt_Ctrl_Door", "Door"),
        new(16, "Setting_Opt_Ctrl_BlockDelete", "Block del"),
        new(32, "Setting_Opt_Ctrl_StopDisable", "Stop dis"),
        new(64, "Setting_Opt_Ctrl_EStop", "E-Stop"),
        new(128, "Setting_Opt_Ctrl_ProbeConn", "Probe conn"),
    ];

    private static readonly IReadOnlyList<GrblSettingOption> AuxPortOptions =
    [
        new(1, "Setting_Opt_Aux0", "P0"),
        new(2, "Setting_Opt_Aux1", "P1"),
        new(4, "Setting_Opt_Aux2", "P2"),
        new(8, "Setting_Opt_Aux3", "P3"),
        new(16, "Setting_Opt_Aux4", "P4"),
        new(32, "Setting_Opt_Aux5", "P5"),
        new(64, "Setting_Opt_Aux6", "P6"),
        new(128, "Setting_Opt_Aux7", "P7"),
    ];

    private static readonly IReadOnlyDictionary<int, IReadOnlyList<GrblSettingOption>> BitmaskOptionsById =
        new Dictionary<int, IReadOnlyList<GrblSettingOption>>
        {
            [2] = AxisOptions,
            [3] = AxisOptions,
            [4] = AxisOptions,
            [5] = AxisOptions,
            [8] = AxisOptions,
            [18] = AxisOptions,
            [23] = AxisOptions,
            [37] = AxisOptions,
            [44] = AxisOptions,
            [45] = AxisOptions,
            [46] = AxisOptions,
            [47] = AxisOptions,
            [48] = AxisOptions,
            [49] = AxisOptions,
            [671] = AxisOptions,
            [742] = AxisOptions,
            [743] = AxisOptions,
            [744] = AxisOptions,
            [745] = AxisOptions,
            [14] = ControlPinOptions,
            [17] = ControlPinOptions,
            [9] =
            [
                new(1, "Setting_Opt_Pwm_Enable", "Enable"),
                new(2, "Setting_Opt_Pwm_Rpm", "RPM ctrl"),
                new(4, "Setting_Opt_Pwm_Linear", "Linear"),
            ],
            [10] =
            [
                new(1, "Setting_Opt_Status_MPos", "MPos"),
                new(2, "Setting_Opt_Status_Buf", "Buffer"),
                new(4, "Setting_Opt_Status_Line", "Line#"),
                new(8, "Setting_Opt_Status_Feed", "Feed/RPM"),
                new(16, "Setting_Opt_Status_Pins", "Pins"),
                new(32, "Setting_Opt_Status_Wco", "WCO"),
                new(64, "Setting_Opt_Status_Ovr", "Overrides"),
                new(128, "Setting_Opt_Status_Acc", "Access."),
            ],
            [15] =
            [
                new(1, "Setting_Opt_Cool_Flood", "Flood"),
                new(2, "Setting_Opt_Cool_Mist", "Mist"),
            ],
            [16] =
            [
                new(1, "Setting_Opt_Spin_Enable", "Enable"),
                new(2, "Setting_Opt_Spin_Ccw", "CCW"),
                new(4, "Setting_Opt_Spin_Pwm", "PWM"),
            ],
            [21] =
            [
                new(1, "Setting_Opt_HardLimit_Enable", "Enable"),
                new(2, "Setting_Opt_HardLimit_Strict", "Strict"),
            ],
            [22] =
            [
                new(1, "Setting_Opt_Home_Enable", "Enable"),
                new(2, "Setting_Opt_Home_Single", "Single axis"),
                new(4, "Setting_Opt_Home_Startup", "On startup"),
                new(8, "Setting_Opt_Home_SetZero", "Set zero"),
                new(16, "Setting_Opt_Home_Manual", "Manual"),
                new(32, "Setting_Opt_Home_OverrideLock", "Override lock"),
                new(64, "Setting_Opt_Home_KeepStatus", "Keep status"),
            ],
            [370] = AuxPortOptions,
            [371] = AuxPortOptions,
            [372] = AuxPortOptions,
            [41] =
            [
                new(1, "Setting_Opt_Park_Enable", "Enable"),
                new(2, "Setting_Opt_Park_DeactInit", "Off on init"),
                new(4, "Setting_Opt_Park_Override", "Override ctrl"),
            ],
            [60] =
            [
                new(1, "Setting_Opt_End_RestoreOvr", "Restore ovr"),
                new(2, "Setting_Opt_End_RestoreG54", "Restore G54"),
            ],
            [61] =
            [
                new(1, "Setting_Opt_Door_IgnoreIdle", "Ignore idle"),
                new(2, "Setting_Opt_Door_KeepCoolant", "Keep coolant"),
            ],
            [63] =
            [
                new(1, "Setting_Opt_Hold_LaserOff", "Laser off"),
                new(2, "Setting_Opt_Hold_Restore", "Restore"),
                new(4, "Setting_Opt_Hold_MinRpm", "Min RPM"),
            ],
            [346] =
            [
                new(1, "Setting_Opt_TcOpt_RestorePos", "Restore pos"),
                new(2, "Setting_Opt_TcOpt_AtG30", "At G30"),
                new(4, "Setting_Opt_TcOpt_FastPull", "Fast pulloff"),
            ],
            [486] =
            [
                new(1, "Setting_Opt_Lock_G591", "G59.1"),
                new(2, "Setting_Opt_Lock_G592", "G59.2"),
                new(4, "Setting_Opt_Lock_G593", "G59.3"),
            ],
            [650] =
            [
                new(1, "Setting_Opt_Fs_AutoMount", "Auto mount SD"),
                new(2, "Setting_Opt_Fs_HideLfs", "Hide LittleFS"),
                new(4, "Setting_Opt_Fs_Hier", "Hierarchical"),
            ],
            [676] =
            [
                new(1, "Setting_Opt_Reset_ClearHomed", "Clear homed"),
                new(2, "Setting_Opt_Reset_ClearOffsets", "Clear offsets"),
                new(4, "Setting_Opt_Reset_ClearRapids", "Clear rapids"),
                new(8, "Setting_Opt_Reset_ClearFeed", "Clear feed"),
            ],
        };

    private static readonly IReadOnlyDictionary<int, IReadOnlyList<GrblSettingOption>> EnumOptionsById =
        new Dictionary<int, IReadOnlyList<GrblSettingOption>>
        {
            [32] =
            [
                new(0, "Setting_Opt_Mode_Normal", "Normal"),
                new(1, "Setting_Opt_Mode_Laser", "Laser"),
                new(2, "Setting_Opt_Mode_Lathe", "Lathe"),
            ],
            [42] =
            [
                new(0, "Setting_Opt_AxisX", "X"),
                new(1, "Setting_Opt_AxisY", "Y"),
                new(2, "Setting_Opt_AxisZ", "Z"),
            ],
            [301] =
            [
                new(0, "Setting_Opt_Ip_Static", "Static"),
                new(1, "Setting_Opt_Ip_Dhcp", "DHCP"),
                new(2, "Setting_Opt_Ip_Auto", "AutoIP"),
            ],
            [341] =
            [
                new(0, "Setting_Opt_Tc_Normal", "Normal"),
                new(1, "Setting_Opt_Tc_Manual", "Manual"),
                new(2, "Setting_Opt_Tc_Auto", "Auto G59.3"),
                new(3, "Setting_Opt_Tc_Ignore", "Ignore M6"),
            ],
        };

    /// <summary>
    /// If <paramref name="id"/> is a per-axis setting (<c>$100</c>–<c>$165</c>), returns its axis
    /// index (<c>0=X .. 5=C</c>), localization key, and English group label.
    /// </summary>
    public static bool TryGetAxisGroup(int id, out int axisIndex, out string resourceKey, out string englishLabel)
    {
        if (id >= 100 && id <= 199)
        {
            int offset = id % 10;
            if (offset >= 0 && offset < AxisLetters.Length)
            {
                string letter = AxisLetters[offset];
                axisIndex = offset;
                resourceKey = $"Setting_AxisGroup_{letter}";
                englishLabel = $"{letter} Axis";
                return true;
            }
        }

        axisIndex = -1;
        resourceKey = string.Empty;
        englishLabel = string.Empty;
        return false;
    }

    private static readonly string[] AxisLetters = ["X", "Y", "Z", "A", "B", "C"];

    /// <summary>Looks up metadata for a setting ID.</summary>
    public static bool TryGet(int id, out GrblSettingMetadata metadata) =>
        Entries.TryGetValue(id, out metadata!);

    /// <summary>Localization resource key for a setting's feature name.</summary>
    public static string GetNameResourceKey(int id) => $"Setting_{id}_Name";

    /// <summary>Localization resource key for a setting's description.</summary>
    public static string GetDescriptionResourceKey(int id) => $"Setting_{id}_Desc";

    /// <summary>Localization resource key for a group name.</summary>
    public static string GetGroupResourceKey(string groupKey) => $"Setting_Group_{groupKey}";

    /// <summary>English fallback label for a group key.</summary>
    public static string GetGroupFallback(string groupKey) =>
        GroupFallbacks.TryGetValue(groupKey, out string? name) ? name : groupKey;

    /// <summary>Maps a controller-reported English group name to a known group key when possible.</summary>
    public static string ResolveGroupKey(int id, string? controllerGroupName)
    {
        if (!string.IsNullOrWhiteSpace(controllerGroupName))
        {
            string trimmed = controllerGroupName.Trim();
            if (trimmed.Equals("General", StringComparison.OrdinalIgnoreCase))
                return "General";
            if (trimmed.Contains("Stepper", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Contains("Motor", StringComparison.OrdinalIgnoreCase))
                return "Stepper";
            if (trimmed.Contains("Limit", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Contains("Work area", StringComparison.OrdinalIgnoreCase))
                return "Limits";
            if (trimmed.Contains("Homing", StringComparison.OrdinalIgnoreCase))
                return "Homing";
            if (trimmed.Contains("Spindle", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Contains("Laser", StringComparison.OrdinalIgnoreCase))
                return "Spindle";
            if (trimmed.Contains("Tool", StringComparison.OrdinalIgnoreCase))
                return "ToolChange";
            if (trimmed.Contains("Safety", StringComparison.OrdinalIgnoreCase))
                return "Safety";
            if (trimmed.Contains("Network", StringComparison.OrdinalIgnoreCase))
                return "Network";
            if (trimmed.Contains("Auxiliary", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Contains("I/O", StringComparison.OrdinalIgnoreCase))
                return "IO";
            if (trimmed.Contains("Axis", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Contains("Axes", StringComparison.OrdinalIgnoreCase))
                return "Axes";
            if (trimmed.Contains("Signal", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Contains("Control", StringComparison.OrdinalIgnoreCase))
                return "Signals";
            if (trimmed.Contains("Report", StringComparison.OrdinalIgnoreCase))
                return "Reporting";
        }

        return Entries.TryGetValue(id, out GrblSettingMetadata? meta)
            ? meta.GroupKey
            : DefaultGroupKey;
    }

    private static Dictionary<int, GrblSettingMetadata> BuildCatalog()
    {
        var list = new List<GrblSettingMetadata>
        {
            // ── Stepper & Timing ─────────────────────────────────────────
            new(0, "Stepper", "µs", "Step pulse time",
                "Width of each step pulse sent to stepper/servo drivers (typically 3–10 µs)."),
            new(1, "Stepper", "ms", "Step idle delay",
                "Time motors stay energized after motion stops; 255 keeps them always enabled."),
            new(2, "Stepper", "mask", "Step pulse invert",
                "Bitmask inverting step pulse polarity per axis (1=X, 2=Y, 4=Z, 8=A, 16=B, 32=C)."),
            new(3, "Stepper", "mask", "Step direction invert",
                "Bitmask inverting motion direction per axis (1=X, 2=Y, 4=Z, 8=A, 16=B, 32=C)."),
            new(4, "Stepper", "mask", "Invert step enable",
                "Bitmask inverting stepper enable pin polarity per axis (63=all 6 axes inverted)."),
            new(8, "Stepper", "mask", "Ganged axis dir invert",
                "Bitmask inverting the direction of the secondary (ganged) motor on an axis."),
            new(29, "Stepper", "µs", "Step pulse delay",
                "Delay between direction pin change and step pulse rising edge for slow optocouplers."),
            new(37, "Stepper", "mask", "Keep steppers enabled",
                "Axis bitmask of motors that remain energized even when idle delay expires."),
            new(680, "Stepper", "ms", "Stepper enable delay",
                "Delay from stepper enable signal to first step pulse output (0–500 ms)."),
            new(742, "Stepper", "mask", "Motor warning enable",
                "Axis bitmask enabling motor warning input monitoring."),
            new(743, "Stepper", "mask", "Invert motor warnings",
                "Axis bitmask inverting motor warning input polarity."),
            new(744, "Stepper", "mask", "Motor fault enable",
                "Axis bitmask enabling motor fault input monitoring."),
            new(745, "Stepper", "mask", "Invert motor faults",
                "Axis bitmask inverting motor fault input polarity."),

            // ── Signals & Invert ─────────────────────────────────────────
            new(5, "Signals", "mask", "Invert limit pins",
                "Bitmask inverting limit switch input polarity (0=normally open, 1=normally closed)."),
            new(6, "Signals", "bool", "Invert probe pin",
                "Inverts probe input polarity (0=normally open, 1=normally closed)."),
            new(14, "Signals", "mask", "Invert control pins",
                "Bitmask inverting control inputs (Reset, Hold, Start, Door, E-Stop, etc.)."),
            new(15, "Signals", "mask", "Invert coolant outputs",
                "Bitmask inverting coolant output pins (1=Flood, 2=Mist)."),
            new(16, "Signals", "mask", "Invert spindle signals",
                "Bitmask inverting spindle output pins (Enable, Direction, PWM)."),
            new(17, "Signals", "mask", "Disable control pull-ups",
                "Bitmask disabling internal pull-up resistors on control input pins."),
            new(18, "Signals", "mask", "Disable limit pull-ups",
                "Bitmask disabling internal pull-up resistors on limit switch input pins."),
            new(19, "Signals", "bool", "Disable probe pull-up",
                "Disables the internal pull-up resistor on the probe input pin."),

            // ── Status Reporting & General ───────────────────────────────
            new(10, "Reporting", "mask", "Status report options",
                "Bitmask selecting fields included in real-time status reports (MPos/WPos, buffer, etc.)."),
            new(11, "General", "mm", "Junction deviation",
                "Cornering speed tolerance at line junctions; smaller values slow down corners."),
            new(12, "General", "mm", "Arc tolerance",
                "Maximum chord error when approximating G2/G3 arcs into linear segments."),
            new(13, "General", "bool", "Report in inches",
                "Reports coordinates and feed rates in inches when set to 1 (0=mm)."),
            new(28, "General", "mm", "G73 retract distance",
                "Chip-breaking retract distance used in the G73 peck drilling canned cycle."),
            new(39, "Reporting", "bool", "Printable RT commands",
                "Allows ASCII real-time characters (?, ~, !); set to 0 to treat them as normal text."),
            new(40, "General", "bool", "Limit jog commands",
                "Clamps jog moves to soft limits for homed axes when set to 1."),
            new(60, "General", "mask", "End program actions",
                "Bitmask controlling actions on M2/M30 program end (1=Restore overrides, 2=Restore G54)."),
            new(62, "General", "bool", "Sleep enable",
                "Enables sleep mode ($SLP and idle sleep timeout)."),
            new(63, "General", "mask", "Feed hold actions",
                "Bitmask for feed hold actions (1=Disable laser, 2=Restore spindle/coolant on resume, 4=Set RPM to min)."),
            new(64, "General", "bool", "Force init alarm",
                "Starts the controller in alarm mode after a cold reset."),
            new(384, "General", "bool", "Disable G92 persistence",
                "When 1, G92 offsets are cleared on reset/power cycle instead of being saved."),
            new(398, "General", "", "Planner buffer blocks",
                "Number of motion blocks allocated in the planner buffer (30–1000, reboot required)."),
            new(481, "Reporting", "ms", "Auto report interval",
                "Periodic interval for automatic status reports pushed by the controller (0=off)."),
            new(534, "General", "bool", "NGC debug output",
                "Outputs NGC expression (debug, ...) messages to the console when enabled."),
            new(650, "General", "mask", "File systems options",
                "Bitmask for filesystem behavior (1=Auto mount SD, 2=Hide LittleFS, 4=Hierarchical listing)."),
            new(676, "General", "mask", "Reset actions",
                "Bitmask for soft reset actions (1=Clear homed if lost, 2=Clear offsets, 4=Clear rapids ovr, 8=Clear feed ovr)."),
            new(700, "General", "mask", "Subroutine options",
                "Bitmask for M98 subroutine handling (1=Prescan internal subroutines)."),
            new(701, "General", "mask", "Rotary options",
                "Bitmask for rotary axis feedrate options (1=Fix feedrate, 2=Revert metric conversion)."),

            // ── Limits & Homing ──────────────────────────────────────────
            new(20, "Limits", "bool", "Soft limits enable",
                "Prevents moves outside configured max travel ($130–$135); requires homing."),
            new(21, "Limits", "mask", "Hard limits enable",
                "Triggers an immediate alarm when a limit switch is hit (bit0=enable, bit1=strict)."),
            new(22, "Homing", "mask", "Homing cycle enable",
                "Bitmask enabling homing and options (enable, single-axis, on-startup, set-zero, etc.)."),
            new(23, "Homing", "mask", "Homing direction invert",
                "Bitmask reversing homing travel direction per axis (default searches positive)."),
            new(24, "Homing", "mm/min", "Homing locate feed rate",
                "Slow feed rate used on the second pass to accurately locate the limit switch."),
            new(25, "Homing", "mm/min", "Homing seek rate",
                "Fast initial search speed when moving toward the homing switch."),
            new(26, "Homing", "ms", "Homing switch debounce",
                "Debounce delay after a homing switch triggers to suppress electrical noise."),
            new(27, "Homing", "mm", "Homing pull-off distance",
                "Distance moved back off the limit switch after homing to clear the trigger."),
            new(43, "Homing", "", "Homing passes",
                "Number of homing locate passes (1–128)."),
            new(44, "Homing", "mask", "Homing cycle phase 1",
                "Axis bitmask of axes homed in phase 1."),
            new(45, "Homing", "mask", "Homing cycle phase 2",
                "Axis bitmask of axes homed in phase 2."),
            new(46, "Homing", "mask", "Homing cycle phase 3",
                "Axis bitmask of axes homed in phase 3."),
            new(47, "Homing", "mask", "Homing cycle phase 4",
                "Axis bitmask of axes homed in phase 4."),
            new(48, "Homing", "mask", "Homing cycle phase 5",
                "Axis bitmask of axes homed in phase 5."),
            new(49, "Homing", "mask", "Homing cycle phase 6",
                "Axis bitmask of axes homed in phase 6."),
            new(65, "Signals", "mask", "Probing options",
                "Bitmask configuring probing behavior (feed override, soft limits, toolsetter/probe2 auto-select, protection)."),
            new(347, "Limits", "%", "Dual axis length fail",
                "Maximum allowed length difference between dual-axis switches as a percentage of max travel."),
            new(348, "Limits", "mm", "Dual axis fail min",
                "Minimum distance threshold for dual-axis homing length fail detection."),
            new(349, "Limits", "mm", "Dual axis fail max",
                "Maximum distance threshold for dual-axis homing length fail detection."),
            new(671, "Limits", "mask", "Invert home inputs",
                "Axis bitmask inverting dedicated homing switch input polarity."),
            new(673, "Signals", "s", "Coolant on delay",
                "Delay to allow coolant to start (0 or 0.5–20 s)."),

            // ── Spindle & Laser ──────────────────────────────────────────
            new(9, "Spindle", "mask", "PWM spindle options",
                "Bitmask controlling PWM spindle output behavior (enable, RPM-controlled, etc.)."),
            new(30, "Spindle", "rpm", "Max spindle speed",
                "Maximum spindle speed corresponding to 100% PWM output."),
            new(31, "Spindle", "rpm", "Min spindle speed",
                "Minimum spindle speed corresponding to the minimum PWM duty cycle."),
            new(32, "Spindle", "enum", "Operating mode",
                "0=Normal milling, 1=Laser mode, 2=Lathe mode (enables G7/G8)."),
            new(33, "Spindle", "Hz", "Spindle PWM frequency",
                "Carrier frequency of the spindle or laser PWM control signal."),
            new(34, "Spindle", "%", "Spindle PWM off value",
                "PWM duty cycle percentage output when the spindle is turned off."),
            new(35, "Spindle", "%", "Spindle PWM min value",
                "PWM duty cycle percentage output at minimum spindle speed ($31)."),
            new(36, "Spindle", "%", "Spindle PWM max value",
                "PWM duty cycle percentage output at maximum spindle speed ($30)."),
            new(38, "Spindle", "PPR", "Spindle encoder PPR",
                "Pulses per revolution of the spindle encoder for threading and rigid tapping."),
            new(340, "Spindle", "%", "Spindle at-speed tol.",
                "Allowed RPM error percentage before motion proceeds (0=disabled)."),
            new(90, "Spindle", "", "Spindle sync P-gain",
                "Proportional gain for spindle-synchronized motion PID control."),
            new(91, "Spindle", "", "Spindle sync I-gain",
                "Integral gain for spindle-synchronized motion PID control."),
            new(92, "Spindle", "", "Spindle sync D-gain",
                "Derivative gain for spindle-synchronized motion PID control."),
            new(95, "Spindle", "", "Spindle sync max I err",
                "Maximum integrator error limit for spindle-synchronized motion PID."),
            new(395, "Spindle", "", "Default spindle",
                "Spindle index selected automatically on startup (reboot required)."),
            new(519, "Spindle", "", "Encoder spindle",
                "Specifies which spindle has the encoder attached."),
            new(539, "Spindle", "s", "Spindle off delay",
                "Delay to allow spindle to spin down after stop (0 or 0.5–60 s)."),

            // ── Tool Change ──────────────────────────────────────────────
            new(341, "ToolChange", "enum", "Tool change mode",
                "Selects M6 handling: 0=Normal, 1=Manual touch-off, 2=Auto G59.3, 3=Ignore M6."),
            new(342, "ToolChange", "mm", "TC probe distance",
                "Maximum travel distance when probing tool length during a tool change."),
            new(343, "ToolChange", "mm/min", "TC locate feed rate",
                "Slow probing feed rate for precise tool length measurement."),
            new(344, "ToolChange", "mm/min", "TC search seek rate",
                "Fast initial probing feed rate when searching for the tool setter."),
            new(345, "ToolChange", "mm/min", "TC probe pull-off rate",
                "Retract speed after initial contact before the slow locate pass."),
            new(346, "ToolChange", "mask", "Tool change options",
                "Bitmask for M6 options (1=Restore position after M6, 2=Change at G30, 4=Fast probe pull-off)."),
            new(485, "ToolChange", "bool", "Keep tool number",
                "Persists the active tool number across controller reboots when enabled."),

            // ── Safety & Auxiliary I/O ───────────────────────────────────
            new(370, "IO", "mask", "Invert aux inputs",
                "Bitmask inverting auxiliary digital input port signals."),
            new(371, "IO", "mask", "Disable aux input pull-up",
                "Bitmask disabling internal pull-up resistors on auxiliary digital inputs."),
            new(372, "IO", "mask", "Invert aux outputs",
                "Bitmask inverting auxiliary digital output port signals."),
            new(392, "Safety", "s", "Door spindle-on delay",
                "Delay before resuming motion so the spindle reaches speed after closing the door."),
            new(393, "Safety", "s", "Door coolant-on delay",
                "Delay after restarting coolant when resuming from a safety door hold."),
            new(394, "Safety", "s", "Spindle-on delay",
                "Spin-up delay after M3/M4 commands before starting cutting motion."),
            new(41, "Safety", "mask", "Parking cycle",
                "Bitmask enabling parking motion and options (1=Enable, 2=Off on init, 4=Override control)."),
            new(42, "Safety", "enum", "Parking axis",
                "Axis that performs the parking motion (0=X, 1=Y, 2=Z)."),
            new(56, "Safety", "mm", "Parking pull-out dist.",
                "Incremental retract/plunge distance for the parking axis during safety door or parking."),
            new(57, "Safety", "mm/min", "Parking pull-out rate",
                "Slow feed rate for parking pull-out and plunge moves."),
            new(58, "Safety", "mm", "Parking target",
                "Target machine coordinate for the parking axis ([-max_travel, 0])."),
            new(59, "Safety", "mm/min", "Parking fast rate",
                "Fast travel speed to and from the parking target after pull-out."),
            new(61, "Safety", "mask", "Safety door options",
                "Bitmask for safety door behavior (1=Ignore when idle, 2=Keep coolant on)."),
            new(484, "Safety", "bool", "Unlock after E-Stop",
                "Requires an explicit alarm unlock ($X) after releasing an emergency stop."),
            new(486, "General", "mask", "Lock coordinate systems",
                "Bitmask locking coordinate systems against accidental changes (1=G59.1, 2=G59.2, 4=G59.3)."),

            // ── Network ──────────────────────────────────────────────────
            new(300, "Network", "", "Controller name",
                "Name used to identify this controller on the local network (letters, digits, and hyphens only, up to 63 characters)."),
            new(301, "Network", "enum", "IP mode",
                "Network address assignment mode (0=Static, 1=DHCP, 2=AutoIP)."),
            new(302, "Network", "", "IP address",
                "Static IPv4 address of the controller when not using DHCP."),
            new(303, "Network", "", "Gateway",
                "Default IPv4 gateway address for static network configuration."),
            new(304, "Network", "", "Netmask",
                "Subnet mask for static network configuration."),
            new(305, "Network", "", "TCP port",
                "TCP port used for raw TCP G-code streaming."),
            new(306, "Network", "", "HTTP port",
                "TCP port used for the controller's built-in web interface."),
            new(307, "Network", "", "WebSocket port",
                "TCP port used for WebSocket communication."),
        };

        // Per-axis settings for up to 6 axes (X, Y, Z, A, B, C)
        string[] axes = ["X", "Y", "Z", "A", "B", "C"];
        for (int i = 0; i < axes.Length; i++)
        {
            string axis = axes[i];
            list.Add(new(100 + i, "Axes", "step/mm", $"{axis} steps/mm",
                $"Number of motor step pulses required to move the {axis} axis by 1 mm (or degree)."));
            list.Add(new(110 + i, "Axes", "mm/min", $"{axis} max rate",
                $"Maximum rapid travel speed allowed for the {axis} axis."));
            list.Add(new(120 + i, "Axes", "mm/s²", $"{axis} acceleration",
                $"Maximum acceleration and deceleration rate for the {axis} axis."));
            list.Add(new(130 + i, "Axes", "mm", $"{axis} max travel",
                $"Maximum travel distance of the {axis} axis used by soft limits and homing."));
            list.Add(new(140 + i, "Axes", "mA", $"{axis} motor current",
                $"Target RMS drive current for the {axis} axis stepper driver (if supported)."));
            list.Add(new(150 + i, "Axes", "steps", $"{axis} microsteps",
                $"Microstepping resolution configured for the {axis} axis stepper driver."));
            list.Add(new(160 + i, "Axes", "mm", $"{axis} backlash",
                $"Mechanical backlash compensation distance applied when reversing the {axis} axis."));
            list.Add(new(170 + i, "Axes", "mm", $"{axis} dual axis offset",
                $"Offset between ganged motors to compensate for homing switch inaccuracy (-10 to 10 mm)."));
            list.Add(new(180 + i, "Axes", "mm/min", $"{axis} homing locate rate",
                $"Per-axis slow homing feed rate to accurately locate the limit switch."));
            list.Add(new(190 + i, "Axes", "mm/min", $"{axis} homing seek rate",
                $"Per-axis fast homing search speed before the locate pass."));
        }

        return list.ToDictionary(entry => entry.Id);
    }
}
