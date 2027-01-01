using System.Globalization;

namespace GrblPilot.Simulator;

/// <summary>
/// Builds standard GrblHAL response strings.
/// </summary>
public class ResponseBuilder
{
    private readonly VirtualMachine _machine;
    private readonly SimulatorConfig _config;
    private readonly OtaSimulator? _ota;

    public ResponseBuilder(VirtualMachine machine, SimulatorConfig config, OtaSimulator? ota = null)
    {
        _machine = machine;
        _config = config;
        _ota = ota;
    }

    /// <summary>Welcome message sent on connect / reset.</summary>
    public string WelcomeMessage =>
        $"{_config.Identity} {_config.FirmwareBuild} ['$' or '$I' for help]";

    /// <summary>Real-time status report.</summary>
    public string BuildStatusReport()
    {
        var state = _machine.State switch
        {
            GrblState.Alarm => $"Alarm:{_machine.AlarmCode}",
            GrblState.Hold => _machine.IsHoldComplete ? "Hold:0" : "Hold:1",
            GrblState.Door => "Door",
            GrblState.Jog => "Jog",
            GrblState.Tool => "Tool",
            GrblState.Sleep => "Sleep",
            GrblState.Home => "Home",
            GrblState.Check => "Check",
            GrblState.Run => "Run",
            _ => _machine.State.ToString()
        };

        // WCO is the difference between machine position and work position — a work origin 10mm up the
        // machine reports +10, and a receiver recovers WorkX = X - WCO. Negating it here (which is
        // what this did) turned every work position into machine + offset: zeroing the DRO showed
        // twice the machine coordinate. A G92 offset is part of the sum, exactly as it is in WorkX,
        // and so is the tool length offset a G43 applied — §5.5:
        // WCO = CoordinateSystemOrigin + G92Offset + ToolOffset.
        double wcoX = _machine.WorkOffsetX + _machine.G92OffsetX;
        double wcoY = _machine.WorkOffsetY + _machine.G92OffsetY;
        double wcoZ = _machine.WorkOffsetZ + _machine.G92OffsetZ + _machine.ToolLengthOffset;
        int axes = Math.Clamp(_config.Axes, 3, 6);
        string extraAxes = axes > 3 ? string.Concat(Enumerable.Repeat(",0.000", axes - 3)) : string.Empty;

        string acc = BuildAccessoryString();

        return string.Create(CultureInfo.InvariantCulture,
            $"<{state}|MPos:{_machine.X:F3},{_machine.Y:F3},{_machine.Z:F3}{extraAxes}" +
            $"|Bf:{_machine.PlanBufferAvailable},{_machine.RxBufferAvailable}" +
            $"|FS:{_machine.FeedRate:F1},{_machine.SpindleRPM}" +
            $"|WCO:{wcoX:F3},{wcoY:F3},{wcoZ:F3}{extraAxes}" +
            $"|Ov:{_machine.FeedOverride},{_machine.RapidOverride},{_machine.SpindleOverride}" +
            $"|A:{acc}>");
    }

    private string BuildAccessoryString()
    {
        var parts = new List<string>();
        if (_machine.SpindleCW) parts.Add("S");
        if (_machine.SpindleCCW) parts.Add("C");
        if (_machine.MistCoolant) parts.Add("M");
        if (_machine.FloodCoolant) parts.Add("F");
        return string.Join("", parts);
    }

    /// <summary>$I response (legacy).</summary>
    public string InfoLegacy => $"[$I:{_config.Identity} {_config.FirmwareBuild} ['$' for help]]";

    /// <summary>$I+ response lines.</summary>
    public string[] InfoExtended
    {
        get
        {
            int axes = Math.Clamp(_config.Axes, 3, 6);
            string axisLetters = "XYZABC"[..axes];
            var lines = new List<string>
            {
                $"[VER:{_config.FirmwareVersion}.{_config.FirmwareBuild}:{_config.Identity}]",
                $"[AXS:{axes}:{axisLetters}]",
                $"[OPT:VZ,{_config.PlanBufferSize},{_config.RxBufferSize},{axes}]",
                "[NEWOPT:ENUMS,EXPR,TC,ES,RT-,HOME]",
                $"[FIRMWARE:{_config.Identity}]"
            };
            if (_ota is not null)
                lines.Add(_ota.BuildIdentityLine());
            lines.Add("ok");
            return lines.ToArray();
        }
    }

