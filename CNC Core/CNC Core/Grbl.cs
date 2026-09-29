/*
 * Grbl.cs - part of CNC Controls library
 *
 * v0.47 / 2026-04-29 / Io Engineering (Terje Io)
 *
 */

/*

Copyright (c) 2018-2026, Io Engineering (Terje Io)
All rights reserved.

Redistribution and use in source and binary forms, with or without modification,
are permitted provided that the following conditions are met:

· Redistributions of source code must retain the above copyright notice, this
list of conditions and the following disclaimer.

· Redistributions in binary form must reproduce the above copyright notice, this
list of conditions and the following disclaimer in the documentation and/or
other materials provided with the distribution.

· Neither the name of the copyright holder nor the names of its contributors may
be used to endorse or promote products derived from this software without
specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND
ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT OWNER OR CONTRIBUTORS BE LIABLE FOR
ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON
ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.

*/

//#define USE_ASYNC

using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.IO;
using System.Data;
using System.Diagnostics;
using System.Windows.Media;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Threading;
using System.Windows.Threading;
using System.Windows;
using CNC.GCode;
using System.Collections.Concurrent;
using System.Threading.Tasks;

namespace CNC.Core
{
    public delegate void GCodePushHandler(string gcode, Action action);

    public class GrblConstants
    {
        public const byte
            CMD_EXIT = 0x03, // ctrl-C
            CMD_RESET = 0x18, // ctrl-X
            CMD_STOP = 0x19, // ctrl-Y
            CMD_STATUS_REPORT = 0x80,
            CMD_CYCLE_START = 0x81,
            CMD_FEED_HOLD = 0x82,
            CMD_GCODE_REPORT = 0x83,
            CMD_SAFETY_DOOR = 0x84,
            CMD_JOG_CANCEL = 0x85,
            CMD_STATUS_REPORT_ALL = 0x87,
            CMD_OPTIONAL_STOP_TOGGLE = 0x88,
            CMD_SINGLE_BLOCK_TOGGLE = 0x89,
            CMD_OVERRIDE_FAN0_TOGGLE = 0x8A,
            CMD_MPG_MODE_TOGGLE = 0x8B,
            CMD_AUTO_REPORTING_TOGGLE = 0x8C,
            CMD_FEED_OVR_RESET = 0x90,
            CMD_FEED_OVR_COARSE_PLUS = 0x91,
            CMD_FEED_OVR_COARSE_MINUS = 0x92,
            CMD_FEED_OVR_FINE_PLUS = 0x93,
            CMD_FEED_OVR_FINE_MINUS = 0x94,
            CMD_RAPID_OVR_RESET = 0x95,
            CMD_RAPID_OVR_MEDIUM = 0x96,
            CMD_RAPID_OVR_LOW = 0x97,
            CMD_SPINDLE_OVR_RESET = 0x99,
            CMD_SPINDLE_OVR_COARSE_PLUS = 0x9A,
            CMD_SPINDLE_OVR_COARSE_MINUS = 0x9B,
            CMD_SPINDLE_OVR_FINE_PLUS = 0x9C,
            CMD_SPINDLE_OVR_FINE_MINUS = 0x9D,
            CMD_SPINDLE_OVR_STOP = 0x9E,
            CMD_COOLANT_FLOOD_OVR_TOGGLE = 0xA0,
            CMD_COOLANT_MIST_OVR_TOGGLE = 0xA1,
            CMD_PID_REPORT = 0xA2,
            CMD_TOOL_ACK = 0xA3,
            CMD_PROBE_CONNECTED_TOGGLE = 0xA4;

        public const string
            CMD_STATUS_REPORT_LEGACY = "?",
            CMD_CYCLE_START_LEGACY = "~",
            CMD_FEED_HOLD_LEGACY = "!",
            CMD_UNLOCK = "$X",
            CMD_HOMING = "$H",
            CMD_CHECK = "$C",
            CMD_GETSETTINGS = "$$",
            CMD_GETSETTINGS_ALL = "$+",
            CMD_GETPARSERSTATE = "$G",
            CMD_GETINFO = "$I",
            CMD_GETINFO_EXTENDED = "$I+",
            CMD_GETNGCPARAMETERS = "$#",
            CMD_GETSTARTUPLINES = "$N",
            CMD_GETSETTINGSDETAILS = "$ES",
            CMD_GETSETTINGSGROUPS = "$EG",
            CMD_GETALARMCODES = "$EA",
            CMD_GETERRORCODES = "$EE",
            CMD_GETSPINDLES = "$SPINDLESH",
            CMD_PROGRAM_DEMARCATION = "%",
            CMD_SDCARD_MOUNT = "$FM",
            CMD_SDCARD_DIR = "$F",
            CMD_SDCARD_DIR_ALL = "$F+",
            CMD_SDCARD_REWIND = "$FR",
            CMD_SDCARD_RUN = "$F=",
            CMD_SDCARD_UNLINK = "$FD=",
            CMD_SDCARD_DUMP = "$F<=",
            CMD_FS_PWD = "$PWD",
            AXISLETTERS = "XYZABCUVW",
            FORMAT_METRIC = "###0.000",
            FORMAT_IMPERIAL = "##0.0000",
            NO_TOOL = "None",
            THCSIGNALS = "AERTOVHDUBF"; // Keep in sync with THCSignals enum below!!

        public const int
            X_AXIS = 0,
            Y_AXIS = 1,
            Z_AXIS = 2,
            A_AXIS = 3,
            B_AXIS = 4,
            C_AXIS = 5,
            U_AXIS = 6,
            V_AXIS = 7,
            W_AXIS = 8;
    }

    public enum CameraMoveMode
    {
        XAxisFirst = 1,
        YAxisFirst = 2,
        BothAxes = 3
    }

    public enum GrblStates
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

    public enum GrblMode
    {
        Normal = 0,
        Laser,
        Lathe
    }

    public enum GrblEncoderMode
    {
        Unknown = 0,
        FeedRate = 1,
        RapidRate = 2,
        SpindleRPM = 3
    }

    public enum GrblSetting
    {
        PulseMicroseconds = 0,
        StepperIdleLockTime = 1,
        StepInvertMask = 2,
        DirInvertMask = 3,
        InvertStepperEnable = 4,
        LimitPinsInvertMask = 5,
        InvertProbePin = 6,
        StatusReportMask = 10,
        JunctionDeviation = 11,
        ArcTolerance = 12,
        ReportInches = 13,
        SoftLimitsEnable = 20,
        HardLimitsEnable = 21,
        HomingEnable = 22,
        HomingDirMask = 23,
        HomingFeedRate = 24,
        HomingSeekRate = 25,
        HomingDebounceDelay = 26,
        HomingPulloff = 27,
        G73Retract = 28,
        PulseDelayMicroseconds = 29,
        RpmMax = 30,
        RpmMin = 31,
        Mode = 32, // enum GrblMode
        PWMFreq = 33,
        PWMOffValue = 34,
        PWMMinValue = 35,
        PWMMaxValue = 36,
        TravelResolutionBase = 100,
        MaxFeedRateBase = 110,
        AccelerationBase = 120,
        MaxTravelBase = 130,
        MotorCurrentBase = 140,
    }

    public enum grblHALSetting
    {
        PulseMicroseconds = 0,
        StepperIdleLockTime = 1,
        StepInvertMask = 2,
        DirInvertMask = 3,
        InvertStepperEnable = 4,
        LimitPinsInvertMask = 5,
        InvertProbePin = 6,
        StatusReportMask = 10,
        JunctionDeviation = 11,
        ArcTolerance = 12,
        ReportInches = 13,
        ControlInvertMask = 14, // Note: Used for detecting GrblHAL firmware
        CoolantInvertMask = 15,
        SpindleInvertMask = 16,
        ControlPullUpDisableMask = 17,
        LimitPullUpDisableMask = 18,
        ProbePullUpDisable = 19,
        SoftLimitsEnable = 20,
        HardLimitsEnable = 21,
        HomingEnable = 22,
        HomingDirMask = 23,
        HomingFeedRate = 24,
        HomingSeekRate = 25,
        HomingDebounceDelay = 26,
        HomingPulloff = 27,
        G73Retract = 28,
        PulseDelayMicroseconds = 29,
        RpmMax = 30,
        RpmMin = 31,
        Mode = 32, // enum GrblMode
        PWMFreq = 33,
        PWMOffValue = 34,
        PWMMinValue = 35,
        PWMMaxValue = 36,
        StepperDeenergizeMask = 37,
        SpindlePPR = 38,
        EnableLegacyRTCommands = 39,
        SoftLimitJogging = 40,
        HomingLocateCycles = 43,
        HomingCycle_1 = 44,
        HomingCycle_2 = 45,
        HomingCycle_3 = 46,
        HomingCycle_4 = 47,
        HomingCycle_5 = 48,
        HomingCycle_6 = 49,
        JogStepSpeed = 50,
        JogSlowSpeed = 51,
        JogFastSpeed = 52,
        JogStepDistance = 53,
        JogSlowDistance = 54,
        JogFastDistance = 55,
        // Per axis settings
        TravelResolutionBase = 100,
        MaxFeedRateBase = 110,
        AccelerationBase = 120,
        MaxTravelBase = 130,
        MotorCurrentBase = 140,
        MicroStepsBase = 150,
        StallGuardBase = 200,
        // End per axis settings
        FtpPort0 = 308,
        FtpPort1 = 318,
        FtpPort2 = 328,
        ToolChangeMode = 341,
        UnlockAfterEStop = 484
    }

    public enum StreamingState
    {
        NoFile = 0,
        Idle,
        Send,
        SendMDI,
        Home,
        Halted,
        FeedHold,
        ToolChange,
        Start,
        Stop,
        Paused,
        JobFinished,
        Reset,
        AwaitResetAck,
        Disabled,
        Error
    }

    public enum HomedState
    {
        Unknown = 0,
        NotHomed,
        Homed
    }

    public enum SDState
    {
        Unmounted = 0,
        Mounted = 1,
        Undetected = 2,
        Detected = 3
    }

    [Flags]
    public enum Signals : int // Keep in sync with GrblInfo.SignalLetters constant below
    {
        Off = 0,
        LimitX = 1 << 0,
        LimitY = 1 << 1,
        LimitZ = 1 << 2,
        LimitA = 1 << 3,
        LimitB = 1 << 4,
        LimitC = 1 << 5,
        LimitU = 1 << 6,
        LimitV = 1 << 7,
        LimitW = 1 << 8,
        EStop = 1 << 9,
        Probe  = 1 << 10,
        Reset = 1 << 11,
        SafetyDoor = 1 << 12,
        Hold = 1 << 13,
        CycleStart = 1 << 14,
        BlockDelete = 1 << 15,
        OptionalStop = 1 << 16,
        ProbeDisconnected = 1 << 17,
        MotorWarning = 1 << 18,
        MotorFault = 1 << 19
    }

    [Flags]
    public enum THCSignals : int
    {
        Off = 0,
        ArcOk = 1 << 0,
        THCEnabled = 1 << 1,
        THCActive = 1 << 2,
        TorchOn = 1 << 3,
        OhmicProbe = 1 << 4,
        VelocityLock = 1 << 5,
        VoidLock = 1 << 6,
        Down = 1 << 7,
        Up = 1 << 8,
        Breakaway = 1 << 9,
        FloatSwitch = 1 << 10
    }

    [Flags]
    public enum Probes : int
    {
        None = 0,
        Standard = 1 << 0,
        Toolsetter = 1 << 1,
        Probe2 = 1 << 2
    }

    public struct GrblState
    {
        public GrblStates State;
        public int Substate;
        public int LastAlarm;
        public int Error;
        public Color Color;
        public bool MPG;
    }

    public class Resources
    {
        public static string Path { get; set; }
        public static string Locale { get; set; }
        public static string IniName { get; set; }
        public static string IniFile { get { return (System.IO.Path.IsPathRooted(IniName) ? "" : ConfigPath) + IniName; } }
        public static string DebugFile { get; set; } = string.Empty;
        public static string ConfigPath { get; set; }
        public static bool IsLegacyController { get; set; } = false; // Set true if controller is legacy v1.1

        static Resources()
        {
            ConfigPath = Path = @"./";
            Locale = "ko-KR";
            IniName = "App.config";
        }
    }

    public static class Grbl
    {
        public static void Reset()
        {
            Comms.com.WriteByte((byte)GrblConstants.CMD_RESET);
            System.Threading.Thread.Sleep(20);
            //grblState.State = GrblStates.Unknown;
            //grblState.Substate = 0;
        }

        public static GrblViewModel GrblViewModel { get; set; } = null;

        //       public static GrblInfo Info { get; private set; };

        public static bool WaitForResponse(string command)
        {
            bool? res = null;
            CancellationToken cancellationToken = new CancellationToken();

            if (GrblViewModel == null)
                return false;

            if (GrblViewModel.ResponseLogVerbose)
                GrblViewModel.ResponseLog.Add(command);

            var t = new Thread(() =>
            {
                res = WaitFor.AckResponse<string>(
                cancellationToken,
                null,
                a => GrblViewModel.OnResponseReceived += a,
                a => GrblViewModel.OnResponseReceived -= a,
                5000, () => GrblViewModel.ExecuteCommand(command));
            }); t.Start();

            while (res == null)
                EventUtils.DoEvents();

            return res == true;
        }

        public static bool WaitForIdle(string command)
        {
            bool? res = null;
            CancellationToken cancellationToken = new CancellationToken();

            if (GrblViewModel == null)
                return false;

            if (GrblViewModel.ResponseLogVerbose)
                GrblViewModel.ResponseLog.Add(command);

            new Thread(() =>
            {
                res = WaitFor.AckResponse<string>(
                cancellationToken,
                null,
                a => GrblViewModel.OnResponseReceived += a,
                a => GrblViewModel.OnResponseReceived -= a,
                1000, () => GrblViewModel.ExecuteCommand(command));
            }).Start();

            while (res == null)
                EventUtils.DoEvents();

            if (res == true)
                res = null;

            while (res == null)
            {
                new Thread(() =>
                {
                    res = WaitFor.SingleEvent<string>(
                    cancellationToken,
                    null,
                    a => GrblViewModel.OnResponseReceived += a,
                    a => GrblViewModel.OnResponseReceived -= a,
                    5000);
                }).Start();

                while (res == null)
                    EventUtils.DoEvents();

                if (GrblViewModel.GrblState.State != GrblStates.Idle)
                    res = null;
            }

            return res == true;
        }

        public static bool WaitForWcoUpdate()
        {
            bool? res = null;
            CancellationToken cancellationToken = new CancellationToken();

            if (GrblViewModel == null)
                return false;

            // Wait for WCO update to get current work offsets

            if (GrblViewModel.Poller.IsEnabled)
            {
                new Thread(() =>
                {
                    res = WaitFor.SingleEvent<string>(
                    cancellationToken,
                    null,
                    a => GrblViewModel.OnWCOUpdated += a,
                    a => GrblViewModel.OnWCOUpdated -= a,
                    5000);
                }).Start();
            }

            while (res == null)
                EventUtils.DoEvents();

            return res == true;
        }

