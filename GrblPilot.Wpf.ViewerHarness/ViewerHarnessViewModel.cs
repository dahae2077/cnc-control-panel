/*
 * ViewerHarnessViewModel.cs - part of the GrblPilot viewer harness
 *
 * Drives the real GCodeViewerViewModel from a standalone window: inject a program, stream it line by
 * line the way a running job does, report where the machine stands after each line, and read the
 * numbers the viewer works with — including the frame counter, which is what tells a slow repaint
 * apart from a frozen window.
 *
 * v0.02 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Text;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.Core.GCode.Tokens;
using GrblPilot.Core.GCode.Viewer;
using GrblPilot.Core.Job;
using GrblPilot.UI.Features.Viewer;

namespace GrblPilot.Wpf.ViewerHarness;

/// <summary>
/// The harness panel. Everything it shows is a real number from the real viewer (docs/project-status.md
/// §3.9): when a job "stops", the FPS meter and the line counter together say whether the window froze
/// or the controller was just slow.
/// </summary>
public sealed partial class ViewerHarnessViewModel : ObservableObject, IDisposable
{
    private static readonly int[] PresetSizes = [1_000, 10_000, 50_000];

    private readonly ScriptedJobRunner _runner;
    private readonly ScriptedCommunicationStream _stream;
    private readonly DispatcherTimer _timer;
    private long _frames;
    private long _framesAtLastSample;
    private TimeSpan _lastSample;
    private double _lowestFramesPerSecond = double.MaxValue;
    private double _framesPerSecondSum;
    private int _fpsSamples;

    /// <summary>Path segment the scripted machine is standing at the end of; -1 before the first.</summary>
    private int _positionSegment = -1;

    /// <summary>The viewer under test.</summary>
    public GCodeViewerViewModel Viewer { get; }

    /// <summary>Wires the panel to the viewer and the scripted controller.</summary>
    public ViewerHarnessViewModel(GCodeViewerViewModel viewer, ScriptedJobRunner runner,
                                  ScriptedCommunicationStream stream)
    {
        Viewer = viewer;
        _runner = runner;
        _stream = stream;

        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(50), DispatcherPriority.Background, OnTick, Dispatcher.CurrentDispatcher);
        GcodeText = SampleProgram;
        LinesPerSecond = 20;

        _runner.LineCompleted += (_, line) => CurrentLine = line;
        _runner.StateChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(JobState));
            OnPropertyChanged(nameof(IsAdvanced));
        };

        InjectCommand.Execute(null);
    }

    /// <summary>The program waiting to be injected.</summary>
    [ObservableProperty]
    private string _gcodeText = string.Empty;

    /// <summary>How many lines a second the scripted job reports as done.</summary>
    [ObservableProperty]
    private int _linesPerSecond = 20;

    /// <summary>Line the scripted controller is on.</summary>
    [ObservableProperty]
    private int _currentLine;

    /// <summary>Renders the UI has painted since the app started.</summary>
    [ObservableProperty]
    private long _frameCount;

    /// <summary>Frames a second, sampled once a second.</summary>
    [ObservableProperty]
    private double _framesPerSecond;

    /// <summary>Lowest one-second sample so far — the number a long move hurts first.</summary>
    [ObservableProperty]
    private double _minimumFramesPerSecond;

    /// <summary>Average of the one-second samples.</summary>
    [ObservableProperty]
    private double _averageFramesPerSecond;

    /// <summary>State of the scripted job.</summary>
    public string JobState => _runner.State.ToString();

    /// <summary>Lines in the injected program.</summary>
    public int TotalLines => _runner.TotalLines;

    /// <summary>The scripted job runs while this is true.</summary>
    public bool IsAdvanced => _runner.State is GrblPilot.Core.Job.JobState.Running;

    /// <summary>Forgets the frame samples, so a measurement starts from the injection.</summary>
    public void ResetFrameStatistics()
    {
        _lowestFramesPerSecond = double.MaxValue;
        _framesPerSecondSum = 0;
        _fpsSamples = 0;
        MinimumFramesPerSecond = 0;
        AverageFramesPerSecond = 0;
    }

    /// <summary>What the inject button does: build the program from the text box.</summary>
    [RelayCommand]
    private void Inject()
    {
        StopTimer();
        _positionSegment = -1;
        _runner.Publish(SplitLines(GcodeText));
        CurrentLine = 0;
        OnPropertyChanged(nameof(TotalLines));
    }

    /// <summary>Generate a synthetic program of <paramref name="lines"/> cutting moves.</summary>
    [RelayCommand]
    private void Generate(int lines)
    {
        var text = new StringBuilder();
        text.AppendLine("(harness program)").AppendLine("G21").AppendLine("G90").AppendLine("G0 X0 Y0 Z5");

        for (int i = 0; i < lines; i++)
            text.AppendLine($"G1 X{(i % 400) * 0.25} Y{i / 400 * 0.25} Z{(i % 2 == 0 ? -1 : -0.5)} F400");

        text.AppendLine("G0 Z10").AppendLine("M2");

        GcodeText = text.ToString();
        InjectCommand.Execute(null);
    }

    /// <summary>Inject a thousand lines.</summary>
    [RelayCommand]
    private void GenerateSmall() => Generate(PresetSizes[0]);

    /// <summary>Inject ten thousand lines.</summary>
    [RelayCommand]
    private void GenerateMedium() => Generate(PresetSizes[1]);

    /// <summary>Inject fifty thousand lines.</summary>
    [RelayCommand]
    private void GenerateLarge() => Generate(PresetSizes[2]);

    /// <summary>Start the scripted job; the timer reports lines from here.</summary>
    [RelayCommand]
    private void Start()
    {
        _positionSegment = -1;
        ReportProgramStart();

        _ = _runner.StartAsync();
        _timer.Interval = TickInterval();
        _timer.Start();
    }

    /// <summary>Hold the scripted job.</summary>
    [RelayCommand]
    private void Pause()
    {
        StopTimer();
        _ = _runner.PauseAsync();
    }

    /// <summary>Stop the scripted job.</summary>
    [RelayCommand]
    private void Stop()
    {
        StopTimer();
        _ = _runner.StopAsync();
        CurrentLine = 0;
        _positionSegment = -1;
    }

    /// <summary>Report one line as done (the smallest step a running job makes).</summary>
    [RelayCommand]
    private void Step()
    {
        CurrentLine = _runner.Advance(1);
        ReportMachinePosition(CurrentLine);
    }

    /// <summary>Report a hundred lines as done, in one burst.</summary>
    [RelayCommand]
    private void StepBurst()
    {
        CurrentLine = _runner.Advance(100);
        ReportMachinePosition(CurrentLine);
    }

    /// <summary>Park on a manual tool change (`M6`) without streaming anything.</summary>
    [RelayCommand]
    private void ToolChange()
    {
        StopTimer();
        _runner.AwaitToolChange();
    }

    private bool _linkSilent;

    /// <summary>
    /// Pretend the controller stopped answering (and answer again on the next press), so the "no
    /// response from controller" line the status bar shows can be seen without unplugging anything.
    /// </summary>
    [RelayCommand]
    private void ToggleLinkSilence()
    {
        _linkSilent = !_linkSilent;
        _runner.ReportSilence(_linkSilent ? 12 : 0);
    }

    /// <summary>
    /// Hold the scripted job still for 15 seconds while it keeps looking "running" — which is what a
    /// controller does while it executes a long move with a full planner buffer. Watch the line counter
    /// stop while the frame counter keeps climbing: that difference is the whole diagnosis.
    /// </summary>
    /// <remarks>
    /// The machine stops reporting with it (the timer is what reports lines and positions), which is
    /// what the 15-second silence button in the viewer docs is about: the tool marker stops moving
    /// because nothing says it moved.
    /// </remarks>
    [RelayCommand]
    private async Task SimulateLongMoveAsync()
    {
        StopTimer();

        await Task.Delay(TimeSpan.FromSeconds(15));

        if (_runner.State is GrblPilot.Core.Job.JobState.Running)
            Start();
    }

    /// <summary>
    /// Called by the window once per painted frame. The count is sampled every second into
    /// <see cref="FramesPerSecond"/>: a number that drops to zero is a window that stopped painting,
    /// which is what a frozen UI looks like from the outside.
    /// </summary>
    public void RecordFrame(TimeSpan frameTime)
    {
        _frames++;
        FrameCount = _frames;

        TimeSpan elapsed = frameTime - _lastSample;
        if (elapsed < TimeSpan.FromSeconds(1))
            return;

        double fps = (_frames - _framesAtLastSample) / elapsed.TotalSeconds;

        FramesPerSecond = fps;
        _framesAtLastSample = _frames;
        _lastSample = frameTime;

        _fpsSamples++;
        _framesPerSecondSum += fps;
        AverageFramesPerSecond = _framesPerSecondSum / _fpsSamples;

        if (fps < _lowestFramesPerSecond)
            MinimumFramesPerSecond = _lowestFramesPerSecond = fps;
    }

    private void OnTick(object? sender, EventArgs e)
    {
        CurrentLine = _runner.Advance(1);
        ReportMachinePosition(CurrentLine);

        if (_runner.State is GrblPilot.Core.Job.JobState.Completed)
            StopTimer();
    }

    /// <summary>
    /// Put the scripted machine where the controller would be after the given line: at the end of
    /// the last move that line made. The harness only knows "line N is done", and this is the same
    /// information a real controller turns into the position it reports.
    /// </summary>
    private void ReportMachinePosition(int line)
    {
        ToolpathGeometry geometry = Viewer.Geometry;

        if (geometry.IsEmpty)
            return;

        int segment = Math.Max(0, _positionSegment);

        while (segment + 1 < geometry.SegmentCount && geometry.LineNumbers[segment + 1] <= line)
            segment++;

        // The line has not produced a move yet (it is a modal or comment block, or the program has
        // not got that far): a controller would still be standing where it was.
        if (geometry.LineNumbers[segment] > line)
            return;

        _positionSegment = segment;
        _stream.Report(geometry.EndOf(segment));
    }

    /// <summary>Report the start of the program, so the marker begins at the first move.</summary>
    private void ReportProgramStart()
    {
        ToolpathGeometry geometry = Viewer.Geometry;

        if (!geometry.IsEmpty)
            _stream.Report(geometry.StartOf(0));
    }

    private TimeSpan TickInterval() =>
        TimeSpan.FromMilliseconds(Math.Max(1, 1000 / Math.Max(1, LinesPerSecond)));

    private void StopTimer() => _timer.Stop();

    private static IReadOnlyList<string> SplitLines(string text) =>
        text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

    private const string SampleProgram = """
        (viewer harness sample)
        G21
        G90
        G0 X0 Y0 Z5
        G1 X0 Y0 Z-1 F400
        G1 X10 Y0 Z-1
        G1 X10 Y10 Z-1
        G1 X0 Y10 Z-1
        G1 X0 Y0 Z-1
        G0 Z5
        M2
        """;

    /// <inheritdoc />
    public void Dispose()
    {
        _timer.Stop();
        Viewer.Dispose();
    }
}