    /// <summary>$$ settings response.</summary>
    public string[] GetSettings()
    {
        var settings = new List<string>
        {
            // Standard Grbl 1.1 settings
            "$0=10.000",     // Step pulse time (microseconds)
            "$1=255",        // Step idle delay (ms)
            "$2=0",          // Step pulse invert (mask)
            "$3=5",          // Step direction invert (mask)
            "$4=0",          // Invert step enable pin
            "$5=0",          // Invert limit pins
            "$6=0",          // Invert probe pin
            "$10=1",         // Status report options (mask)
            "$11=0.010",     // Junction deviation (mm)
            "$12=0.002",     // Arc tolerance (mm)
            "$13=0",         // Report in inches (0=mm)
            "$20=1",         // Soft limits enable
            "$21=1",         // Hard limits enable
            "$22=1",         // Homing cycle enable
            "$23=3",         // Homing direction invert (mask)
            "$24=1000.000",  // Homing locate feed rate (mm/min)
            "$25=500.000",   // Homing search seek rate (mm/min)
            "$26=250",       // Homing switch debounce (ms)
            "$27=5.000",     // Homing switch pull-off (mm)
            $"$30={_config.SpindleMaxRPM}",  // Maximum spindle speed
            "$31=0",         // Minimum spindle speed
            "$32=0",         // Laser-mode enable
            $"$110={_config.MaxFeedRate:F3}",  // X-axis max rate
            $"$111={_config.MaxFeedRate:F3}",  // Y-axis max rate
            $"$112={_config.MaxFeedRate / 2:F3}",  // Z-axis max rate
            $"$120={_config.RapidFeedRate / 2:F3}", // X-axis acceleration
            $"$121={_config.RapidFeedRate / 2:F3}", // Y-axis acceleration
            $"$122={_config.RapidFeedRate / 4:F3}", // Z-axis acceleration
            $"$130={_config.MaxTravelX:F3}",  // X-axis max travel
            $"$131={_config.MaxTravelY:F3}",  // Y-axis max travel
            $"$132={_config.MaxTravelZ:F3}",  // Z-axis max travel
            "ok"
        };
        return settings.ToArray();
    }

    /// <summary>$G parser state response.</summary>
    public string ParserState
    {
        get
        {
            var gMotion = _machine.IsLastMotionG1 ? "G1" : "G0";
            var coord = $"G{53 + _machine.ActiveCoordSystem}"; // G54-G59
            return $"[GC:{gMotion} {coord} G{_machine.Plane} G{(int)(_machine.IsMetric ? 21 : 20)} " +
                   $"G{(_machine.IsAbsoluteMode ? 90 : 91)} G94 M{(int)(_machine.SpindleCW || _machine.SpindleCCW ? (_machine.SpindleCW ? 3 : 4) : 5)} " +
                   $"M{(int)(_machine.FloodCoolant ? 8 : _machine.MistCoolant ? 7 : 9)} " +
                   $"F{_machine.FeedRate:F0} S{_machine.SpindleRPM} T{_machine.ToolIndex}]";
        }
    }

    /// <summary>$# GCode parameters (coordinate offsets, and the tool table the machine keeps).</summary>
    public string[] GetNgcParameters()
    {
        var lines = new List<string>();
        for (int i = 0; i < 6; i++)
        {
            double ox = _machine.WorkOffsets[i * 3];
            double oy = _machine.WorkOffsets[i * 3 + 1];
            double oz = _machine.WorkOffsets[i * 3 + 2];
            lines.Add(string.Create(CultureInfo.InvariantCulture,
                $"[G{i + 54}:{ox:F3},{oy:F3},{oz:F3}]"));
        }
        lines.Add(string.Create(CultureInfo.InvariantCulture,
            $"[G92:{_machine.G92OffsetX:F3},{_machine.G92OffsetY:F3},{_machine.G92OffsetZ:F3}]"));

        // The table the machine keeps, in tool-number order so the answer is the same every time.
        // Only the length is modelled: it is the one thing a G10 L1 can carry that the app writes
        // (see GCodeInterpreter), so the diameter and the description are grblHAL's own [TLB:…]
        // fields left at zero and empty rather than invented.
        foreach (int tool in _machine.ToolLengths.Keys.Order())
            lines.Add(string.Create(CultureInfo.InvariantCulture,
                $"[TLB:{tool}:0.000,0.000,{_machine.ToolLengths[tool]:F3}:0.000:]"));

        lines.Add("ok");
        return lines.ToArray();
    }

    /// <summary>$N startup lines (empty).</summary>
    public string[] StartupLines => new[] { "ok" };