        public static bool SendRealtimeCommand (string command)
        {
            bool ok = true;
            byte cmd = 0;

            switch(command.ToLower())
            {
                case "{park}":
                case "{safetydoor}":
                    cmd = GrblConstants.CMD_SAFETY_DOOR;
                    break;

                case "{optionalstop}":
                    cmd = GrblConstants.CMD_OPTIONAL_STOP_TOGGLE;
                    break;

                case "{singleblock}":
                    cmd = GrblConstants.CMD_SINGLE_BLOCK_TOGGLE;
                    break;

                case "{probeconnected}":
                    cmd = GrblConstants.CMD_PROBE_CONNECTED_TOGGLE;
                    break;

                default:
                    ok = false;
                    break;
            }

            if(ok)
                Comms.com.WriteByte(cmd);

            return ok;
        }
    }

    public class CoordinateValues<T> : ViewModelBase
    {
        private bool _suspend = false;
        private T[] arr = new T[9];

        public int Length { get { return 9; } }
        public bool SuspendNotifications
        {
            get { return _suspend; }
            set
            {
                if(!(_suspend = value))
                {
                    //for(int i = 0; i < Length; i++)
                    //  //  if(!double.IsNaN((double)arr[i]))
                    //        OnPropertyChanged(GrblInfo.AxisLetters.Substring(i, 1));
                }
            }
        }

        public T[] Array { get { return arr; } }

        public T this[int i]
        {
            get { return arr[i]; }
            set
            {
                if(!value.Equals(arr[i]))
                {
                    arr[i] = value;
                    if(!_suspend)
                        OnPropertyChanged(GrblConstants.AXISLETTERS.Substring(i, 1));
                }
            }
        }
    }

    public class Axis
    {
        public Axis(int index, string letter)
        {
            Index = index;
            Letter = letter;
        }

        public int Index { get; private set; }
        public string Letter { get; private set; }
    }

    public class AxisLetter : ViewModelBase
    {
        public AxisLetter()
        {
            Values.PropertyChanged += Values_PropertyChanged;

            Remap(GrblInfo.AxisLetters);
        }

        private void Values_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            OnPropertyChanged(e.PropertyName);
        }

        public void Remap(string map)
        {
            int i;
            for (i = 0; i < map.Length; i++)
                Values[i] = map.Substring(i, 1);

            for(; i < Values.Length; i++)
                Values[i] = "-";
        }

        public string All
        {
            get
            {
                string all = string.Empty;
                for (int i = 0; i < Values.Length; i++)
                    all += Values[i];

                return all;
            }
        }

