/*
 * AxisMotionProfileViewModel.cs - part of GrblPilot UI library
 *
 * Idealized trapezoidal/triangular velocity and acceleration profile calculator +
 * animation controller for the unified Axes & Motors settings page.
 */

using System.Diagnostics;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace GrblPilot.UI.Features.Settings;

/// <summary>Represents one selectable axis tab header (X, Y, Z, A, B, C).</summary>
public partial class AxisTabItemViewModel : ObservableObject
{
    public AxisTabItemViewModel(int axisIndex, string letter)
    {
        AxisIndex = axisIndex;
        Letter = letter;
        AutomationId = $"settings.axis.tab.{letter.ToLowerInvariant()}";
    }

    public int AxisIndex { get; }
    public string Letter { get; }
    public string AutomationId { get; }

    [ObservableProperty]
    private bool _hasDirty;

    [ObservableProperty]
    private bool _isSelected;
}

/// <summary>
/// Computes and animates an ideal constant-acceleration (trapezoidal or triangular) motion
/// profile from a single axis's grblHAL settings (<c>$100/$110/$120/$130/$140/$150</c>).
/// </summary>
/// <remarks>
/// This model intentionally excludes S-curve/jerk limits, junction deviation (<c>$11</c>),
/// motor torque curves, inductance, supply voltage, inertia, and friction. It is strictly a
/// theoretical preview for comparing settings and step pulse rates.
/// </remarks>
public partial class AxisMotionProfileViewModel : ObservableObject, IDisposable
{
    public const double PlotWidth = 680.0;
    public const double PlotHeight = 148.0;
    public const double PadLeft = 48.0;
    public const double PadRight = 18.0;
    public const double PadTop = 16.0;
    public const double PadBottom = 22.0;

    private const double UsableWidth = PlotWidth - PadLeft - PadRight;
    private const double UsableHeight = PlotHeight - PadTop - PadBottom;
    private const double BaselineY = PadTop + UsableHeight;
    private const double MidlineY = PadTop + UsableHeight * 0.5;
    private const double TrackWidth = 280.0;
    private const double FullStepsPerRevolution = 200.0;

    private readonly Func<string, string, string> _localize;
    private readonly SynchronizationContext? _syncContext;
    private readonly Timer _timer;
    private readonly Stopwatch _clock = new();
    private long _lastElapsedTicks;
    private bool _disposed;

    public AxisMotionProfileViewModel(Func<string, string, string>? localize = null)
    {
        _localize = localize ?? ((_, fallback) => fallback);
        _syncContext = SynchronizationContext.Current;
        _timer = new Timer(OnTimerTick, null, Timeout.Infinite, Timeout.Infinite);
        Recompute();
    }

    // ── Active axis parameters ──────────────────────────

    [ObservableProperty]
    private int _axisIndex;

    [ObservableProperty]
    private string _axisLetter = "X";

    [ObservableProperty]
    private double _stepsPerMm;

    [ObservableProperty]
    private double _maxRateMmMin;

    [ObservableProperty]
    private double _acceleration;

    [ObservableProperty]
    private double _maxTravelMm;

    [ObservableProperty]
    private double _motorCurrentMa;

    [ObservableProperty]
    private double _microsteps;

    [ObservableProperty]
    private string _testDistanceText = "100";

    [ObservableProperty]
    private double _testDistanceMm = 100.0;

    // ── Computed profile summary ────────────────────────

    [ObservableProperty]
    private bool _isValid;

    [ObservableProperty]
    private bool _isTriangular;

    [ObservableProperty]
    private double _accelTime;

    [ObservableProperty]
    private double _cruiseTime;

    [ObservableProperty]
    private double _decelTime;

    [ObservableProperty]
    private double _totalTime;

    [ObservableProperty]
    private double _peakVelocityMmS;

    [ObservableProperty]
    private double _peakStepRateHz;

    [ObservableProperty]
    private string _profileShapeText = string.Empty;

    [ObservableProperty]
    private string _invalidMessage = string.Empty;

    // ── Graph geometry strings (InvariantCulture "x,y ...") ─

    [ObservableProperty]
    private string _velocityLinePoints = string.Empty;

    [ObservableProperty]
    private string _velocityFillPoints = string.Empty;

    [ObservableProperty]
    private string _accelerationLinePoints = string.Empty;