    /// <summary>$ES settings metadata.</summary>
    public string[] GetSettingsDetails()
    {
        // Simplified metadata for common Grbl settings
        var lines = new List<string>
        {
            "0|0|Step pulse time|us|5|###0.000|3|100",
            "1|0|Step idle delay|ms|5|###0|0|255",
            "2|0|Step pulse invert|mask|1|#|0|255",
            "3|0|Step direction invert|mask|1|#|0|255",
            "4|0|Invert step enable|bool|0||0|1",
            "5|0|Invert limit pins|bool|0||0|1",
            "6|0|Invert probe pin|bool|0||0|1",
            "10|0|Status report mask|mask|1|#|0|255",
            "11|0|Junction deviation|mm|6|0.000|0.001|10",
            "12|0|Arc tolerance|mm|6|0.000|0.001|1",
            "13|0|Report inches|bool|0||0|1",
            "20|1|Soft limits|bool|0||0|1",
            "21|1|Hard limits|bool|0||0|1",
            "22|1|Homing cycle|bool|0||0|1",
            "23|1|Homing dir invert|mask|1|#|0|255",
            "24|1|Homing feed|mm/min|6|0.000|1|10000",
            "25|1|Homing seek|mm/min|6|0.000|1|10000",
            "26|1|Homing debounce|ms|5|###0|0|2000",
            "27|1|Homing pull-off|mm|6|0.000|0|100",
            "30|2|Max spindle speed|rpm|5|###0|0|100000",
            "31|2|Min spindle speed|rpm|5|###0|0|100000",
            "32|0|Laser mode|bool|0||0|1",
            $"110|0|X max rate|mm/min|6|0.000|1|{_config.MaxFeedRate:F0}",
            $"111|0|Y max rate|mm/min|6|0.000|1|{_config.MaxFeedRate:F0}",
            $"112|0|Z max rate|mm/min|6|0.000|1|{_config.MaxFeedRate / 2:F0}",
            $"120|0|X accel|mm/sec^2|6|0.000|1|{_config.RapidFeedRate / 2:F0}",
            $"121|0|Y accel|mm/sec^2|6|0.000|1|{_config.RapidFeedRate / 2:F0}",
            $"122|0|Z accel|mm/sec^2|6|0.000|1|{_config.RapidFeedRate / 4:F0}",
            $"130|1|X max travel|mm|6|0.000|0|{_config.MaxTravelX:F0}",
            $"131|1|Y max travel|mm|6|0.000|0|{_config.MaxTravelY:F0}",
            $"132|1|Z max travel|mm|6|0.000|0|{_config.MaxTravelZ:F0}",
            "ok"
        };
        return lines.ToArray();
    }

    /// <summary>$EG settings groups.</summary>
    public static string[] GetSettingsGroups() => new[]
    {
        "0|Motor control",
        "1|Work area",
        "2|Spindle",
        "ok"
    };

    /// <summary>$EA alarm codes.</summary>
    public static string[] GetAlarmCodes() => new[]
    {
        "1|Hard limit",
        "2|Soft limit",
        "3|Abort during cycle",
        "4|Probe fail initial",
        "5|Probe fail contact",
        "6|Homing fail reset",
        "7|Homing fail door",
        "8|Homing fail pulloff",
        "9|Homing fail approach",
        "10|Spindle alarm",
        "ok"
    };

    /// <summary>$EE error codes.</summary>
    public static string[] GetErrorCodes() => new[]
    {
        "1|Expected command letter",
        "2|Bad number format",
        "3|Invalid statement",
        "4|Value < 0",
        "5|Setting disabled",
        "6|Value < 3 usec",
        "7|EEPROM read fail",
        "8|Not idle",
        "9|GCode locked",
        "10|Homing not enabled",
        "11|Line overflow",
        "12|Max step rate",
        "13|Check mode door",
        "14|Line empty",
        "15|Travel exceeded",
        "17|Jog no axis",
        "20|Unsupported command",
        "22|Feed rate undefined",
        "23|Safety door",
        "33|Motion no target",
        "ok"
    };

    /// <summary>$SPINDLESH spindle definitions.</summary>
    public static string[] GetSpindleDefinitions() => new[]
    {
        "[SPINDLE:0:PWM|0|1000|0|100|100]",
        "ok"
    };

    /// <summary>ok response.</summary>
    public static string Ok => "ok";

    /// <summary>error response.</summary>
    public static string Error(int code) => $"error:{code}";

    /// <summary>ALARM response.</summary>
    public static string Alarm(int code) => $"ALARM:{code}";
}