        public CoordinateValues<string> Values { get; private set; } = new CoordinateValues<string>();
        public string X { get { return Values[0]; } set { Values[0] = value; } }
        public string Y { get { return Values[1]; } set { Values[1] = value; } }
        public string Z { get { return Values[2]; } set { Values[2] = value; } }
        public string A { get { return Values[3]; } set { Values[3] = value; } }
        public string B { get { return Values[4]; } set { Values[4] = value; } }
        public string C { get { return Values[5]; } set { Values[5] = value; } }
        public string U { get { return Values[6]; } set { Values[6] = value; } }
        public string V { get { return Values[7]; } set { Values[7] = value; } }
        public string W { get { return Values[8]; } set { Values[8] = value; } }
    }

    public class Position : ViewModelBase
    {
        public Position()
        {
            init();
        }

        public Position(string values)
        {
            init();
            Parse(values);
        }

        public Position(double x, double y, double z)
        {
            init();
            X = x;
            Y = y;
            Z = z;
        }

        public Position(Position pos)
        {
            init();
            for (var i = 0; i < Values.Length; i++)
                Values[i] = pos.Values[i];
        }

        public Position(Position pos, double scaleFactor)
        {
            init();
            foreach (int i in GrblInfo.AxisFlags.ToIndices())
                Values[i] = pos.Values[i] * scaleFactor;

            if (double.IsNaN(Y))
                Y = pos.Y;
        }

        private void init()
        {
            for (var i = 0; i < Values.Length; i++)
                Values[i] = double.NaN;

            Name = GetType().Name;
            Values.PropertyChanged += Values_PropertyChanged;
        }

        public void Clear()
        {
            bool changed = false;

            for (var i = 0; i < Values.Length; i++)
            {
                changed |= !Values[i].Equals(double.NaN);
                Values[i] = double.NaN;
            }

            if (changed && !Values.SuspendNotifications)
                OnPropertyChanged(nameof(Position));
        }

        public void Zero()
        {
            bool changed = false;

            for (var i = 0; i < Values.Length; i++)
            {
                changed |= !Values[i].Equals(0d);
                Values[i] = 0d;
            }

            if (changed && !Values.SuspendNotifications)
                OnPropertyChanged(nameof(Position));
        }

        public static Position operator +(Position b, Position c)
        {
            Position a = new Position();

            for (var i = 0; i < a.Values.Length; i++)
                a.Values[i] = b.Values[i] + c.Values[i];

            return a;
        }

        public static Position operator -(Position b, Position c)
        {
            Position a = new Position();

            for (var i = 0; i < a.Values.Length; i++)
                a.Values[i] = b.Values[i] - c.Values[i];

            return a;
        }

        public void Add (Position pos)
        {
            foreach(int i in GrblInfo.AxisFlags.ToIndices())
                Values[i] += pos.Values[i];

            if (!Values.SuspendNotifications)
                OnPropertyChanged(nameof(Position));
        }

        public void Subtract(Position pos)
        {
            foreach (int i in GrblInfo.AxisFlags.ToIndices())
                Values[i] -= pos.Values[i];

            if (!Values.SuspendNotifications)
                OnPropertyChanged(nameof(Position));
        }

        public void Set(Position pos)
        {
            foreach (int i in GrblInfo.AxisFlags.ToIndices())
            {
                if (!Values[i].Equals(pos.Values[i]))
                    Values[i] = pos.Values[i];
            }

            if (!Values.SuspendNotifications)
                OnPropertyChanged(nameof(Position));
        }

        public void Scale(double factor)
        {
            foreach (int i in GrblInfo.AxisFlags.ToIndices())
                Values[i] *= factor;

            if (factor != 1d && !Values.SuspendNotifications)
                OnPropertyChanged(nameof(Position));
        }

        public bool IsSet(AxisFlags axisflags)
        {
            bool ok = true;

            foreach (int i in axisflags.ToIndices())
                ok = ok && !double.IsNaN(Values[i]);

            return ok;
        }

        public bool Equals(Position pos)
        {
            bool equal = true;

            foreach (int i in GrblInfo.AxisFlags.ToIndices())
            {
                if (!(equal = Values[i].Equals(pos.Values[i])))
                    break;
            }

            return equal;
        }

        public string Name { get; internal set; }

        public bool SuspendNotifications
        {
            get { return Values.SuspendNotifications; }
            set { Values.SuspendNotifications = value; }
        }

        private void Values_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            OnPropertyChanged(e.PropertyName);
        }

        public bool Parse(string values)
        {
            bool changed = false, ok = false;

            try
            {
                double[] position = dbl.ParseList(values.Split(':')[0]);

                for (var i = 0; i < position.Length; i++)
                {
                    if (double.IsNaN(Values[i]) ? !double.IsNaN(position[i]) : Values[i] != position[i])
                    {
                        Values[i] = position[i];
                        changed = true;
                    }
                }

                if (changed && !Values.SuspendNotifications)
                    OnPropertyChanged("Position");

                ok = true;
            }
            catch { }

            return ok;
        }

        public string ToString(AxisFlags axisflags, int precision = 3)
        {
            string parameters = string.Empty;

            foreach (int i in axisflags.ToIndices())
                parameters += GrblInfo.AxisIndexToLetter(i) + (Math.Round(Values[i], precision).ToInvariantString());

            return parameters;
        }
        public string ToString(AxisFlags axisflags, Direction direction, int precision = 3)
        {
            string parameters = string.Empty;

            foreach (int i in axisflags.ToIndices())
                parameters += GrblInfo.AxisIndexToLetter(i) + (Math.Round(direction == Direction.Negative ? -Values[i] : Values[i], precision).ToInvariantString());

            return parameters;
        }
        public string ToString(AxisFlags axisflags, AxisFlags toNegative, int precision = 3)
        {
            string parameters = string.Empty;

            foreach (int i in axisflags.ToIndices())
                parameters += GrblInfo.AxisIndexToLetter(i) + (Math.Round(toNegative.HasFlag(GCodeParser.AxisFlag[i]) ? -Values[i] : Values[i], precision).ToInvariantString());

            return parameters;
        }

        public CoordinateValues<double> Values { get; private set; } = new CoordinateValues<double>();
        public double X { get { return Values[0]; } set { Values[0] = value; } }
        public double Y { get { return Values[1]; } set { Values[1] = value; } }
        public double Z { get { return Values[2]; } set { Values[2] = value; } }
        public double A { get { return Values[3]; } set { Values[3] = value; } }
        public double B { get { return Values[4]; } set { Values[4] = value; } }
        public double C { get { return Values[5]; } set { Values[5] = value; } }
        public double U { get { return Values[6]; } set { Values[6] = value; } }
        public double V { get { return Values[7]; } set { Values[7] = value; } }
        public double W { get { return Values[8]; } set { Values[8] = value; } }
    }

    public class CoordinateSystem : Position
    {
        string _code = string.Empty;

        public CoordinateSystem() : base()
        { }

        public CoordinateSystem(string code, string data) : base(data)
        {
            Code = code;

            if (code.StartsWith("G5"))
            {
                double id = Math.Round(double.Parse(code.Substring(2), CultureInfo.InvariantCulture) - 3.0d, 1);

                Id = (int)Math.Floor(id) + (int)Math.Round((id - Math.Floor(id)) * 10.0d, 0);

                if (data.Contains(':'))
                    Rotation = dbl.Parse(data.Split(':')[1]);
            }
        }

        public int Id { get; private set; }
        public double Rotation { get; set; }

        public string Code { get { return _code; } set { _code = value; OnPropertyChanged(); } }
    }

    public class Probe
    {
        public Probe(int id, string name)
        {
            Id = id;
            Name = name;
        }

        public int Id { get; private set; }
        public string Name { get; private set; }
    }

    public class Tool : Position
    {
        private int _id;

        public Tool(string code) : base()
        {
            Code = code;
            Name = string.Empty;
            if (!int.TryParse(code, out _id))
                _id = -1;
        }

        public Tool(string code, string offsets, string name) : base(offsets)
        {
            Code = code;
            Name = name;
            if (!int.TryParse(code, out _id))
                _id = -1;
        }

        public int Id { get { return _id; } }

        public string Code { get; private set; }

        double _r;

        public double R { get { return R; } set { _r = value; OnPropertyChanged(); } }

        public new string ToString(AxisFlags axisflags, int precision = 3)
        {
            return "P" + Code + base.ToString(axisflags, precision);
        }
    }

    public static class GrblCommand
    {
        public static string Mist { get; set; } = ((char)GrblConstants.CMD_COOLANT_MIST_OVR_TOGGLE).ToString();
        public static string Flood { get; set; } = ((char)GrblConstants.CMD_COOLANT_FLOOD_OVR_TOGGLE).ToString();
        public static string Fan { get; set; } = ((char)GrblConstants.CMD_OVERRIDE_FAN0_TOGGLE).ToString();
        public static string SpindleChange { get; set; } = "M104Q{0}";
        public static string ToolChange { get; set; } = "T{0}";
        public static string ProbeSelect { get; set; } = "G65P5Q{0}";
    }

    public static class GrblAuxIO
    {
        public static int DigitalInputs { get; internal set; }
        public static int DigitalOutputs { get; internal set; }
        public static int AnalogInputs { get; internal set; }
        public static int AnalogOutputs { get; internal set; }

        public static bool IsEnabled { get { return DigitalInputs + DigitalOutputs + AnalogInputs + AnalogOutputs > 0; } }

        internal static void ParseConfig (string config)
        {
            var values = config.Split(':')[1].TrimEnd(']').Split(',');
            if(values.Length == 4)
            {
                DigitalInputs = int.Parse(values[0]);
                DigitalOutputs = int.Parse(values[1]);
                AnalogInputs = int.Parse(values[2]);
                AnalogOutputs = int.Parse(values[3]);
            }
        }
    }

    public static class GrblInfo
    {
        #region Attributes

        private static Dispatcher dispatcher;
        private static bool _probeProtect = false, _latheUVWMode = false;
        private static int _numAxes;
        private static string _axisLetters = GrblConstants.AXISLETTERS;

        private static Action<string> dataReceived;

        static GrblInfo()
        {
            NumAxes = 3;
            Probes.Add(new Probe(0, LibStrings.FindResource("ProbePrimary")));
        }

        public static string AxisLetters
        {
            get { return _axisLetters; }
            private set
            {
                _axisLetters = value;
            }
        }
        public static string SignalLetters { get; private set; } = "XYZABCUVWEPRDHSLTOMF"; // Keep in sync with Signals enum above!!
        public static string PositionFormatString { get; private set; } = string.Empty;
        public static string Version { get; private set; } = string.Empty;
        public static int Build { get; private set; } = 0;
        public static bool IsGrblHAL { get; internal set; }
        public static string Firmware { get; internal set; } = "Grbl";
        public static bool ExtendedProtocol { get; internal set; }
        public static string Identity { get; private set; } = string.Empty;
        public static string Options { get; private set; } = string.Empty;
        public static string NewOptions { get; private set; } = string.Empty;
        public static string TrinamicDrivers { get; private set; } = string.Empty;
        public static int SerialBufferSize { get; private set; } = 128;
        public static int PlanBufferSize { get; private set; } = 16;
        public static bool ReportProbeResult { get; internal set; } = false;
        public static bool ForceSetOrigin { get; private set; } = false;
        public static bool ExpressionsSupported { get; private set; } = false;
        public static int NumAxes
        {
            get { return _numAxes; }
            private set
            {
                _numAxes = LatheModeEnabled ? Math.Max(value, 3) : value;
                int flags = 0;
                PositionFormatString = string.Empty;
                for (int i = 0; i < _numAxes; i++)
                {
                    flags = (flags << 1) | 0x01;
                 // flags |= (int)AxisIndexToFlag(GrblConstants.AXISLETTERS.IndexOf(AxisLetters[i]));
                    if (!LatheModeEnabled || i != 1)
                        PositionFormatString += AxisIndexToLetter(i) + ": {" + i.ToString() + "}  ";
                }
                if (LatheModeEnabled && _numAxes == 3)
                {
                    flags &= ~0x02;
                    _numAxes--;
                }
                PositionFormatString = PositionFormatString.TrimEnd(' ');
                AxisFlags = (AxisFlags)flags;
            }
        }
        public static Position TravelResolution { get; private set; } = new Position();
        public static Position MaxTravel { get; private set; } = new Position();
        public static Signals OptionalSignals { get; private set; } = Signals.Off;
        public static AxisFlags AxisFlags { get; private set; } = AxisFlags.None;
        public static int NumTools { get; private set; } = 0;
        public static int NumFans { get; private set; } = 0;
        public static bool HasATC { get; private set; }
        public static bool HasEnums { get; private set; }
        public static bool HasSettingDescriptions { get; private set; }
        public static bool HasSimpleProbeProtect { get { return _probeProtect & IsGrblHAL && Build >= 20200924; } internal set { _probeProtect = value; } }
        public static bool ManualToolChange { get; private set; }
        public static bool UseLinenumbers { get; internal set; }
        public static bool HasFS { get; private set; }
        public static bool HasSDCard { get; private set; }
        public static string UploadProtocol { get; private set; } = string.Empty;
        public static string IpAddress { get; private set; } = string.Empty;
        public static bool HasPIDLog { get; private set; }
        public static bool HasProbe { get { return Probes.Count != 0; } }
        public static bool HasRTC { get; private set; } = false;
        public static bool HasVariableSpindle { get; private set; } = false;
        public static bool HasReversableSpindle { get; private set; } = true;
        public static bool HomingEnabled { get; internal set; } = false;
        public static AxisFlags HomingDirection { get; internal set; } = AxisFlags.None;
        public static bool UseLegacyRTCommands { get; internal set; } = true;
        public static bool MPGMode { get; set; }
        public static bool HasFirmwareJog { get; internal set; } = false;
        public static bool LightBurnCluster { get; internal set; } = false;
        public static bool LatheModeEnabled
        {
            get { return GrblParserState.LatheMode != LatheMode.Disabled; }
            set
            {
                if (value && GrblParserState.LatheMode == LatheMode.Disabled)
                {
                    GrblParserState.LatheMode = LatheMode.Radius;
                }
            }
        }
        public static bool LatheUVWModeEnabled
        {
            get { return _latheUVWMode && GrblParserState.LatheMode != LatheMode.Disabled; }
            set
            {
                if ((_latheUVWMode = value))
                    AxisLetters = AxisLetters.Substring(0, 6) + (_numAxes == 2 ? "U-W" : "UVW");
                else
                    AxisLetters = AxisLetters.Substring(0, 6) + "---";
            }
        }
        public static bool THCMode { get; internal set; } = false;
        public static ObservableCollection<string> SystemInfo { get; private set; } = new ObservableCollection<string>();
        public static ObservableCollection<Axis> Axes { get; private set; } = new ObservableCollection<Axis>();
        public static ObservableCollection<Probe> Probes { get; private set; } = new ObservableCollection<Probe>();

        public static bool IsLoaded { get; private set; }

        #endregion

        public static string AxisIndexToLetter(int index)
        {
            return AxisLetters.Substring(index, 1);
        }

        public static int AxisLetterToIndex(string letter)
        {
            return AxisLetters.IndexOf(letter);
        }

        public static int AxisLetterToIndex(char letter)
        {
            return AxisLetters.IndexOf(letter);
        }

        public static AxisFlags AxisIndexToFlag(int index)
        {
            return (AxisFlags)(1 << index);
        }

        public static AxisFlags AxisLetterToFlag(string letter)
        {
            return (AxisFlags)(1 << AxisLetters.IndexOf(letter));
        }

        public static AxisFlags AxisLetterToFlag(char letter)
        {
            return (AxisFlags)(1 << AxisLetters.IndexOf(letter));
//          return (AxisFlags)(1 << GrblConstants.AXISLETTERS.IndexOf(letter));
        }

        public static bool Get(GrblViewModel model)
        {
            bool? res = null;
            bool getExtended = !Resources.IsLegacyController && ExtendedProtocol; // && Build >= 20201109;
            CancellationToken cancellationToken = new CancellationToken();

            PollGrbl.Suspend();
            SystemInfo.Clear();

            model.Silent = true;
            Firmware = model.Firmware;
            dispatcher = Dispatcher.CurrentDispatcher;
            dataReceived += Process;

            new Thread(() =>
            {
                res = WaitFor.AckResponse<string>(
                    cancellationToken,
                    response => dataReceived(response),
                    a => model.OnResponseReceived += a,
                    a => model.OnResponseReceived -= a,
                    1000, () => Comms.com.WriteCommand(getExtended ? GrblConstants.CMD_GETINFO_EXTENDED : GrblConstants.CMD_GETINFO));
            }).Start();

            while (res == null)
                EventUtils.DoEvents();

            model.Silent = false;
            dataReceived -= Process;

            PollGrbl.Resume();

            model.NumAxes = NumAxes;
            model.AxisEnabledFlags = AxisFlags;
            model.LatheModeEnabled = LatheModeEnabled;
            model.OptionalSignals.Value = OptionalSignals;
            IsLoaded = res == true;

            if (IsGrblHAL) // For now...
                Firmware = "grblHAL";

            model.Firmware = Firmware;
            model.HasFans = NumFans > 0;
            model.Probe = model.Probe;
            model.MultiProbe = Probes.Count > 1;

            Axes.Clear();
            for (int i = 0; i < _numAxes; i++)
            {
                Axes.Add(new Axis(i, AxisIndexToLetter(_numAxes == 2 && i == 1 ? 2 : i)));
            }

            if (!Resources.IsLegacyController)
                IsGrblHAL = IsGrblHAL || Firmware == "grblHAL";

            return res == true;
        }

        internal static void OnSettingsLoaded(GrblViewModel model)
        {
            model.IsMetric = GrblSettings.GetInteger(GrblSetting.ReportInches) != 1;
            model.Keyboard.IsContinuousJoggingEnabled = IsGrblHAL;
            model.Keyboard.SoftLimits = GrblSettings.GetInteger(GrblSetting.SoftLimitsEnable) == 1;
            model.Keyboard.LimitSwitchesClearance = GrblSettings.GetDouble(GrblSetting.HomingPulloff);
            model.GrblState = model.GrblState; // Temporary hack to enable the Home button when homing is enabled

            HomingDirection = (AxisFlags)GrblSettings.GetInteger(GrblSetting.HomingDirMask);

            if (AxisFlags == AxisFlags.None)
            {
                int i = 0;
                double stepsmm;
                do
                {
                    stepsmm = GrblSettings.GetDouble(GrblSetting.TravelResolutionBase + i);
                    TravelResolution.Values[i++] = 1d / stepsmm;
                    MaxTravel.Values[i++] = GrblSettings.GetDouble(GrblSetting.MaxTravelBase + i); ;
                } while (!double.IsNaN(stepsmm) && i < TravelResolution.Values.Length);
            }
            else foreach (int i in AxisFlags.ToIndices())
                {
                    TravelResolution.Values[i] = 1d / GrblSettings.GetDouble(GrblSetting.TravelResolutionBase + i);
                    MaxTravel.Values[i] = GrblSettings.GetDouble(GrblSetting.MaxTravelBase + i);
                }

            if (HasFirmwareJog)
            {
                double val;
                if (!(val = GrblSettings.GetDouble(grblHALSetting.JogStepDistance)).Equals(double.NaN))
                    model.Keyboard.JogStepDistance = val;
                if (!(val = GrblSettings.GetDouble(grblHALSetting.JogSlowDistance)).Equals(double.NaN))
                    model.Keyboard.JogDistances[(int)KeypressHandler.JogMode.Slow] = val;
                if (!(val = GrblSettings.GetDouble(grblHALSetting.JogFastDistance)).Equals(double.NaN))
                    model.Keyboard.JogDistances[(int)KeypressHandler.JogMode.Fast] = val;
                if (!(val = GrblSettings.GetDouble(grblHALSetting.JogStepSpeed)).Equals(double.NaN))
                    model.Keyboard.JogFeedrates[(int)KeypressHandler.JogMode.Step] = val;
                if (!(val = GrblSettings.GetDouble(grblHALSetting.JogSlowSpeed)).Equals(double.NaN))
                    model.Keyboard.JogFeedrates[(int)KeypressHandler.JogMode.Slow] = val;
                if (!(val = GrblSettings.GetDouble(grblHALSetting.JogFastSpeed)).Equals(double.NaN))
                    model.Keyboard.JogFeedrates[(int)KeypressHandler.JogMode.Fast] = val;
            }
        }

        public static bool Get()
        {
            return Grbl.GrblViewModel != null && Get(Grbl.GrblViewModel);
        }

        public static string Startup(GrblViewModel model)
        {
            bool? res = null;
            int retries = 10;

            PollGrbl.Suspend();
            CancellationToken cancellationToken = new CancellationToken();

            while (retries-- > 0)
            {
                res = null;

                new Thread(() =>
                {
                    res = WaitFor.SingleEvent<string>(
                    cancellationToken,
                    OnStartup,
                    a => model.OnResponseReceived += a,
                    a => model.OnResponseReceived -= a,
                    250, () => Comms.com.WriteByte(GrblConstants.CMD_STATUS_REPORT_ALL));
                }).Start();

                while (res == null)
                    EventUtils.DoEvents();

                if (Comms.com.Reply.StartsWith("<"))
                    retries = 0;
            }

            if (!ExtendedProtocol)
            {
                res = null;
                Comms.com.PurgeQueue();

                new Thread(() =>
                {
                    res = WaitFor.SingleEvent<string>(
                    cancellationToken,
                    OnLegacyStartup,
                    a => model.OnResponseReceived += a,
                    a => model.OnResponseReceived -= a,
                    1500, () => Comms.com.WriteByte((byte)GrblConstants.CMD_STATUS_REPORT_LEGACY[0]));
                }).Start();

                while (res == null)
                    EventUtils.DoEvents();
            }
            else if (!Resources.IsLegacyController)
                IsGrblHAL = model.Firmware == "grblHAL";

            PollGrbl.Resume();

            return Comms.com.Reply;
        }

        private static void DetectNumAxes(string rt_report)
        {
            var s = rt_report.Split('|');
            if (s.Length > 1)
            {
                var pos = s[1].Split(':');
                if ((pos[0] == "MPos" || pos[0] == "WPos") && NumAxes != pos[1].Split(',').Length)
                {
                    NumAxes = pos[1].Split(',').Length;
                    if (Grbl.GrblViewModel != null)
                    {
                        Grbl.GrblViewModel.NumAxes = NumAxes;
                        Grbl.GrblViewModel.AxisEnabledFlags = AxisFlags;
                        Grbl.GrblViewModel.ClearPosition();
                        Grbl.GrblViewModel.LatheModeEnabled = LatheModeEnabled;
                        Grbl.GrblViewModel.ParseStatus(rt_report);
                    }
                }
            }
        }

        private static void OnStartup(string data)
        {
            if ((ExtendedProtocol = data.StartsWith("<")))
                DetectNumAxes(data);
        }

        private static void OnLegacyStartup(string data)
        {
            if (data.StartsWith("<"))
                DetectNumAxes(data);
        }

        private static void UpdateProbes(Probes probes)
        {
            if (probes.HasFlag(Core.Probes.Standard))
            {
                if (Probes.Where(p => p.Id == 0).FirstOrDefault() == null)
                    Probes.Add(new Probe(0, LibStrings.FindResource("ProbePrimary")));
            }
            else if (Probes.Where(p => p.Id == 0).FirstOrDefault() != null)
                Probes.Remove(Probes.Where(p => p.Id == 0).FirstOrDefault());

            if (probes.HasFlag(Core.Probes.Toolsetter) && Probes.Where(p => p.Id == 1).FirstOrDefault() == null)
                Probes.Add(new Probe(1, LibStrings.FindResource("ProbeToolSetter")));

            if (probes.HasFlag(Core.Probes.Probe2) && Probes.Where(p => p.Id == 2).FirstOrDefault() == null)
                Probes.Add(new Probe(2, LibStrings.FindResource("ProbeSecondary")));
        }

        private static void Process(string data)
        {
            if (Dispatcher.CurrentDispatcher != dispatcher)
            {
                dispatcher.Invoke(dataReceived, data);
                return;
            }

            if (data.StartsWith("["))
            {
                string[] valuepair = data.Substring(1).TrimEnd(']').Split(':');

                switch (valuepair[0])
                {
                    case "VER":
                        Version = valuepair[1];
                        if (valuepair.Count() > 2)
                            Identity = valuepair[2];
                        if (Version.LastIndexOf('.') > 0)
                        {
                            int build = 0;
                            int.TryParse(Version.Substring(Version.LastIndexOf('.') + 1), out build);
                            Build = build;
                        }
                        break;

                    case "OPT":
                        Options = valuepair[1];
                        string[] s = Options.Split(',');
                        if (s[0].Contains('+'))
                            OptionalSignals |= Signals.SafetyDoor;
                        ForceSetOrigin = s[0].Contains('Z');
                        HasVariableSpindle = s[0].Contains('V');
                        HasReversableSpindle = !s[0].Contains('D');
                        if (s.Length > 1)
                            PlanBufferSize = int.Parse(s[1], CultureInfo.InvariantCulture);
                        if (s.Length > 2)
                            SerialBufferSize = int.Parse(s[2], CultureInfo.InvariantCulture);
                        if (s.Length > 3 && IsGrblHAL && NumAxes != int.Parse(s[3], CultureInfo.InvariantCulture))
                        {
                            NumAxes = int.Parse(s[3], CultureInfo.InvariantCulture);
                            if (Grbl.GrblViewModel != null)
                                Grbl.GrblViewModel.ClearPosition();
                        }
                        if (s.Length > 4)
                            NumTools = int.Parse(s[4], CultureInfo.InvariantCulture);
                        break;

                    case "AXS":
                        NumAxes = int.Parse(valuepair[1], CultureInfo.InvariantCulture);
                        AxisLetters = valuepair[2];
                        if (Grbl.GrblViewModel != null) {
                            Grbl.GrblViewModel.AxisLetter.Remap(AxisLetters);
                            AxisLetters = Grbl.GrblViewModel.AxisLetter.All;
                            SignalLetters = AxisLetters + SignalLetters.Substring(9);
                            Grbl.GrblViewModel.ClearSignals();
                            NumAxes = Grbl.GrblViewModel.NumAxes;
                        }
                        break;

                    case "NEWOPT":
                        NewOptions = valuepair[1];
                        string[] s2 = valuepair[1].Split(',');
                        foreach (string value in s2)
                        {
                            if (value.StartsWith("TMC="))
                                TrinamicDrivers = value.Substring(4);
                            else if (value.StartsWith("ATC="))
                                HasATC = true;
                            else if (value.StartsWith("PROBES="))
                            {
                                UpdateProbes((Probes)int.Parse(value.Substring(7)));
                            }
                            else switch (value)
                                {
                                    case "ENUMS":
                                        HasEnums = true;
                                        break;

                                    case "EXPR":
                                        ExpressionsSupported = true;
                                        break;

                                    case "TC":
                                        ManualToolChange = true;
                                        break;

                                    case "THC":
                                        THCMode = true;
                                        break;

                                    case "ATC":
                                        HasATC = true;
                                        break;

                                    case "RTC":
                                        HasRTC = true;
                                        break;

                                    case "ETH":
                                        break;

                                    case "HOME":
                                        HomingEnabled = true;
                                        break;

                                    case "FS":
                                        HasFS = true;
                                        break;

                                    case "SD":
                                        HasSDCard = HasFS = true;
                                        break;

                                    case "SED":
                                        HasSettingDescriptions = true;
                                        break;

                                    case "YM":
                                        if (UploadProtocol == string.Empty)
                                            UploadProtocol = "YModem";
                                        break;

                                    case "FTP":
                                        UploadProtocol = "FTP";
                                        break;

                                    case "PID":
                                        HasPIDLog = true;
                                        break;

                                    case "NOPROBE":
                                        Probes.Clear();
                                        break;

                                    case "LATHE":
                                        LatheModeEnabled = true;
                                        break;

                                    case "LATHEUVW":
                                        LatheUVWModeEnabled = true;
                                        break;

                                    case "BD":
                                        OptionalSignals |= Signals.BlockDelete;
                                        break;

                                    case "ES":
                                        OptionalSignals |= Signals.EStop;
                                        break;

                                    case "MW":
                                        OptionalSignals |= Signals.MotorWarning;
                                        break;

                                    case "OS":
                                        OptionalSignals |= Signals.OptionalStop;
                                        break;

                                    case "RT+":
                                    case "RT-":
                                        UseLegacyRTCommands = false;
                                        break;
                                }
                        }
                        break;

                    case "FIRMWARE":
                        Firmware = valuepair[1];
                        SystemInfo.Add(data);
                        break;

                    case "SIGNALS":
                        int signals = 0;
                        foreach (char c in valuepair[1])
                        {
                            int i = GrblInfo.SignalLetters.IndexOf(c);
                            if (i >= 0)
                                signals |= (1 << i);
                        }
                        OptionalSignals = (Signals)signals;
                        break;

                    case "CLUSTER":
                        LightBurnCluster = true;
                        SystemInfo.Add(data);
                        break;

                    default:
                        SystemInfo.Add(data);
                        if (data.StartsWith("[AUX IO:"))
                            GrblAuxIO.ParseConfig(data);
                        else if (data.StartsWith("[FANS:"))
                            NumFans = int.Parse(data.Substring(6).TrimEnd(']'));
                        else if (data.StartsWith("[IP:") || data.StartsWith("[STA IP:") || data.StartsWith("[AP IP:"))
                            IpAddress = data.Substring(data.IndexOf(':') + 1).TrimEnd(']');
                        break;
                }
            }
        }
    }

    public static class GrblParserState
    {
        private static string _tool = string.Empty;
        private static Dictionary<string, string> state = new Dictionary<string, string>();

        public static bool Get(GrblViewModel model)
        {
            if (Comms.com == null) return false;

            bool? res = null;
            CancellationToken cancellationToken = new CancellationToken();

            PollGrbl.Suspend();

            new Thread(() =>
            {
                res = WaitFor.AckResponse<string>(
                    cancellationToken,
                    response => Process(response),
                    a => model.OnResponseReceived += a,
                    a => model.OnResponseReceived -= a,
                    400, () => Comms.com.WriteCommand(GrblConstants.CMD_GETPARSERSTATE));
            }).Start();

            while (res == null)
                EventUtils.DoEvents();

            PollGrbl.Resume();

            return res == true;
        }

        public static bool Get()
        {
            return Grbl.GrblViewModel != null && Get(Grbl.GrblViewModel);
        }

        /* Vanilla grbl workaround */

        public static bool Get(bool addMissing)
        {
            if(addMissing && (addMissing = Grbl.GrblViewModel != null && Get(Grbl.GrblViewModel) && GrblWorkParameters.Get()))
            {
                if (IsActive("G43.1") == null || IsActive("G49") == null)
                {
                    var isOffset = IsPositionOffset(GrblWorkParameters.ToolLengtOffset);
                    if((isOffset ? IsActive("G43.1") : IsActive("G49")) == null)
                        state.Add(isOffset ? "G43.1" : "G49", "");
                }

                if (IsActive("G92") == null)
                {
                    var g92 = GrblWorkParameters.GetCoordinateSystem("G92");
                    if (g92 != null && IsPositionOffset(g92))
                        state.Add("G92", "");
                }
            }

            return addMissing;
        }

        private static bool IsPositionOffset(Position pos)
        {
            bool isOffset = false;

            foreach (int i in GrblInfo.AxisFlags.ToIndices())
                isOffset |= !(double.IsNaN(pos.Values[i]) || pos.Values[i] != 0d);

            return isOffset;
        }

        /* End vanilla grbl workaround */

        public static string Tool
        {
            get { return _tool; }
            set
            {
                _tool = value;
                if (GrblWorkParameters.Tools.Where(t => t.Code == _tool.ToString()).FirstOrDefault() == null)
                    GrblWorkParameters.Tools.Add(new Tool(_tool.ToString()));
            }
        }
        public static int Probe { get; set; }
        public static string WorkOffset { get; set; }
        public static bool IsLoaded { get { return state.Count > 0; } }

        public static SpindleState SpindleState { get; private set; } = SpindleState.Off;
        public static CoolantState CoolantState { get; private set; } = CoolantState.Off;
        public static MotionMode MotionMode { get; private set; } = MotionMode.G0;
        public static FeedRateMode FeedRateMode { get; private set; } = FeedRateMode.UnitsPerMin;
        public static DistanceMode DistanceMode { get; private set; } = DistanceMode.Absolute;
        public static LatheMode LatheMode { get; set; } = LatheMode.Disabled;
        public static IJKMode IJKMode { get; private set; } = IJKMode.Incremental;
        public static ToolLengthOffset ToolLengthOffset { get; private set; } = ToolLengthOffset.Cancel;
        public static Units Units { get; private set; } = Units.Metric;
        public static bool IsMetric { get { return Units == Units.Metric; } }
        public static Plane Plane { get; private set; } = Plane.XY;
        public static bool IsScalingActive { get; private set; } = false;

        public static string IsActive(string key) // returns null if not active, "" or parsed value if not
        {
            string value = null;

            state.TryGetValue(key, out value);

            return value;
        }

        public static bool Process(string data)
        {
            if (data.StartsWith("[GC:")) try
            {
                state.Clear();
                string[] s = data.Substring(4).TrimEnd(']').Split(' ');
                foreach (string val in s)
                {
                    if (val.StartsWith("G51"))
                        state.Add(val.Substring(0, 3), val.Substring(4));
                    else if (val.StartsWith("G5") && val.Length > 2 && "G54G55G56G57G58G59".Contains(val.Substring(0, 3)))
                        WorkOffset = val;
                    else if ("FST".Contains(val.Substring(0, 1)))
                    {
                        state.Add(val.Substring(0, 1), val.Substring(1));
                        if (val.Substring(0, 1) == "T")
                        {
                            _tool = val.Substring(1);

                            if (_tool == "0")
                                _tool = GrblConstants.NO_TOOL;
                        }
                    }
                    else {
                        state.Add(val, "");
                        switch (val)
                        {
                            case "G0":
                                MotionMode = MotionMode.G0;
                                break;

                            case "G1":
                                MotionMode = MotionMode.G1;
                                break;

                            case "G2":
                                MotionMode = MotionMode.G2;
                                break;

                            case "G3":
                                MotionMode = MotionMode.G3;
                                break;

                            case "G5":
                                MotionMode = MotionMode.G5;
                                break;

                            case "G7":
                                LatheMode = LatheMode.Diameter;
                                break;

                            case "G8":
                                LatheMode = LatheMode.Radius;
                                break;

                            case "G17":
                                Plane = Plane.XY;
                                break;

                            case "G18":
                                Plane = Plane.XZ;
                                break;

                            case "G19":
                                Plane = Plane.YZ;
                                break;

                            case "G20":
                                Units = Units.Imperial;
                                break;

                            case "G21":
                                Units = Units.Metric;
                                break;

                            case "G33":
                                MotionMode = MotionMode.G33;
                                break;

                            case "G38.2":
                                MotionMode = MotionMode.G38_2;
                                break;

                            case "G38.3":
                                MotionMode = MotionMode.G38_3;
                                break;

                            case "G38.4":
                                MotionMode = MotionMode.G38_4;
                                break;

                            case "G38.5":
                                MotionMode = MotionMode.G38_5;
                                break;

                            case "G43":
                                ToolLengthOffset = ToolLengthOffset.Enable;
                                break;

                            case "G43.1":
                                ToolLengthOffset = ToolLengthOffset.EnableDynamic;
                                break;

                            case "G43.2":
                                ToolLengthOffset = ToolLengthOffset.ApplyAdditional;
                                break;

                            case "G49":
                                ToolLengthOffset = ToolLengthOffset.Cancel;
                                break;

                            case "G50":
                            case "G51":
                                IsScalingActive = val == "G51";
                                break;

                            case "G73":
                                MotionMode = MotionMode.G73;
                                break;

                            case "G76":
                                MotionMode = MotionMode.G76;
                                break;

                            case "G80":
                                MotionMode = MotionMode.G80;
                                break;

                            case "G81":
                                MotionMode = MotionMode.G81;
                                break;

                            case "G82":
                                MotionMode = MotionMode.G82;
                                break;

                            case "G83":
                                MotionMode = MotionMode.G83;
                                break;

                            case "G84":
                                MotionMode = MotionMode.G84;
                                break;

                            case "G85":
                                MotionMode = MotionMode.G85;
                                break;

                            case "G86":
                                MotionMode = MotionMode.G86;
                                break;

                            case "G87":
                                MotionMode = MotionMode.G87;
                                break;

                            case "G88":
                                MotionMode = MotionMode.G88;
                                break;

                            case "G89":
                                MotionMode = MotionMode.G89;
                                break;

                            case "G90":
                                DistanceMode = DistanceMode.Absolute;
                                break;

                            case "G90.1": // not supported or reported by grbl
                                IJKMode = IJKMode.Absolute;
                                break;

                            case "G91":
                                DistanceMode = DistanceMode.Incremental;
                                break;

                            case "G91.1": // not reported by grbl, default state
                                IJKMode = IJKMode.Incremental;
                                break;

                            case "G93":
                                FeedRateMode = FeedRateMode.InverseTime;
                                break;

                            case "G94":
                                FeedRateMode = FeedRateMode.UnitsPerMin;
                                break;

                            case "G95":
                                FeedRateMode = FeedRateMode.UnitsPerRev;
                                break;

                            case "M3":
                                SpindleState = SpindleState.CW;
                                break;

                            case "M4":
                                SpindleState = SpindleState.CCW;
                                break;

                            case "M5":
                                SpindleState = SpindleState.Off;
                                break;

                            case "M7":
                                CoolantState |= CoolantState.Mist;
                                break;

                            case "M8":
                                CoolantState |= CoolantState.Flood;
                                break;

                            case "M9":
                                CoolantState = CoolantState.Off;
                                break;
                        }
                    }
                }
                return true;
            }
            catch { }
            return false;
        }
    }

    public class GrblWorkParameters
    {
        private static Dispatcher dispatcher;
        public static bool IsLoaded { get { return CoordinateSystems.Count > 0; } }
        public static LatheMode LatheMode { get; private set; }
        public static double ToolLengthOffsetReference { get; private set; } = double.NaN;
        public static ObservableCollection<CoordinateSystem> CoordinateSystems { get; private set; } = new ObservableCollection<CoordinateSystem>();
        public static ObservableCollection<Tool> Tools { get; private set; } = new ObservableCollection<Tool>();
        public static CoordinateSystem ToolLengtOffset { get; private set; } = new CoordinateSystem("TLO", "");
        public static CoordinateSystem ProbePosition { get; private set; } = new CoordinateSystem("PRB", "");
        public static bool ProbeSuccesful { get; private set; } = false;

        private static Action<string> dataReceived;

        public static CoordinateSystem GetCoordinateSystem(string gCode)
        {
            return CoordinateSystems.Where(x => x.Code == gCode).FirstOrDefault();
        }

        public static double ConvertX(LatheMode source, LatheMode target, double value)
        {
            if (source != target) switch (target)
            {
                case LatheMode.Radius:
                    value /= 2.0d;
                    break;

                case LatheMode.Diameter:
                    value *= 2.0d;
                    break;
            }

            return value;
        }

        public static bool Get(GrblViewModel model)
        {
            bool? res = null;
            CancellationToken cancellationToken = new CancellationToken();

            if (Tools.Count == 0)
                Tools.Add(new Tool(GrblConstants.NO_TOOL));

            if (!GrblParserState.IsLoaded)
                GrblParserState.Get(model);

            dispatcher = Dispatcher.CurrentDispatcher;
            dataReceived += process;
            LatheMode = GrblParserState.LatheMode;

            model.Silent = true;

            PollGrbl.Suspend();

            new Thread(() =>
            {
                res = WaitFor.AckResponse<string>(
                    cancellationToken,
                    response => dataReceived(response),
                    a => model.OnResponseReceived += a,
                    a => model.OnResponseReceived -= a,
                    400, () => Comms.com.WriteCommand(GrblConstants.CMD_GETNGCPARAMETERS));
            }).Start();

            while (res == null)
                EventUtils.DoEvents();

            PollGrbl.Resume();

            model.Silent = false;
            dataReceived -= process;

            if (Tools.Count == 1)
            {
                Tools.Add(new Tool("1"));
                Tools.Add(new Tool("2"));
                Tools.Add(new Tool("3"));
                Tools.Add(new Tool("4"));
            }

//            GrblParserState.Tool = GrblParserState.Tool;    // Add tool to Tools if not in list
            model.Tool = model.Tool;                        // Force UI update
            model.ToolOffset.Z = ToolLengtOffset.Z;

            return res == true;
        }

        public static bool Get()
        {
            return Grbl.GrblViewModel != null && Get(Grbl.GrblViewModel);
        }

        private static string extractValues(string data, out string parameters)
        {
            int sep = data.IndexOf(":");
            if (sep > 0)
            {
                parameters = data.Substring(sep + 1).TrimEnd(']');
                return data.Substring(1, sep - 1);
            }
            parameters = "";
            return "";
        }

        public static void RemoveNoTool()
        {
            Tool tool = Tools.Where(x => x.Code == GrblConstants.NO_TOOL).FirstOrDefault();
            if (tool != null)
                Tools.Remove(tool);
        }

        private static void AddOrUpdateTool(string gCode, string data)
        {
            string[] s1 = data.Split('|');
            string[] s2 = s1[1].Split(',');

            Tool tool = Tools.Where(x => x.Code == s1[0]).FirstOrDefault();
            if (tool == null)
            {
                tool = new Tool(s1[0], s1[1], s1.Length > 4 ? s1[4] : string.Empty);
                Tools.Add(tool);

            }
            else
                tool.Parse(s1[1]);

            if (s1.Length > 2)
            {
                s2 = s1[2].Split(',');
                tool.R = dbl.Parse(s2[0]);
            }
        }

        private static CoordinateSystem AddOrUpdateCS(string gCode, string data)
        {
            CoordinateSystem cs = CoordinateSystems.Where(x => x.Code == gCode).FirstOrDefault();
            if (cs == null)
                CoordinateSystems.Add(cs = new CoordinateSystem(gCode, data));
            else
                cs.Parse(data);

            return cs;
        }

        private static void process(string data)
        {
            if (Dispatcher.CurrentDispatcher != dispatcher)
            {
                dispatcher.Invoke(dataReceived, data);
                return;
            }

            if (data.StartsWith("["))
            {
                string parameters, gCode = extractValues(data, out parameters);
                switch (gCode)
                {
                    case "G28":
                    case "G30":
                    case "G54":
                    case "G55":
                    case "G56":
                    case "G57":
                    case "G58":
                    case "G59":
                    case "G59.1":
                    case "G59.2":
                    case "G59.3":
                    case "G92":
                        AddOrUpdateCS(gCode, parameters);
                        break;

                    case "T":
                        AddOrUpdateTool(gCode, parameters);
                        break;

                    case "TLO":
                        // Workaround for legacy grbl, it reports only one offset...
                        ToolLengtOffset.SuspendNotifications = true;
                        ToolLengtOffset.Z = double.NaN;
                        ToolLengtOffset.SuspendNotifications = false;
                        // End workaround   

                        ToolLengtOffset.Parse(parameters);

                        // Workaround for legacy grbl, copy X offset to Z (there is no info available for which axis...)
                        if (double.IsNaN(ToolLengtOffset.Z))
                        {
                            ToolLengtOffset.Z = ToolLengtOffset.X;
                            ToolLengtOffset.X = ToolLengtOffset.Y = 0d;
                        }
                        // End workaround

                        //AddOrUpdateCS("G43.1", parameters);
                        break;

                    case "TLR":
                        double tlr;
                        if(double.TryParse(parameters, out tlr))
                            ToolLengthOffsetReference = tlr;
                        break;

                    case "PRB":
                        {
                            var p = parameters.Split(':');
                            if (p.Length == 2) {
                                ProbePosition.Parse(p[0]);
                                ProbeSuccesful = p[1] == "1";
                            }
                        }
                        break;
                }
            }
        }

        private static List<string> Export()
        {
            bool warned = false;
            List<string> exp = new List<string>();

            if (GrblInfo.IsGrblHAL)
                exp.Add("%");

            exp.Add(";");
            exp.Add("; " + DateTime.Now.ToString("yyyy-MM-ddTHH:mm"));
            exp.Add(";");
            exp.Add("; " + GrblInfo.Firmware + (GrblInfo.Identity != string.Empty ? ":" + GrblInfo.Identity : ""));
            exp.Add("; " + GrblInfo.Version);
            exp.Add(";");

            if (GrblInfo.NumTools > 0)
            {
                exp.Add("; Tools:");
                foreach (var tool in Tools)
                {
                    if (tool.Code != "None")
                        exp.Add(string.Format("G90G10L1{0}", tool.ToString(GrblInfo.AxisFlags)));
                }
            }

            exp.Add("; Offsets:");
            foreach (var coordinateSystem in CoordinateSystems)
            {
                if (coordinateSystem.Id > 0)
                    exp.Add(string.Format("G90G10L2P{0}{1}", coordinateSystem.Id, coordinateSystem.ToString(GrblInfo.AxisFlags)));
                else
                {
                    if (!warned)
                    {
                        warned = true;
                        exp.Add(";");
                        exp.Add("(MSG,WARNING: axes will be moved to the G28 and G30 positions below, ensure the machine is homed or abort!)");
                        exp.Add("M0");
                    }
                    if (coordinateSystem.Code != "G92")
                    {
                        exp.Add(string.Format("G0G53{0}", coordinateSystem.ToString(GrblInfo.AxisFlags)));
                        exp.Add(string.Format("{0}.1", coordinateSystem.Code));
                    }
                }
            }

            exp.Add("M30");

            if (GrblInfo.IsGrblHAL)
                exp.Add("%");

            return exp;
        }

        public static bool Backup(string filename)
        {
            bool ok = false;

            List<string> data = Export();

            if (data.Count > 0) try
                {
                    StreamWriter file = new StreamWriter(filename);
                    if ((ok = file != null))
                    {
                        foreach (string s in data)
                            file.WriteLine(s);

                        file.Close();
                    }
                }
                catch (Exception e)
                {
                    CNC.Core.MessageBoxBridge.Show(e.Message, "ioSender", MessageBoxButton.OK, MessageBoxImage.Exclamation);
                }

            return ok;
        }
    }

    public class SpindleDirection
    {
        public SpindleState Dir { get; private set; }
        public string Name { get; private set; }
        public string Command { get; private set; }

        public SpindleDirection(SpindleState dir, string name)
        {
            Dir = dir;
            Name = name;
            Command = dir == SpindleState.CW ? "M3" : "M4";
        }
    }

    public class Spindle
    {
        public int SpindleId { get; set; }
        public int SpindleNum { get; set; }
        public string Name { get; set; }
        public bool Variable { get; set; }
        public bool LaserEnabled { get; set; }
        public bool Direction { get; set; }
        public bool IsCurrent { get; set; }

        //public IEnumerable<GrblSpindles> Settings
        //{
        //    get { return GrblSpindles.Spindles.Where(x => x.SpindleId == Id); }
        //}

        public static ObservableCollection<SpindleDirection> Directions { get; private set; } = new ObservableCollection<SpindleDirection>();

        static Spindle ()
        {
            Directions.Add(new SpindleDirection(SpindleState.CW, "CW"));
            Directions.Add(new SpindleDirection(SpindleState.CCW, "CCW"));
        }

        public Spindle(string data)
        {
            string[] values = data.Split('|');
            if (GrblInfo.IsGrblHAL && GrblInfo.Build < 20240812) // Workaround for controller bug
            {
                SpindleId = int.Parse(values[1]);
                SpindleNum = int.Parse(values[0]);
            }
            else
            {
                SpindleId = int.Parse(values[0]);
                SpindleNum = int.Parse(values[1]);
            }
            Name = values[4];
            Variable = values[3].Contains('V');
            LaserEnabled = values[3].Contains('L');
            Direction = LaserEnabled || values[3].Contains('D');
            IsCurrent = values[3].Contains('*');
        }
    }

    public static class GrblSpindles
    {
        private static Dispatcher dispatcher;
        public static ObservableCollection<Spindle> Spindles { get; private set; } = new ObservableCollection<Spindle>();

        private static Action<string> dataReceived;

        public static bool Get()
        {
            return Grbl.GrblViewModel != null && Get(Grbl.GrblViewModel);
        }

        public static bool Get(GrblViewModel model)
        {
            bool? res = null;

            if (GrblInfo.IsGrblHAL && GrblInfo.Build >= 20240307 && Spindles.Count == 0)
            {
                dispatcher = Dispatcher.CurrentDispatcher;
                dataReceived += process;

                PollGrbl.Suspend();
                CancellationToken cancellationToken = new CancellationToken();

                new Thread(() =>
                {
                    res = WaitFor.AckResponse<string>(
                        cancellationToken,
                        response => dataReceived(response),
                        a => model.OnResponseReceived += a,
                        a => model.OnResponseReceived -= a,
                        400, () => Comms.com.WriteCommand(GrblConstants.CMD_GETSPINDLES));
                }).Start();

                while (res == null)
                    EventUtils.DoEvents();

                PollGrbl.Resume();
                dataReceived -= process;
            }

            AddDefault();

            var current = Spindles.Where(x => x.IsCurrent == true).FirstOrDefault();

            model.SpindleNum = (current == null ? Spindles[0] : current).SpindleNum;

            return Spindles.Count > 0;
        }

        public static void AddDefault ()
        {
            if (Spindles.Count == 0)
                Spindles.Add(new Spindle("0|0|0|*" + ((GrblMode)GrblSettings.GetInteger(GrblSetting.Mode) == GrblMode.Laser ? "L" : "") + (GrblInfo.HasReversableSpindle ? "D" : "") + (GrblInfo.HasVariableSpindle ? "V" : "") + "|Default|0.0|1000.0"));
        }

        private static void process(string data)
        {
            if (Dispatcher.CurrentDispatcher != dispatcher)
            {
                dispatcher.Invoke(dataReceived, data);
                return;
            }

            if (data != "ok")
            {
                string[] valuepair = data.TrimEnd(']').Split(':');
                if (valuepair.Length == 2 && valuepair[0] == "[SPINDLE" && valuepair[1].Split('|')[1] != "-")
                    Spindles.Add(new Spindle(valuepair[1]));
            }
        }
    }

    public class GrblErrors
    {
        private static Dictionary<int, string> messages = new Dictionary<int, string>();

        public static Dictionary<int, string> List { get { return messages; } }

        public static bool Get()
        {
            return Grbl.GrblViewModel != null && Get(Grbl.GrblViewModel);
        }

        public static bool Get(GrblViewModel model)
        {
            bool? res = null;
            bool noload;

            if (GrblInfo.HasEnums && messages.Count == 0)
            {
                PollGrbl.Suspend();
                CancellationToken cancellationToken = new CancellationToken();

                new Thread(() =>
                {
                    res = WaitFor.AckResponse<string>(
                        cancellationToken,
                        response => Process(response),
                        a => model.OnResponseReceived += a,
                        a => model.OnResponseReceived -= a,
                        1000, () => Comms.com.WriteCommand(GrblConstants.CMD_GETERRORCODES));
                }).Start();

                while (res == null)
                    EventUtils.DoEvents();

                PollGrbl.Resume();
            }

            if ((noload = messages.Count == 0 ) || Resources.Locale != "en-US")
            {
                try
                {
                    StreamReader file = FileUtils.OpenFile(string.Format("{0}error_codes_{1}.csv", Resources.Path, Resources.Locale == "en-US" ? "en_US" : Resources.Locale));

                    if (file == null && Resources.Locale != "en-US")
                        file = FileUtils.OpenFile(string.Format("{0}error_codes_en_US.csv", Resources.Path));

                    if (file != null)
                    {
                        string msg, line = file.ReadLine(); // Skip header  

                        line = file.ReadLine();

                        while (line != null)
                        {
                            int key;
                            string[] columns = line.Split(',');

                            columns[0].Replace("\"", "");

                            if (columns.Length == 3 && int.TryParse(columns[0], out key))
                            {
                                if (!noload && messages.TryGetValue(key, out msg))
                                    messages.Remove(key);

                                messages.Add(key, columns[1] + ": " + columns[2]);
                            }

                            line = file.ReadLine();
                        }
                    }

                    file.Close();
                }
                catch
                {
                }
            }

            return messages.Count > 0;
        }

        private static void Process(string data)
        {
            if (data.StartsWith("[ERRORCODE:"))
            {
                var details = data.Substring(11).TrimEnd(']').Split('|');
                try
                {
                    if (details.Length == 3)
                        messages.Add(int.Parse(details[0]), details[2] == string.Empty ? details[1] : details[2]);
                    else
                        messages.Add(int.Parse(details[0]), details[1]);
                }
                catch
                {
                }
            }
        }

        static GrblErrors()
        {

        }

        public static string GetMessage(string code)
        {
            string message = null;

            try
            {
                if (messages != null)
                    messages.TryGetValue(int.Parse(code), out message);
            }
            catch
            {
            }

            return message == null ? string.Format("error:{0}", code) : message;
        }
    }

    public class GrblAlarms
    {
        private static Dictionary<int, string> messages = new Dictionary<int, string>();

        public static bool Get()
        {
            return Grbl.GrblViewModel != null && Get(Grbl.GrblViewModel);
        }

        public static Dictionary<int, string> List { get { return messages; } }

        public static bool Get(GrblViewModel model)
        {
            bool? res = null;
            bool noload;

            if (GrblInfo.HasEnums && messages.Count == 0)
            {
                PollGrbl.Suspend();
                CancellationToken cancellationToken = new CancellationToken();

                new Thread(() =>
                {
                    res = WaitFor.AckResponse<string>(
                        cancellationToken,
                        response => Process(response),
                        a => model.OnResponseReceived += a,
                        a => model.OnResponseReceived -= a,
                        1000, () => Comms.com.WriteCommand(GrblConstants.CMD_GETALARMCODES));
                }).Start();

                while (res == null)
                    EventUtils.DoEvents();

                PollGrbl.Resume();
            }

            if ((noload = messages.Count == 0) || Resources.Locale != "en-US")
            {
                try
                {
                    StreamReader file = FileUtils.OpenFile(string.Format("{0}alarm_codes_{1}.csv", Resources.Path, Resources.Locale == "en-US" ? "en_US" : Resources.Locale));

                    if (file == null && Resources.Locale != "en-US")
                        file = FileUtils.OpenFile(string.Format("{0}alarm_codes_en_US.csv", Resources.Path));

                    if (file != null)
                    {
                        string msg, line = file.ReadLine(); // Skip header

                        line = file.ReadLine();

                        while (line != null)
                        {
                            int key;
                            string[] columns = line.Split(',');

                            columns[0] = columns[0].Replace("\"", "");
                            if (columns.Length == 3 && int.TryParse(columns[0], out key))
                            {
                                if (!noload && messages.TryGetValue(key, out msg))
                                    messages.Remove(key);

                                messages.Add(key, columns[1].Trim('"') + ": " + columns[2].Trim('"'));
                            }

                            line = file.ReadLine();
                        }
                    }

                    file.Close();
                }
                catch
                {
                }
            }

            return messages.Count > 0;
        }

        private static void Process(string data)
        {
            if (data.StartsWith("[ALARMCODE:"))
            {
                var details = data.Substring(11).TrimEnd(']').Split('|');
                try
                {
                    if (details.Length == 3)
                        messages.Add(int.Parse(details[0]), details[1] == string.Empty ? details[2] : details[1] + ": " + details[2]);
                    else
                        messages.Add(int.Parse(details[0]), details[1]);
                }
                catch
                {
                }
            }
        }

        public static string GetMessage(string code)
        {
            string message = "";

            try
            {
                if (messages != null)
                    messages.TryGetValue(int.Parse(code), out message);
            }
            catch
            {
            }

            return message == "" ? string.Format("Alarm {0}", code) : message;
        }
    }

    public class GrblSettingGroup
    {
        public int Id { get; set; }
        public int ParentId { get; set; }
        public string Name { get; set; }
        public IEnumerable<GrblSettingDetails> Settings
        {
            get { return GrblSettings.Settings.Where(x => x.GroupId == Id); }
        }

        public GrblSettingGroup (string data)
        {
            string[] values = data.Split('|');

            Id = int.Parse(values[0]);
            ParentId = int.Parse(values[1]);
            Name = values[2];
            if (GrblSettingGroups.GroupNameKo.TryGetValue(Name, out var ko)) Name = ko;
        }
    }

    public static class GrblSettingGroups
    {
        public static List<GrblSettingGroup> Groups { get; private set; } = new List<GrblSettingGroup>();

        public static readonly Dictionary<string, string> GroupNameKo = new()
        {
            {"General", "일반"},
            {"Spindle", "스핀들"},
            {"Steppers", "스테퍼"},
            {"Axes", "축"},
            {"Homing", "원점복귀"},
            {"Limits", "리미트"},
            {"Probing", "프로빙"},
            {"Control", "제어"},
            {"Driver", "드라이버"},
            {"Motors", "모터"},
            {"Communication", "통신"},
            {"Planner", "플래너"},
            {"G54", "G54"},
            {"G55", "G55"},
            {"G56", "G56"},
            {"G57", "G57"},
            {"G58", "G58"},
            {"G59", "G59"},
            {"G59.1", "G59.1"},
            {"G59.2", "G59.2"},
            {"G59.3", "G59.3"},
            {"Signals", "신호"},
            {"Safety", "안전"},
            {"I2C", "I2C"},
            {"Ethernet", "이더넷"},
            {"WiFi", "WiFi"},
            {"Bluetooth", "블루투스"},
            {"Modbus", "모드버스"},
            {"SD Card", "SD 카드"},
            {"UART", "UART"},
            {"PWM", "PWM"},
            {"PID", "PID"},
            {"Trinamic", "트라이내믹"},
            {"MPG", "MPG"},
            {"Tool Change", "공구 교환"},
            {"ATC", "ATC"},
            {"Laser", "레이저"},
            {"Plasma", "플라즈마"},
            {"THC", "THC"},
            {"Lathe", "선반"},
            {"Encoders", "엔코더"},
            {"ADC", "ADC"},
            {"DAC", "DAC"},
            {"Temperature", "온도"},
            {"Pressure", "압력"},
            {"Flow", "유량"},
            {"Level", "레벨"},
            {"Analog", "아날로그"},
            {"Digital", "디지털"},
            {"Inputs", "입력"},
            {"Outputs", "출력"},
            {"Timers", "타이머"},
            {"Counters", "카운터"},
            {"Interrupts", "인터럽트"},
            {"Watchdog", "워치독"},
            {"Debug", "디버그"},
            {"Logging", "로깅"},
            {"Diagnostics", "진단"},
            {"Power", "전원"},
            {"Battery", "배터리"},
            {"User", "사용자"},
            {"Custom", "사용자 정의"},
            {"Advanced", "고급"},
            {"Expert", "전문가"},
            {"Hidden", "숨김"},
            {"Reserved", "예약"},
            {"System", "시스템"},
        };

        public static GrblSettingGroup Get(int key)
        {
            return Groups.Where(x => x.Id == key).FirstOrDefault();
        }

        public static bool Get()
        {
            return Grbl.GrblViewModel != null && Get(Grbl.GrblViewModel);
        }

        public static bool Get(GrblViewModel model)
        {
            bool? res = null;

            if (GrblInfo.HasEnums && Groups.Count == 0)
            {
                PollGrbl.Suspend();
                CancellationToken cancellationToken = new CancellationToken();

                new Thread(() =>
                {
                    res = WaitFor.AckResponse<string>(
                        cancellationToken,
                        response => Process(response),
                        a => model.OnResponseReceived += a,
                        a => model.OnResponseReceived -= a,
                        400, () => Comms.com.WriteCommand(GrblConstants.CMD_GETSETTINGSGROUPS));
                }).Start();

                while (res == null)
                    EventUtils.DoEvents();

                PollGrbl.Resume();
            }

            if (Resources.Locale != "en-US")
            {
                try
                {
                    StreamReader file = new StreamReader(string.Format("{0}setting_groups_{1}.csv", Resources.Path, Resources.Locale));

                    if (file != null)
                    {
                        string line = file.ReadLine(); // Skip header

                        line = file.ReadLine();

                        while (line != null)
                        {
                            string[] columns = line.Split('\t');
                            
                            if (columns.Length == 3)
                            {
                                var group = Groups.Where(x => x.Id == int.Parse(columns[0])).FirstOrDefault();
                                if (group != null)
                                    group.Name = columns[1];
                            }

                            line = file.ReadLine();
                        }
                    }

                    file.Close();
                }
                catch
                {
                }
            }

            return Groups.Count > 0;
        }

        public static void RemoveUnused()
        {
            List<GrblSettingGroup> remove = new List<GrblSettingGroup>();

            foreach(var group in Groups)
            {
                if (GrblSettings.Settings.Where(x => x.GroupId == group.Id).FirstOrDefault() == null)
                    remove.Add(group);
            }

            foreach (var group in remove)
            {
                Groups.Remove(group);
            }
        }

        private static void Process(string data)
        {
            if (data != "ok")
            {
                string[] valuepair = data.TrimEnd(']').Split(':');
                if (valuepair.Length == 2 && valuepair[0] == "[SETTINGGROUP")
                {
                    Groups.Add(new GrblSettingGroup(valuepair[1]));
                }
            }
        }
    }

    public static class GrblStartupLines
    {
        public static List<string> Lines { get; private set; } = new List<string>();

        public static bool Get()
        {
            return Grbl.GrblViewModel != null && Get(Grbl.GrblViewModel);
        }

        public static bool Get(GrblViewModel model)
        {
            bool? res = null;

            Lines.Clear();

            PollGrbl.Suspend();
            CancellationToken cancellationToken = new CancellationToken();

            new Thread(() =>
            {
                res = WaitFor.AckResponse<string>(
                    cancellationToken,
                    response => Process(response),
                    a => model.OnResponseReceived += a,
                    a => model.OnResponseReceived -= a,
                    400, () => Comms.com.WriteCommand(GrblConstants.CMD_GETSTARTUPLINES));
            }).Start();

            while (res == null)
                EventUtils.DoEvents();

            PollGrbl.Resume();

            return Lines.Count > 0;
        }

        private static void Process(string data)
        {
            if (data.StartsWith(GrblConstants.CMD_GETSTARTUPLINES))
            {
                string[] valuepair = data.Split('=');
                if (valuepair.Length == 2)
                {
                    Lines.Add(valuepair[1]);
                }
            }
        }
    }

    public class GrblSettingDetails : ViewModelBase
    {
        public enum DataTypes
        {
            BOOL = 0,
            BITFIELD,
            XBITFIELD,
            RADIOBUTTONS,
            AXISMASK,
            INTEGER,
            FLOAT,
            TEXT,
            PASSWORD,
            IP4
        };

        private string _value, _description = null;
        internal bool DescriptionFromKo = false;
        internal bool NameFromKo = false;
        internal bool UnitFromKo = false;
        internal string EnglishName = string.Empty;
        internal bool Silent = true;

        public GrblSettingDetails(string data)
        {
            string[] values = data.Split('|');

            Id = int.Parse(values[0]);
            GroupId = int.Parse(values[1]);
            Name = values[2];
            EnglishName = Name;
            if (GrblSettings.DescriptionKo.TryGetValue(Name, out var descKo)) { _description = descKo; DescriptionFromKo = true; System.Diagnostics.Debug.WriteLine($"[DESC CTOR] Id={Id} Name={Name} KO={descKo?.Substring(0, Math.Min(descKo?.Length ?? 0, 60))}"); Console.Error.WriteLine($"[DESC CTOR] Id={Id} Name={Name} KO={descKo?.Substring(0, Math.Min(descKo?.Length ?? 0, 60))}"); }
            else { System.Diagnostics.Debug.WriteLine($"[DESC CTOR] Id={Id} Name={Name} KO=NOT_FOUND"); Console.Error.WriteLine($"[DESC CTOR] Id={Id} Name={Name} KO=NOT_FOUND"); }
            if (GrblSettings.SettingNameKo.TryGetValue(Name, out var ko)) { Name = ko; NameFromKo = true; }
            Unit = values[3];
            if (GrblSettings.SettingUnitKo.TryGetValue(Unit, out var koUnit)) { Unit = koUnit; UnitFromKo = true; }
            DataType = values[4] == string.Empty ? DataTypes.TEXT : (DataTypes)int.Parse(values[4]);
            Format = values[5];
            Min = values[6] == string.Empty ? double.NaN : dbl.Parse(values[6]);
            Max = values[7] == string.Empty ? double.NaN : dbl.Parse(values[7]);
            if (values.Length > 8)
                RebootRequired = values[8] == "1";
            if (values.Length > 9)
                AllowNull = values[9] == "1";
        }

        public int Id { get; internal set; }
        public int GroupId { get; internal set; }
        public string Name { get; internal set; }
        public string Value {
            get { return _value; }
            set
            {
                if (DataType == DataTypes.FLOAT)
                    value = GrblSettings.FormatFloat(value, Format);
                if (_value != value)
                {
                    _value = value;
                    if ((IsDirty = !Silent))
                    {
                        OnPropertyChanged();
                        OnPropertyChanged(nameof(FormattedValue));
                    }
                }
            }
        }
        public string FormattedValue
        {
            get
            {
                if (_value == null)
                    return "없음";

                switch(DataType)
                {
                    case DataTypes.BOOL:
                        return _value == "0" ? "꺼짐" : "켜짐";

                    case DataTypes.BITFIELD:
                        return _value == "0" ? "없음" : _value;

                    case DataTypes.XBITFIELD:
                        return _value == "0" ? "비활성화" : string.Format("활성화 ({0})", _value);

                    case DataTypes.AXISMASK:
                        if(_value != "0")
                        {
                            int axes = int.Parse(_value), idx = 0;
                            string res = string.Empty;
                            while(axes != 0)
                            {
                                if ((axes & 0x01) != 0)
                                    res += GrblInfo.AxisIndexToLetter(idx);
                                axes >>= 1; idx++;
                            }
                            return res;
                        }
                        return "없음";

                    case DataTypes.RADIOBUTTONS:
                        return Format.Split(',')[int.Parse(_value)];
                }

                return _value;
            }
        }

        public string Unit { get; internal set; } = string.Empty;
        public string Format { get; internal set; } = string.Empty;
        public DataTypes DataType { get; internal set; }
        public double Min { get; internal set; }
        public double Max { get; internal set; }
        public bool AllowNull { get; internal set; }
        public bool RebootRequired { get; internal set; }
        public string Description {
            get
            {
                if(_description == null)
                {
                    if (Grbl.GrblViewModel == null)
                        _description = String.Empty;
                    else
                    {
                        bool? res = null;
                        CancellationToken cancellationToken = new CancellationToken();

                        PollGrbl.Suspend();
                        Grbl.GrblViewModel.Silent = true;

                        new Thread(() =>
                        {
                            res = WaitFor.AckResponse<string>(
                                cancellationToken,
                                response => ProcessDetail(response),
                                a => Grbl.GrblViewModel.OnResponseReceived += a,
                                a => Grbl.GrblViewModel.OnResponseReceived -= a,
                                400, () => Comms.com.WriteCommand("$SED=" + Id.ToString()));
                        }).Start();

                        while (res == null)
                            EventUtils.DoEvents();

                        if (_description == null)
                            _description = String.Empty;

                        Grbl.GrblViewModel.Silent = false;
                        PollGrbl.Resume();
                    }
                }

                return _description;
            }
            internal set
            {
                _description = value;
                System.Diagnostics.Debug.WriteLine($"[DESC SET] Id={Id} Name={Name} Eng={EnglishName} FromKo={DescriptionFromKo} Val={value?.Substring(0, Math.Min(value?.Length ?? 0, 60))}");
                Console.Error.WriteLine($"[DESC SET] Id={Id} Name={Name} Eng={EnglishName} FromKo={DescriptionFromKo} Val={value?.Substring(0, Math.Min(value?.Length ?? 0, 60))}");
            }
        }

        private void ProcessDetail(string data)
        {
            if (data != "ok" && data.StartsWith("[SETTINGDESCR:"))
            {
                int pos = data.IndexOf('|');
                _description = data.Substring(pos + 1).TrimEnd(']').Replace("\\n", "\r\n"); ;
                var sedVal = _description?.Substring(0, Math.Min(_description?.Length ?? 0, 60));
                System.Diagnostics.Debug.WriteLine($"[DESC SED] Id={Id} Name={Name} Eng={EnglishName} SED_val={sedVal}");
                Console.Error.WriteLine($"[DESC SED] Id={Id} Name={Name} Eng={EnglishName} SED_val={sedVal}");

                // Try DescriptionKo by EnglishName (set from constructor or text file)
                if (!string.IsNullOrEmpty(EnglishName) && GrblSettings.DescriptionKo.TryGetValue(EnglishName, out var koDesc))
                { _description = koDesc; System.Diagnostics.Debug.WriteLine($"[DESC SED] -> KO by EngName: {koDesc?.Substring(0, Math.Min(koDesc?.Length ?? 0, 60))}"); }
                // Fallback: try DescriptionKo by Name (in case it's still English)
                else if (!string.IsNullOrEmpty(Name) && GrblSettings.DescriptionKo.TryGetValue(Name, out koDesc))
                { _description = koDesc; System.Diagnostics.Debug.WriteLine($"[DESC SED] -> KO by Name: {koDesc?.Substring(0, Math.Min(koDesc?.Length ?? 0, 60))}"); }
                // Last resort: try by setting ID (works for fallback-path settings with empty Name)
                else if (GrblSettings.DescriptionKoKeyById.TryGetValue(Id, out var engName) && GrblSettings.DescriptionKo.TryGetValue(engName, out koDesc))
                { _description = koDesc; System.Diagnostics.Debug.WriteLine($"[DESC SED] -> KO by Id({Id}={engName}): {koDesc?.Substring(0, Math.Min(koDesc?.Length ?? 0, 60))}"); }
                else System.Diagnostics.Debug.WriteLine($"[DESC SED] -> KO NOT FOUND (EngName='{EnglishName}' Name='{Name}' Id={Id})");
            }
        }

        public bool IsDirty { get; internal set; } = false;
    }

    public static class GrblSettings
    {
        private static List<string> responses = new List<string>();

        public static ObservableCollection<GrblSettingDetails> Settings { get; private set; } = new ObservableCollection<GrblSettingDetails>();

        public static readonly Dictionary<string, string> SettingNameKo = new()
        {
            {"Status report options", "상태 보고 옵션"},
            {"Step idle delay", "스텝 유휴 지연"},
            {"Step pulse invert", "스텝 펄스 반전"},
            {"Step direction invert", "스텝 방향 반전"},
            {"Invert step enable", "스텝 활성화 반전"},
            {"Invert limit pins", "리미트 핀 반전"},
            {"Invert probe pin", "프로브 핀 반전"},
            {"Junction deviation", "접합 편차"},
            {"Arc tolerance", "원호 허용오차"},
            {"Report inches", "인치 보고"},
            {"Soft limits", "소프트 리미트"},
            {"Hard limits", "하드 리미트"},
            {"Homing cycle", "원점복귀 사이클"},
            {"Homing direction invert", "원점복귀 방향 반전"},
            {"Homing feed", "원점복귀 이송"},
            {"Homing seek", "원점복귀 탐색"},
            {"Homing debounce", "원점복귀 디바운스"},
            {"Homing pull-off", "원점복귀 풀오프"},
            {"Max travel", "최대 이동"},
            {"Steps per mm", "mm당 스텝"},
            {"Max rate", "최대 속도"},
            {"Acceleration", "가속도"},
            {"Max rpm", "최대 RPM"},
            {"Min rpm", "최소 RPM"},
            {"Laser mode", "레이저 모드"},
            {"Spindle PWM off value", "스핀들 PWM 꺼짐 값"},
            {"Spindle PWM min value", "스핀들 PWM 최소 값"},
            {"Spindle PWM max value", "스핀들 PWM 최대 값"},
            {"Spindle PWM freq", "스핀들 PWM 주파수"},
            {"Spindle at speed tolerance", "스핀들 속도 허용오차"},
            {"Tool change mode", "공구 교환 모드"},
            {"Tool change probing distance", "공구 교환 프로빙 거리"},
            {"Tool change locate feed rate", "공구 교환 위치 이송 속도"},
            {"Tool change seek feed rate", "공구 교환 탐색 이송 속도"},
            {"Tool change pull-off rate", "공구 교환 풀오프 속도"},
            {"Probe pull-off distance", "프로브 풀오프 거리"},
            {"Probe pin", "프로브 핀"},
            {"Probe check", "프로브 확인"},
            {"Driver ID", "드라이버 ID"},
            {"Driver axis", "드라이버 축"},
            {"Microsteps", "마이크로스텝"},
            {"Stallguard", "스톨가드"},
            {"Coolant pin", "냉각수 핀"},
            {"Coolant delay", "냉각수 지연"},
            {"Spindle type", "스핀들 유형"},
            {"Number of axes", "축 개수"},
            {"Pulse width", "펄스 폭"},
            {"Direction delay", "방향 지연"},
            {"Enable delay", "활성화 지연"},
            {"Disable delay", "비활성화 지연"},
            {"Step port invert", "스텝 포트 반전"},
            {"Direction port invert", "방향 포트 반전"},
            {"Limit debounce", "리미트 디바운스"},
            {"Safety door pin", "안전 도어 핀"},
            {"Feed enable pin", "이송 활성화 핀"},
            {"Spindle enable pin", "스핀들 활성화 핀"},
            {"Mist coolant pin", "미스트 냉각수 핀"},
            {"Flood coolant pin", "플러드 냉각수 핀"},
            {"Stepper disable pin", "스테퍼 비활성화 핀"},
            {"Reset pin", "리셋 핀"},
            {"Feed hold pin", "이송 정지 핀"},
            {"Cycle start pin", "사이클 시작 핀"},
            {"MPG mode", "MPG 모드"},
            {"MPG steps", "MPG 스텝"},
            {"UART baudrate", "UART 보레이트"},
            {"UART data bits", "UART 데이터 비트"},
            {"UART stop bits", "UART 정지 비트"},
            {"UART parity", "UART 패리티"},
            {"I2C address", "I2C 주소"},
            {"Ethernet IP mode", "이더넷 IP 모드"},
            {"Ethernet IP", "이더넷 IP"},
            {"Ethernet mask", "이더넷 마스크"},
            {"Ethernet gateway", "이더넷 게이트웨이"},
            {"WiFi SSID", "WiFi SSID"},
            {"WiFi password", "WiFi 비밀번호"},
            {"Bluetooth name", "블루투스 이름"},
            {"Modbus mode", "모드버스 모드"},
            {"Modbus address", "모드버스 주소"},
            {"Driver current", "드라이버 전류"},
            {"Driver stealthchop", "드라이버 스텔스촙"},
            {"Driver coolstep", "드라이버 쿨스텝"},
            {"Driver stall", "드라이버 스톨"},
            {"Trinamic address", "트라이내믹 주소"},
            {"Trinamic current", "트라이내믹 전류"},
            {"Step pulse", "스텝 펄스"},
            {"Step pulse length", "스텝 펄스 길이"},
            {"Direction hold", "방향 유지"},
            {"Direction setup", "방향 설정"},
            {"Report field options", "보고 필드 옵션"},
            {"Status report", "상태 보고"},
            {"Status report position", "상태 보고 위치"},
            {"Report buffer state", "버퍼 상태 보고"},
            {"Report line numbers", "줄 번호 보고"},
            {"Real-time mode", "실시간 모드"},
            {"Zero position", "영점 위치"},
            {"Probe offset", "프로브 오프셋"},
            {"Probe feed rate", "프로브 이송 속도"},
            {"Probe max rate", "프로브 최대 속도"},
            {"Probe distance", "프로브 거리"},
            {"Probe start", "프로브 시작"},
            {"Probe angle", "프로브 각도"},
            {"Backlash compensation", "백래시 보정"},
            {"Backlash", "백래시"},
            {"Motor map", "모터 매핑"},
            {"Motor disable", "모터 비활성화"},
            {"Motor current", "모터 전류"},
            {"Motor homing current", "모터 원점복귀 전류"},
            {"Motor acceleration", "모터 가속도"},
            {"Motor maximum speed", "모터 최대 속도"},
            {"Homping seek rate", "원점복귀 탐색 속도"},
            {"Homing feed rate", "원점복귀 이송 속도"},
            {"Homing pulloff", "원점복귀 풀오프"},
            {"Homing retract", "원점복귀 후퇴"},
            {"Homing positioning", "원점복귀 위치 설정"},
            {"Auto start", "자동 시작"},
            {"Check mode", "검사 모드"},
            {"Coordinate system", "좌표계"},
            {"Work coordinate system", "작업 좌표계"},
            {"Tool offset", "공구 오프셋"},
            {"Tool table", "공구 테이블"},
            {"Tool sensor", "공구 센서"},
            {"Coolant mode", "냉각수 모드"},
            {"Spindle mode", "스핀들 모드"},
            {"Spindle direction", "스핀들 방향"},
            {"Spindle speed", "스핀들 속도"},
            {"Spindle at speed", "스핀들 도달 속도"},
            {"Spindle pwm period", "스핀들 PWM 주기"},
            {"Override enable", "오버라이드 활성화"},
            {"Feed override", "이송 오버라이드"},
            {"Rapid override", "급속 오버라이드"},
            {"Spindle override", "스핀들 오버라이드"},
            {"Limit position", "리미트 위치"},
            {"Soft limit enable", "소프트 리미트 활성화"},
            {"Hard limit enable", "하드 리미트 활성화"},
            {"Limit pulloff", "리미트 풀오프"},
            {"Limit enable", "리미트 활성화"},
            {"Limit invert", "리미트 반전"},
            {"Limit pin", "리미트 핀"},
            {"Limit pullup", "리미트 풀업"},
            {"Limit disable", "리미트 비활성화"},
            {"Input pin", "입력 핀"},
            {"Output pin", "출력 핀"},
            {"Analog input", "아날로그 입력"},
            {"Analog output", "아날로그 출력"},
            {"PWM frequency", "PWM 주파수"},
            {"PWM off value", "PWM 꺼짐 값"},
            {"PWM min value", "PWM 최소 값"},
            {"PWM max value", "PWM 최대 값"},
            {"Relay pin", "릴레이 핀"},
            {"Enable pin", "활성화 핀"},
            {"Enable pullup", "활성화 풀업"},
            {"Enable invert", "활성화 반전"},
            {"CS pin", "CS 핀"},
            {"Chip select pin", "칩 선택 핀"},
            {"SPI mode", "SPI 모드"},
            {"SPI frequency", "SPI 주파수"},
            {"I2C frequency", "I2C 주파수"},
            {"I2C device", "I2C 장치"},
            {"I2C bus", "I2C 버스"},
            {"Display type", "디스플레이 유형"},
            {"Display contrast", "디스플레이 대비"},
            {"Display brightness", "디스플레이 밝기"},
            {"Keypad type", "키패드 유형"},
            {"Keypad mapping", "키패드 매핑"},
            {"Encoder type", "엔코더 유형"},
            {"Encoder resolution", "엔코더 분해능"},
            {"Jog speed", "조그 속도"},
            {"Jog acceleration", "조그 가속도"},
            {"Jog max speed", "조그 최대 속도"},
            {"Jog mode", "조그 모드"},
            {"Jog step", "조그 간격"},
            {"Jog feed", "조그 이송"},
            {"Parser state", "파서 상태"},
            {"Modal state", "모달 상태"},
            {"Machine position", "기계 좌표"},
            {"Work position", "작업 좌표"},
            {"Work offset", "작업 오프셋"},
            {"Build info", "빌드 정보"},
            {"Firmware build", "펌웨어 빌드"},
            {"Firmware version", "펌웨어 버전"},
            {"Protocol version", "프로토콜 버전"},
            {"Serial number", "일련 번호"},
            {"Board", "보드"},
            {"Board version", "보드 버전"},
            {"Driver type", "드라이버 유형"},
            {"Driver voltage", "드라이버 전압"},
            {"Driver temperature", "드라이버 온도"},
            {"Encoder mode", "엔코더 모드"},
            {"Encoder phase", "엔코더 위상"},
            {"Encoder index", "엔코더 인덱스"},
            {"Home switch", "원점 스위치"},
            {"Home direction", "원점 방향"},
            {"Home position", "원점 위치"},
            {"Home offset", "원점 오프셋"},
            {"Home switch debounce", "원점 스위치 디바운스"},
            {"Switch type", "스위치 유형"},
            {"Switch normally open", "스위치 노멀 오픈"},
            {"Switch normally closed", "스위치 노멀 클로즈"},
            {"Motor type", "모터 유형"},
            {"Motor polarity", "모터 극성"},
            {"Motor steps", "모터 스텝"},
            {"Motor microsteps", "모터 마이크로스텝"},
            {"Load to move", "이동 부하"},
            {"Adaptive", "어댑티브"},
            {"PID p gain", "PID P 게인"},
            {"PID i gain", "PID I 게인"},
            {"PID d gain", "PID D 게인"},
            {"PID max output", "PID 최대 출력"},
            {"PID max error", "PID 최대 오차"},
            {"PID deadband", "PID 데드밴드"},
            {"PID calibration", "PID 보정"},
        };

        public static readonly Dictionary<string, string> SettingUnitKo = new()
        {
            {"ms", "ms"},
            {"mm", "mm"},
            {"rpm", "rpm"},
            {"Hz", "Hz"},
            {"mm/min", "mm/분"},
            {"mm/sec^2", "mm/초²"},
            {"step/mm", "스텝/mm"},
            {"%", "%"},
        };

        public static readonly Dictionary<string, string> DescriptionKo = new()
        {
            {"Status report options", "상태 보고에 사용할 비트마스크를 선택합니다."},
            {"Step idle delay", "스텝 모터가 유휴 상태일 때의 지연 시간(ms)입니다."},
            {"Step pulse invert", "스텝 펄스 신호를 반전시킵니다."},
            {"Step direction invert", "스텝 방향 신호를 반전시킵니다."},
            {"Invert step enable", "스텝 활성화 신호를 반전시킵니다."},
            {"Invert limit pins", "리미트 스위치 핀을 반전시킵니다."},
            {"Invert probe pin", "프로브 핀을 반전시킵니다."},
            {"Junction deviation", "정션 편차 한계를 설정합니다. 값이 클수록 모서리를 더 날카롭게 통과합니다."},
            {"Arc tolerance", "원호 허용 오차를 설정합니다. 값이 작을수록 더 정밀한 원호를 생성합니다."},
            {"Report inches", "인치 단위로 보고합니다."},
            {"Soft limits", "소프트 리미트를 활성화합니다."},
            {"Hard limits", "하드 리미트를 활성화합니다."},
            {"Homing cycle", "원점복귀 사이클을 활성화합니다."},
            {"Homing direction invert", "원점복귀 방향을 반전시킵니다."},
            {"Homing feed", "원점복귀 이송 속도(mm/min)를 설정합니다."},
            {"Homing seek", "원점복귀 탐색 속도(mm/min)를 설정합니다."},
            {"Homing debounce", "원점복귀 스위치 디바운스 시간(ms)을 설정합니다."},
            {"Homing pull-off", "원점복귀 후 풀오프 거리(mm)를 설정합니다."},
            {"Max travel", "최대 이동 거리(mm)입니다."},
            {"Steps per mm", "mm당 스텝 수입니다."},
            {"Max rate", "최대 속도(mm/min)입니다."},
            {"Acceleration", "가속도(mm/sec²)입니다."},
            {"Max rpm", "최대 스핀들 RPM입니다."},
            {"Min rpm", "최소 스핀들 RPM입니다."},
            {"Laser mode", "레이저 모드를 활성화합니다."},
            {"Spindle PWM off value", "스핀들 PWM 꺼짐 값을 설정합니다."},
            {"Spindle PWM min value", "스핀들 PWM 최소 값을 설정합니다."},
            {"Spindle PWM max value", "스핀들 PWM 최대 값을 설정합니다."},
            {"Spindle PWM freq", "스핀들 PWM 주파수를 설정합니다."},
            {"Spindle at speed tolerance", "스핀들 속도 허용 오차를 설정합니다."},
            {"Tool change mode", "공구 교환 모드를 선택합니다."},
            {"Tool change probing distance", "공구 교환 시 프로빙 거리를 설정합니다."},
            {"Probe pull-off distance", "프로브 접촉 후 풀오프 거리를 설정합니다."},
            {"Probe pin", "프로브 핀을 선택합니다."},
            {"Probe check", "프로브 연결을 확인합니다."},
            {"Driver ID", "드라이버 ID를 설정합니다."},
            {"Driver axis", "드라이버가 제어할 축을 선택합니다."},
            {"Microsteps", "마이크로스텝 설정값입니다."},
            {"Stallguard", "스톨가드 임계값을 설정합니다."},
            {"Coolant pin", "냉각수 제어 핀을 설정합니다."},
            {"Coolant delay", "냉각수 지연 시간(ms)을 설정합니다."},
            {"Spindle type", "스핀들 유형을 선택합니다."},
            {"Number of axes", "축 개수를 설정합니다."},
            {"Pulse width", "펄스 폭(μs)을 설정합니다."},
            {"Direction delay", "방향 전환 지연(μs)을 설정합니다."},
            {"Driver current", "드라이버 전류(mA)를 설정합니다."},
            {"Driver stealthchop", "스텔스촙 모드를 설정합니다."},
            {"Driver coolstep", "쿨스텝 임계값을 설정합니다."},
            {"Driver stall", "스톨 감지 임계값을 설정합니다."},
            {"Trinamic address", "트라이내믹 드라이버 주소를 설정합니다."},
            {"Trinamic current", "트라이내믹 드라이버 전류(mA)를 설정합니다."},
        };

        /// <summary>Maps Grbl/GrblHAL setting IDs to English parameter names used as keys in DescriptionKo.</summary>
        public static readonly Dictionary<int, string> DescriptionKoKeyById = new()
        {
            // Standard Grbl settings
            { 0, "Step pulse"},
            { 1, "Step idle delay"},
            { 2, "Step pulse invert"},
            { 3, "Step direction invert"},
            { 4, "Invert step enable"},
            { 5, "Invert limit pins"},
            { 6, "Invert probe pin"},
            { 10, "Status report options"},
            { 11, "Junction deviation"},
            { 12, "Arc tolerance"},
            { 13, "Report inches"},
            { 20, "Soft limits"},
            { 21, "Hard limits"},
            { 22, "Homing cycle"},
            { 23, "Homing direction invert"},
            { 24, "Homing feed"},
            { 25, "Homing seek"},
            { 26, "Homing debounce"},
            { 27, "Homing pull-off"},
            // Per-axis ($100-$132)
            { 100, "Steps per mm"}, { 101, "Steps per mm"}, { 102, "Steps per mm"},
            { 110, "Max rate"}, { 111, "Max rate"}, { 112, "Max rate"},
            { 120, "Acceleration"}, { 121, "Acceleration"}, { 122, "Acceleration"},
            { 130, "Max travel"}, { 131, "Max travel"}, { 132, "Max travel"},
            // GrblHAL extended settings
            { 30, "Max rpm"},
            { 31, "Min rpm"},
            { 32, "Laser mode"},
            { 33, "Spindle PWM freq"},
            { 34, "Spindle PWM off value"},
            { 35, "Spindle PWM min value"},
            { 36, "Spindle PWM max value"},
            { 37, "Spindle at speed tolerance"},
            { 38, "Spindle PPR"},
            { 39, "Tool change mode"},
            { 40, "Tool change probing distance"},
            { 41, "Probe pull-off distance"},
            { 42, "Probe pin"},
            { 43, "Probe check"},
            // Per-axis GrblHAL
            { 140, "Driver current"}, { 141, "Driver current"}, { 142, "Driver current"},
            { 150, "Microsteps"}, { 151, "Microsteps"}, { 152, "Microsteps"},
            { 160, "Stallguard"}, { 161, "Stallguard"}, { 162, "Stallguard"},
            // GrblHAL driver config
            { 200, "Driver ID"}, { 201, "Driver ID"}, { 202, "Driver ID"},
            { 210, "Driver axis"}, { 211, "Driver axis"}, { 212, "Driver axis"},
        };

        public static bool IsLoaded { get { return Settings.Count > 0; } }
        public static bool ReportProbeCoordinates { get; private set; }

        public static GrblSettingDetails Get(GrblSetting key)
        {
            return Settings.Where(x => x.Id == ((int)key)).FirstOrDefault();
        }
        public static GrblSettingDetails Get(grblHALSetting key)
        {
            return Settings.Where(x => x.Id == ((int)key)).FirstOrDefault();
        }
        public static bool HasSetting(GrblSetting key)
        {
            return GetString(key) != null;
        }
        public static bool HasSetting(grblHALSetting key)
        {
            return GetString(key) != null;
        }

        public static string GetString(grblHALSetting key)
        {
            var setting = Settings.Where(x => x.Id == ((int)key)).FirstOrDefault();

            return setting != null ? setting.Value : null;
        }

        public static string GetString(GrblSetting key)
        {
            var setting = Settings.Where(x => x.Id == ((int)key)).FirstOrDefault();

            return setting != null ? setting.Value : null;
        }

        public static double GetDouble(GrblSetting key)
        {
            return dbl.Parse(GetString(key));
        }

        public static double GetDouble(grblHALSetting key)
        {
            return dbl.Parse(GetString(key));
        }

        public static int GetInteger(GrblSetting key)
        {
            int res = -1;
            var v = GetString(key);

            if (v != null)
                int.TryParse(v, out res);

            return res;
        }

        public static int GetInteger(grblHALSetting key)
        {
            int res = -1;
            var v = GetString(key);

            if (v != null)
                int.TryParse(v, out res);

            return res;
        }

        public static bool Load(GrblViewModel model)
        {
            bool? res = null;
            bool load, getExtended = !Resources.IsLegacyController && GrblInfo.IsGrblHAL && GrblInfo.Build >= 20200716;
            CancellationToken cancellationToken = new CancellationToken();

            PollGrbl.Suspend();
            model.Silent = true;

            if ((load = Settings.Count == 0) && GrblInfo.HasEnums)
            {
                new Thread(() =>
                {
                    res = WaitFor.AckResponse<string>(
                        cancellationToken,
                        response => ProcessDetail(response),
                        a => model.OnResponseReceived += a,
                        a => model.OnResponseReceived -= a,
                        1000, () => Comms.com.WriteCommand(GrblConstants.CMD_GETSETTINGSDETAILS));
                }).Start();

                while (res == null)
                    EventUtils.DoEvents();

                GrblSettingGroups.Get(model);
            }

            foreach (var response in responses)
                Settings.Add(new GrblSettingDetails(response));

            res = null;
            responses.Clear();

            new Thread(() =>
            {
                res = WaitFor.AckResponse<string>(
                    cancellationToken,
                    response => Process(response),
                    a => model.OnResponseReceived += a,
                    a => model.OnResponseReceived -= a,
                    1000, () => Comms.com.WriteCommand(getExtended ? GrblConstants.CMD_GETSETTINGS_ALL : GrblConstants.CMD_GETSETTINGS));
            }).Start();

            while (res == null)
                EventUtils.DoEvents();

            model.Silent = false;
            PollGrbl.Resume();

            if (load)
            {
                GrblSettingGroups.RemoveUnused();

                if(!GrblInfo.IsGrblHAL || !GrblInfo.HasSettingDescriptions || Resources.Locale != "en-US") try
                {
                    StreamReader file;
                    string filename = string.Format("{0}{1}setting_codes_{2}.txt",
                                                    Resources.Path,
                                                    GrblInfo.IsGrblHAL ? "hal_" : string.Empty,
                                                    Resources.Locale == "en-US" ? "en_US" : Resources.Locale);

                    file = FileUtils.OpenFile(filename);

                    if(file == null && Resources.Locale != "en-US")
                        file = FileUtils.OpenFile(filename.Replace(Resources.Locale, "en_US"));

                    if (file != null)
                    {
                        string line = file.ReadLine();

                        line = file.ReadLine(); // Skip header  

                        while (line != null)
                        {
                            string[] values = line.Split('\t');

                            if (values.Length >= 6)
                            {
                                var setting = Settings.Where(x => x.Id == int.Parse(values[0])).FirstOrDefault();

                                if (setting != null) {

                                    if(setting.Name == string.Empty)
                                    {
                                        try
                                        {
                                            setting.DataType = (GrblSettingDetails.DataTypes)Enum.Parse(typeof(GrblSettingDetails.DataTypes), values[3].ToUpperInvariant());
                                        }
                                        catch
                                        {
                                            setting.DataType = GrblSettingDetails.DataTypes.TEXT;
                                        }
                                        
                                        if (!setting.NameFromKo)
                                        {
                                            setting.Name = values[1];
                                            setting.EnglishName = values[1];
                                            if (GrblSettings.SettingNameKo.TryGetValue(setting.Name, out var koName))
                                            {
                                                setting.Name = koName;
                                                setting.NameFromKo = true;
                                            }
                                        }
                                        setting.Format = values[4];

                                        if (setting.DataType == GrblSettingDetails.DataTypes.INTEGER || setting.DataType == GrblSettingDetails.DataTypes.FLOAT)
                                        {
                                            if (!setting.UnitFromKo)
                                            {
                                                setting.Unit = values[2];
                                                if (GrblSettings.SettingUnitKo.TryGetValue(setting.Unit, out var koUnit))
                                                {
                                                    setting.Unit = koUnit;
                                                    setting.UnitFromKo = true;
                                                }
                                            }
                                        }

                                        if(values.Length > 6)
                                            setting.Min = values[6] == string.Empty ? double.NaN : dbl.Parse(values[6]);

                                        if (values.Length > 7)
                                            setting.Max = values[7] == string.Empty ? double.NaN : dbl.Parse(values[7]);
                                    }
                                    else if(Resources.Locale != "en-US")
                                    {
                                        if (!setting.NameFromKo)
                                        {
                                            setting.Name = values[1];
                                            if (string.IsNullOrEmpty(setting.EnglishName))
                                                setting.EnglishName = values[1];
                                        }

                                        if (setting.DataType == GrblSettingDetails.DataTypes.INTEGER || setting.DataType == GrblSettingDetails.DataTypes.FLOAT)
                                            if (!setting.UnitFromKo)
                                                setting.Unit = values[2];
                                    }

                                    if (!setting.DescriptionFromKo)
                                    {
                                        if (GrblSettings.DescriptionKo.TryGetValue(values[1], out var koDesc))
                                        {
                                            setting.Description = koDesc;
                                            setting.DescriptionFromKo = true;
                                        }
                                        else
                                            setting.Description = values[5].Replace("\\n", "\r\n");
                                    }
                                }
                            }
                            line = file.ReadLine();
                        }
                        file.Close();
                        file.Dispose();
                    }
                }
                catch (Exception ex)
                {
                }
            }

            if(!GrblInfo.IsGrblHAL)
                ReportProbeCoordinates = true;

            GrblInfo.OnSettingsLoaded(model);

            return IsLoaded;
        }

        public static bool Load()
        {
            return Grbl.GrblViewModel != null && Load(Grbl.GrblViewModel);
        }

        public static bool HasChanges()
        {
            var changed = Settings.Where(x => x.IsDirty);

            return changed != null && changed.Count() > 0;
        }

#if USE_ASYNC
        public static async void Save()
#else
        public static bool Save()
#endif
        {
            bool ok = true;
            var changed = Settings.Where(x => x.IsDirty);

            if (changed != null && changed.Count() > 0)
            {
                foreach (var setting in changed)
                {
#if USE_ASYNC
                    var task = Task.Run(() => Comms.com.AwaitAck(string.Format("${0}={1}", Setting.Id, Setting.Value)));
                    await await Task.WhenAny(task, Task.Delay(2500));
#else
                    Comms.com.WriteCommand(string.Format("${0}={1}", setting.Id, setting.Value));
                    Comms.com.AwaitAck();
#endif
                    setting.ClearErrors();
                    if (Comms.com.Reply.StartsWith("error:"))
                    {
                        ok = false;
                        setting.SetError(GrblErrors.GetMessage(Comms.com.Reply.Substring(6)));
                    }

                    setting.IsDirty = setting.HasErrors;
                }
            }

            return ok;
        }

        private static List<string> Export ()
        {
            List<string> exp = new List<string>();

            if (GrblInfo.IsGrblHAL)
                exp.Add("%");

            exp.Add(";");
            exp.Add("; " + DateTime.Now.ToString("yyyy-MM-ddTHH:mm"));
            exp.Add(";");
            exp.Add("; " + GrblInfo.Firmware + (GrblInfo.Identity != string.Empty ? ":" + GrblInfo.Identity : ""));
            exp.Add("; " + GrblInfo.Version);
            exp.Add("; [OPT:" + GrblInfo.Options + "]");

            if (GrblInfo.NewOptions != string.Empty)
                exp.Add("; [NEWOPT:" + GrblInfo.NewOptions + "]");

            foreach (string opt in GrblInfo.SystemInfo)
                exp.Add("; " + opt);

            exp.Add(";");

            if (GrblInfo.Identity != string.Empty)
                exp.Add(string.Format("{0}={1}", GrblConstants.CMD_GETINFO, GrblInfo.Identity));

            if (GrblStartupLines.Get())
            {
                int id = 0;
                foreach (var line in GrblStartupLines.Lines)
                {
                    exp.Add(string.Format("{0}{1}={2}", GrblConstants.CMD_GETSTARTUPLINES, id++, line));
                }
            }

            foreach (GrblSettingDetails setting in Settings)
            {
                if(!string.IsNullOrEmpty(setting.Name))
                    exp.Add(string.Format("; {0} - {1}", setting.Id, setting.Name));
                exp.Add(string.Format("${0}={1}", setting.Id, setting.Value));
            }

            if (GrblInfo.IsGrblHAL)
                exp.Add("%");

            return exp;
        }

        public static void CopyToClipboard()
        {
            if (Settings.Count > 0) try
            {
                Clipboard.SetText(string.Join("\r\n", Export().ToArray()));
            }
            catch
            {
            }
        }

        public static bool Backup(string filename)
        {
            bool ok = false;

            if (Settings.Count > 0) try
            {
                StreamWriter file = new StreamWriter(filename);
                if ((ok = file != null))
                {
                    List<string> settings = Export();

                    foreach (string s in settings)
                        file.WriteLine(s);

                    file.Close();
                }
            }
            catch (Exception e)
            {
                CNC.Core.MessageBoxBridge.Show(e.Message, "ioSender", MessageBoxButton.OK, MessageBoxImage.Exclamation);
            }

            return ok;
        }

        public static string FormatFloat(string value, string format)
        {
            float fval;
            if (float.TryParse(value, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out fval))
                value = fval.ToString(format.StartsWith(NumberFormatInfo.CurrentInfo.NegativeSign) ? format.Substring(1) : format, CultureInfo.InvariantCulture);
            return value;
        }

        private static void ProcessDetail(string data)
        {
            if (data != "ok")
            {
                string[] valuepair = data.TrimEnd(']').Split(':');

                if (valuepair.Length == 2 && valuepair[0] == "[SETTING")
                    responses.Add(valuepair[1]);
            }
        }

        private static void Process(string data)
        {
            if (data != "ok")
            {
                int id;
                string[] valuepair = data.Split('=');

                if (valuepair.Length == 2 && int.TryParse(valuepair[0].Substring(1), out id))
                {
                    switch ((GrblSetting)id)
                    {
                        case GrblSetting.HomingEnable: // TODO: remove?
                            GrblInfo.HomingEnabled = valuepair[1] != "0";
                            break;

                        case (GrblSetting)grblHALSetting.EnableLegacyRTCommands: // TODO: remove!
                            GrblInfo.UseLegacyRTCommands = valuepair[1] != "0";
                            break;

                        case (GrblSetting)grblHALSetting.JogStepDistance:
                            GrblInfo.HasFirmwareJog = true;
                            break;

                        case GrblSetting.StatusReportMask:
                            {
                                if (String.IsNullOrEmpty(valuepair[1])) // FluidNC workaround
                                    valuepair[1] = "0";                 // for missing parameter value
                                int value;
                                if (int.TryParse(valuepair[1], out value))
                                {
                                    Grbl.GrblViewModel.IsParserStateLive = (value & (1 << 9)) != 0;
                                    GrblInfo.UseLinenumbers = (value & (1 << 2)) != 0;
                                    GrblInfo.ReportProbeResult = ReportProbeCoordinates = (value & (1 << 7)) != 0;
                                    GrblInfo.HasSimpleProbeProtect = (value & (1 << 11)) != 0;
                                }
                            }
                            break;
                    }

                    var setting = Settings.Where(x => x.Id == id).FirstOrDefault();

                    if (setting == null)
                    {
                        Action<GrblSettingDetails> addMethod = Settings.Add;
                        setting = new GrblSettingDetails(id.ToString() + "|0||||||");
                        Application.Current.Dispatcher.BeginInvoke(addMethod, setting);
                    }

                    setting.Value = valuepair[1];
                    setting.Silent = setting.IsDirty = false;
                }
            }
        }
    }

    public class PollGrbl
    {
        System.Timers.Timer pollTimer = null;

        private byte RTCommand = GrblConstants.CMD_STATUS_REPORT_ALL;

        internal static bool suspend = false;

        internal static void Suspend()
        {
            suspend = true;
            if (Comms.com != null)
                Comms.com.PurgeQueue();
        }

        internal static void Resume()
        {
            suspend = false;
        }

        public void Run()
        {
            pollTimer = new System.Timers.Timer();
            pollTimer.Elapsed += new System.Timers.ElapsedEventHandler(pollTimer_Elapsed);
            //  this.pollTimer.SynchronizingObject = this;
        }

        public bool IsEnabled { get { return pollTimer.Enabled; } }

        public void SetState(int PollInterval)
        {
            if (PollInterval != 0)
            {
                suspend = false;
                if(pollTimer.Enabled)
                    pollTimer.Stop();
                pollTimer.Interval = PollInterval;
                pollTimer.Start();
                RTCommand = GrblConstants.CMD_STATUS_REPORT_ALL;
            }
            else
                pollTimer.Stop();
        }

        void pollTimer_Elapsed(object sender, System.Timers.ElapsedEventArgs e)
        {
            if(!suspend && Comms.com != null)
                Comms.com.WriteByte(RTCommand);

            if (RTCommand == GrblConstants.CMD_STATUS_REPORT_ALL)
                RTCommand = GrblLegacy.ConvertRTCommand(GrblConstants.CMD_STATUS_REPORT);
        }
    }

    public static class GrblLegacy
    {
        public static byte ConvertRTCommand(byte cmd)
        {
            if (GrblInfo.UseLegacyRTCommands) switch (cmd)
            {
                case GrblConstants.CMD_STATUS_REPORT_ALL:
                    cmd = (byte)GrblConstants.CMD_STATUS_REPORT_LEGACY[0];
                    break;

                case GrblConstants.CMD_STATUS_REPORT:
                    cmd = (byte)GrblConstants.CMD_STATUS_REPORT_LEGACY[0];
                    break;

                case GrblConstants.CMD_CYCLE_START:
                    cmd = (byte)GrblConstants.CMD_CYCLE_START_LEGACY[0];
                    break;

                case GrblConstants.CMD_FEED_HOLD:
                    cmd = (byte)GrblConstants.CMD_FEED_HOLD_LEGACY[0];
                    break;
            }

            return cmd;
        }
    }

    public static class JobTimer
    {
        private static bool paused = false;
        private static Stopwatch stopWatch = new Stopwatch();

        public static bool IsRunning { get { return stopWatch.IsRunning || paused; } }

        public static bool IsPaused { get { return paused; } }

        public static bool Pause
        {
            get
            {
                return paused;
            }
            set
            {
                if (IsRunning)
                {
                    if ((paused = value))
                        stopWatch.Stop();
                    else
                        stopWatch.Start();
                }
            }
        }

        public static string RunTime
        {
            get
            {
                return IsRunning ? string.Format("{0:00}:{1:00}:{2:00}", stopWatch.Elapsed.Hours, stopWatch.Elapsed.Minutes, stopWatch.Elapsed.Seconds)
                                 : "00:00:00";
            }
        }

        public static void Start()
        {
            paused = false;
            stopWatch.Reset();
            stopWatch.Start();
        }

        public static void Stop()
        {
            paused = false;
            stopWatch.Stop();
        }
    }
}