    [ObservableProperty]
    private string _maxRateAxisLabel = "0";

    [ObservableProperty]
    private string _totalTimeAxisLabel = "0 s";

    [ObservableProperty]
    private string _accelAxisLabel = "±0";

    [ObservableProperty]
    private string _peakSummaryText = string.Empty;

    // ── Animation state & controls ──────────────────────

    [ObservableProperty]
    private bool _isPlaying;

    [ObservableProperty]
    private bool _isLooping = true;

    [ObservableProperty]
    private double _playbackSpeed = 1.0;

    [ObservableProperty]
    private double _currentTime;

    [ObservableProperty]
    private double _currentVelocityMmS;

    [ObservableProperty]
    private double _currentAcceleration;

    [ObservableProperty]
    private double _currentPositionMm;

    [ObservableProperty]
    private double _currentStepRateHz;

    [ObservableProperty]
    private double _motorShaftAngleDeg;

    [ObservableProperty]
    private double _playheadX = PadLeft;

    [ObservableProperty]
    private double _playheadDotY = BaselineY;

    [ObservableProperty]
    private double _carriageX;

    [ObservableProperty]
    private double _progressFraction;

    // ── Formatted live readouts ─────────────────────────

    public string CurrentTimeText =>
        TotalTime > 0
            ? $"{CurrentTime.ToString("0.00", CultureInfo.InvariantCulture)} / {TotalTime.ToString("0.00", CultureInfo.InvariantCulture)} s"
            : "0.00 / 0.00 s";

    public string CurrentVelocityText =>
        $"{CurrentVelocityMmS.ToString("0.0", CultureInfo.InvariantCulture)} mm/s  ({(CurrentVelocityMmS * 60.0).ToString("0", CultureInfo.InvariantCulture)} mm/min)";

    public string CurrentAccelText
    {
        get
        {
            string sign = CurrentAcceleration > 0.01 ? "+" : string.Empty;
            return $"{sign}{CurrentAcceleration.ToString("0", CultureInfo.InvariantCulture)} mm/s²";
        }
    }

    public string CurrentPositionText =>
        $"{CurrentPositionMm.ToString("0.0", CultureInfo.InvariantCulture)} / {TestDistanceMm.ToString("0.#", CultureInfo.InvariantCulture)} mm";

    public string CurrentStepRateText =>
        StepsPerMm > 0
            ? $"{(CurrentStepRateHz / 1000.0).ToString("0.00", CultureInfo.InvariantCulture)} kHz"
            : "—";

    public string MotorCurrentBadgeText =>
        MotorCurrentMa > 0
            ? $"{MotorCurrentMa.ToString("0", CultureInfo.InvariantCulture)} mA"
            : "—";

    public string MicrostepsBadgeText =>
        Microsteps > 0
            ? $"1/{Microsteps.ToString("0", CultureInfo.InvariantCulture)}"
            : "—";

    public string PlayPauseLabel =>
        IsPlaying
            ? _localize("Settings_Graph_Pause", "Pause")
            : _localize("Settings_Graph_Play", "Play");

    public bool IsSpeedQuarter => Math.Abs(PlaybackSpeed - 0.25) < 0.01;
    public bool IsSpeedHalf => Math.Abs(PlaybackSpeed - 0.5) < 0.01;
    public bool IsSpeedNormal => Math.Abs(PlaybackSpeed - 1.0) < 0.01;

    partial void OnTestDistanceTextChanged(string value)
    {
        if (TryParsePositive(value, out double parsed))
        {
            TestDistanceMm = parsed;
            Recompute();
        }
    }

    partial void OnCurrentTimeChanged(double value)
    {
        double clamped = TotalTime > 0 ? Math.Clamp(value, 0.0, TotalTime) : 0.0;
        if (Math.Abs(clamped - value) > 1e-9)
        {
            CurrentTime = clamped;
            return;
        }

        EvaluateAt(clamped);
    }

    partial void OnIsPlayingChanged(bool value)
    {
        OnPropertyChanged(nameof(PlayPauseLabel));
        if (value)
        {
            if (IsValid && TotalTime > 0)
            {
                if (CurrentTime >= TotalTime - 1e-4)
                    CurrentTime = 0;

                _clock.Restart();
                _lastElapsedTicks = 0;
                _timer.Change(30, 30);
            }
            else
            {
                IsPlaying = false;
            }
        }
        else
        {
            _timer.Change(Timeout.Infinite, Timeout.Infinite);
            _clock.Stop();
        }
    }

    partial void OnPlaybackSpeedChanged(double value)
    {
        OnPropertyChanged(nameof(IsSpeedQuarter));
        OnPropertyChanged(nameof(IsSpeedHalf));
        OnPropertyChanged(nameof(IsSpeedNormal));
    }

    /// <summary>Updates all axis parameters from the current settings table and recomputes the graph.</summary>
    public void UpdateFromAxisSettings(
        int axisIndex,
        string axisLetter,
        double stepsPerMm,
        double maxRateMmMin,
        double acceleration,
        double maxTravelMm,
        double motorCurrentMa,
        double microsteps,
        bool resetDistanceToAxis = false)
    {
        AxisIndex = axisIndex;
        AxisLetter = axisLetter;
        StepsPerMm = Math.Max(0, stepsPerMm);
        MaxRateMmMin = Math.Max(0, maxRateMmMin);
        Acceleration = Math.Max(0, acceleration);
        MaxTravelMm = Math.Max(0, maxTravelMm);
        MotorCurrentMa = Math.Max(0, motorCurrentMa);
        Microsteps = Math.Max(0, microsteps);

        if (resetDistanceToAxis)
        {
            double defaultDist = MaxTravelMm > 0 ? Math.Min(MaxTravelMm, 100.0) : 100.0;
            TestDistanceMm = defaultDist;
            TestDistanceText = defaultDist.ToString("0.#", CultureInfo.InvariantCulture);
            CurrentTime = 0;
        }

        OnPropertyChanged(nameof(MotorCurrentBadgeText));
        OnPropertyChanged(nameof(MicrostepsBadgeText));
        Recompute();
    }

    /// <summary>Refreshes localized labels after a culture switch.</summary>
    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(PlayPauseLabel));
        Recompute();
    }

    [RelayCommand]
    private void TogglePlay()
    {
        if (!IsValid || TotalTime <= 0)
            return;

        IsPlaying = !IsPlaying;
    }

    [RelayCommand]
    private void ResetAnimation()
    {
        IsPlaying = false;
        CurrentTime = 0;
    }

    [RelayCommand]
    private void SetPlaybackSpeed(string speedText)
    {
        if (double.TryParse(speedText, NumberStyles.Float, CultureInfo.InvariantCulture, out double speed) && speed > 0)
            PlaybackSpeed = speed;
    }

    [RelayCommand]
    private void SetDistancePreset(string preset)
    {
        if (string.Equals(preset, "max", StringComparison.OrdinalIgnoreCase))
        {
            if (MaxTravelMm > 0)
                TestDistanceText = MaxTravelMm.ToString("0.#", CultureInfo.InvariantCulture);
            return;
        }

        if (TryParsePositive(preset, out double dist))
            TestDistanceText = dist.ToString("0.#", CultureInfo.InvariantCulture);
    }

    /// <summary>Deterministically advances the animation clock (used by timer and unit tests).</summary>
    public void AdvanceBy(double realDeltaSeconds)
    {
        if (!IsPlaying || !IsValid || TotalTime <= 0 || realDeltaSeconds <= 0)
            return;

        double next = CurrentTime + realDeltaSeconds * PlaybackSpeed;
        if (next >= TotalTime)
        {
            if (IsLooping)
            {
                CurrentTime = next % TotalTime;
            }
            else
            {
                CurrentTime = TotalTime;
                IsPlaying = false;
            }
        }
        else
        {
            CurrentTime = next;
        }
    }

    private void OnTimerTick(object? state)
    {
        if (_disposed || !IsPlaying)
            return;

        long now = _clock.ElapsedTicks;
        double delta = (now - _lastElapsedTicks) / (double)Stopwatch.Frequency;
        _lastElapsedTicks = now;
        if (delta <= 0 || delta > 0.25)
            delta = 0.03;

        if (_syncContext is not null)
            _syncContext.Post(_ => AdvanceBy(delta), null);
        else
            AdvanceBy(delta);
    }

    private void Recompute()
    {
        double vMax = MaxRateMmMin / 60.0;
        double a = Acceleration;
        double d = TestDistanceMm;

        if (vMax <= 0 || a <= 0 || d <= 0)
        {
            IsValid = false;
            IsPlaying = false;
            TotalTime = 0;
            AccelTime = 0;
            CruiseTime = 0;
            DecelTime = 0;
            PeakVelocityMmS = 0;
            PeakStepRateHz = 0;
            VelocityLinePoints = string.Empty;
            VelocityFillPoints = string.Empty;
            AccelerationLinePoints = string.Empty;
            ProfileShapeText = string.Empty;
            PeakSummaryText = string.Empty;
            MaxRateAxisLabel = "0";
            TotalTimeAxisLabel = "0 s";
            AccelAxisLabel = "±0";
            InvalidMessage = _localize(
                "Settings_Graph_Invalid",
                "Enter positive max rate, acceleration, and test distance values to preview the motion profile.");
            EvaluateAt(0);
            return;
        }

        IsValid = true;
        InvalidMessage = string.Empty;

        double tAccelFull = vMax / a;
        double dAccelFull = 0.5 * a * tAccelFull * tAccelFull;

        if (d >= 2.0 * dAccelFull)
        {
            IsTriangular = false;
            AccelTime = tAccelFull;
            CruiseTime = (d - 2.0 * dAccelFull) / vMax;
            DecelTime = tAccelFull;
            PeakVelocityMmS = vMax;
        }
        else
        {
            IsTriangular = true;
            AccelTime = Math.Sqrt(d / a);
            CruiseTime = 0.0;
            DecelTime = AccelTime;
            PeakVelocityMmS = a * AccelTime;
        }

        TotalTime = AccelTime + CruiseTime + DecelTime;
        PeakStepRateHz = PeakVelocityMmS * StepsPerMm;

        ProfileShapeText = IsTriangular
            ? _localize("Settings_Graph_Shape_Triangular", "Triangular (max rate not reached)")
            : _localize("Settings_Graph_Shape_Trapezoidal", "Trapezoidal");

        MaxRateAxisLabel = $"{PeakVelocityMmS.ToString("0.#", CultureInfo.InvariantCulture)}";
        TotalTimeAxisLabel = $"{TotalTime.ToString("0.00", CultureInfo.InvariantCulture)} s";
        AccelAxisLabel = $"±{a.ToString("0", CultureInfo.InvariantCulture)}";

        string peakStepsPart = StepsPerMm > 0
            ? $" · {(PeakStepRateHz / 1000.0).ToString("0.00", CultureInfo.InvariantCulture)} kHz"
            : string.Empty;
        PeakSummaryText =
            $"{PeakVelocityMmS.ToString("0.0", CultureInfo.InvariantCulture)} mm/s ({(PeakVelocityMmS * 60.0).ToString("0", CultureInfo.InvariantCulture)} mm/min){peakStepsPart}";

        BuildChartPolylines();

        if (CurrentTime > TotalTime)
            CurrentTime = TotalTime;
        EvaluateAt(CurrentTime);
    }

    private void BuildChartPolylines()
    {
        if (!IsValid || TotalTime <= 0 || PeakVelocityMmS <= 0)
            return;

        double x0 = PadLeft;
        double x1 = PadLeft + (AccelTime / TotalTime) * UsableWidth;
        double x2 = PadLeft + ((AccelTime + CruiseTime) / TotalTime) * UsableWidth;
        double x3 = PadLeft + UsableWidth;

        double yZero = BaselineY;
        double yPeak = PadTop;

        VelocityLinePoints = IsTriangular
            ? $"{Fmt(x0)},{Fmt(yZero)} {Fmt(x1)},{Fmt(yPeak)} {Fmt(x3)},{Fmt(yZero)}"
            : $"{Fmt(x0)},{Fmt(yZero)} {Fmt(x1)},{Fmt(yPeak)} {Fmt(x2)},{Fmt(yPeak)} {Fmt(x3)},{Fmt(yZero)}";

        VelocityFillPoints = IsTriangular
            ? $"{Fmt(x0)},{Fmt(yZero)} {Fmt(x1)},{Fmt(yPeak)} {Fmt(x3)},{Fmt(yZero)}"
            : $"{Fmt(x0)},{Fmt(yZero)} {Fmt(x1)},{Fmt(yPeak)} {Fmt(x2)},{Fmt(yPeak)} {Fmt(x3)},{Fmt(yZero)}";

        // Acceleration step curve scaled around midline (±a occupies ~72% of half height)
        double amp = UsableHeight * 0.36;
        double yPos = MidlineY - amp;
        double yNeg = MidlineY + amp;

        AccelerationLinePoints = IsTriangular
            ? $"{Fmt(x0)},{Fmt(MidlineY)} {Fmt(x0)},{Fmt(yPos)} {Fmt(x1)},{Fmt(yPos)} {Fmt(x1)},{Fmt(yNeg)} {Fmt(x3)},{Fmt(yNeg)} {Fmt(x3)},{Fmt(MidlineY)}"
            : $"{Fmt(x0)},{Fmt(MidlineY)} {Fmt(x0)},{Fmt(yPos)} {Fmt(x1)},{Fmt(yPos)} {Fmt(x1)},{Fmt(MidlineY)} {Fmt(x2)},{Fmt(MidlineY)} {Fmt(x2)},{Fmt(yNeg)} {Fmt(x3)},{Fmt(yNeg)} {Fmt(x3)},{Fmt(MidlineY)}";
    }

    private void EvaluateAt(double t)
    {
        if (!IsValid || TotalTime <= 0 || PeakVelocityMmS <= 0)
        {
            CurrentVelocityMmS = 0;
            CurrentAcceleration = 0;
            CurrentPositionMm = 0;
            CurrentStepRateHz = 0;
            MotorShaftAngleDeg = 0;
            PlayheadX = PadLeft;
            PlayheadDotY = BaselineY;
            CarriageX = 0;
            ProgressFraction = 0;
            NotifyReadouts();
            return;
        }

        double a = Acceleration;
        double v;
        double acc;
        double pos;

        if (t <= AccelTime)
        {
            v = a * t;
            acc = a;
            pos = 0.5 * a * t * t;
        }
        else if (t <= AccelTime + CruiseTime)
        {
            double tc = t - AccelTime;
            v = PeakVelocityMmS;
            acc = 0.0;
            pos = 0.5 * a * AccelTime * AccelTime + PeakVelocityMmS * tc;
        }
        else
        {
            double td = Math.Clamp(t - AccelTime - CruiseTime, 0.0, DecelTime);
            double remain = Math.Max(0.0, DecelTime - td);
            v = Math.Max(0.0, PeakVelocityMmS - a * td);
            acc = t >= TotalTime ? 0.0 : -a;
            pos = TestDistanceMm - 0.5 * a * remain * remain;
        }

        pos = Math.Clamp(pos, 0.0, TestDistanceMm);
        CurrentVelocityMmS = v;
        CurrentAcceleration = acc;
        CurrentPositionMm = pos;
        CurrentStepRateHz = v * StepsPerMm;

        double stepsPerRev = FullStepsPerRevolution * (Microsteps > 0 ? Microsteps : 16.0);
        if (StepsPerMm > 0)
            MotorShaftAngleDeg = (pos * StepsPerMm / stepsPerRev) * 360.0 % 360.0;
        else
            MotorShaftAngleDeg = (pos / 5.0) * 360.0 % 360.0;

        double tFrac = Math.Clamp(t / TotalTime, 0.0, 1.0);
        double vFrac = Math.Clamp(v / PeakVelocityMmS, 0.0, 1.0);
        double pFrac = TestDistanceMm > 0 ? Math.Clamp(pos / TestDistanceMm, 0.0, 1.0) : 0.0;

        PlayheadX = PadLeft + tFrac * UsableWidth;
        PlayheadDotY = BaselineY - vFrac * UsableHeight;
        CarriageX = pFrac * TrackWidth;
        ProgressFraction = pFrac;

        NotifyReadouts();
    }

    private void NotifyReadouts()
    {
        OnPropertyChanged(nameof(CurrentTimeText));
        OnPropertyChanged(nameof(CurrentVelocityText));
        OnPropertyChanged(nameof(CurrentAccelText));
        OnPropertyChanged(nameof(CurrentPositionText));
        OnPropertyChanged(nameof(CurrentStepRateText));
    }

    private static bool TryParsePositive(string? text, out double value)
    {
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && value > 0)
            return true;

        value = 0;
        return false;
    }

    private static string Fmt(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _timer.Dispose();
    }
}
