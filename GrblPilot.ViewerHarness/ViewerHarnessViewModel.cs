/*
 * ViewerHarnessViewModel.cs - part of the GrblPilot viewer harness
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Text;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.UI.Features.Viewer;

namespace GrblPilot.ViewerHarness;

/// <summary>
/// Drives the real <see cref="GCodeViewerViewModel" /> from a standalone window: inject a program,
/// stream it line by line the way a running job does, and read the numbers the viewer works with —
/// including the frame counter, which is what tells a slow repaint apart from a frozen window.
/// </summary>
public sealed partial class ViewerHarnessViewModel : ObservableObject, IDisposable
{
    private static readonly int[] PresetSizes = [1_000, 10_000, 50_000];

    private readonly ScriptedJobRunner _runner;
    private readonly DispatcherTimer _timer;
    private long _frames;
    private long _framesAtLastSample;
    private TimeSpan _lastSample;

    /// <summary>The viewer under test.</summary>
    public GCodeViewerViewModel Viewer { get; }

    public ViewerHarnessViewModel(GCodeViewerViewModel viewer, ScriptedJobRunner runner)
    {
        Viewer = viewer;
        _runner = runner;

        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(50), DispatcherPriority.Background, OnTick);
        GcodeText = SampleProgram;

        _runner.LineCompleted += (_, line) => CurrentLine = line;
        _runner.StateChanged += (_, state) =>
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

    public string JobState => _runner.State.ToString();

    public int TotalLines => _runner.TotalLines;

    public int Lines => _runner.TotalLines;

    /// <summary>The scripted job runs while this is true.</summary>
    public bool IsAdvanced => _runner.State is Core.Job.JobState.Running;

    /// <summary>What one tick of the inject button does: build the program from the text box.</summary>
    [RelayCommand]
    private void Inject()
    {
        StopTimer();
        _runner.Publish(SplitLines(GcodeText));
        CurrentLine = 0;
        NotifyProgramChanged();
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

    [RelayCommand]
    private void GenerateSmall() => Generate(PresetSizes[0]);

    [RelayCommand]
    private void GenerateMedium() => Generate(PresetSizes[1]);

    [RelayCommand]
    private void GenerateLarge() => Generate(PresetSizes[2]);

    /// <summary>Start the scripted job; the timer reports lines from here.</summary>
    [RelayCommand]
    private void Start()
    {
        _ = _runner.StartAsync();
        _timer.Interval = TickInterval();
        _timer.Start();
    }

    [RelayCommand]
    private void Pause()
    {
        StopTimer();
        _ = _runner.PauseAsync();
    }

    [RelayCommand]
    private void Stop()
    {
        StopTimer();
        _ = _runner.StopAsync();
        CurrentLine = 0;
    }

    /// <summary>Report one line as done (the smallest step a running job makes).</summary>
    [RelayCommand]
    private void Step() => CurrentLine = _runner.Advance(1);

    /// <summary>Report a hundred lines as done, in one burst.</summary>
    [RelayCommand]
    private void StepBurst() => CurrentLine = _runner.Advance(100);

    /// <summary>Park on a manual tool change (`M6`) without streaming anything.</summary>
    [RelayCommand]
    private void ToolChange()
    {
        StopTimer();
        _runner.AwaitToolChange();
    }

    private bool _linkSilent;

    /// <summary>
    /// Pretend the controller stopped answering (and answer again on the next press), so the
    /// "no response from controller" line the status bar shows can be seen without unplugging
    /// anything.
    /// </summary>
    [RelayCommand]
    private void ToggleLinkSilence()
    {
        _linkSilent = !_linkSilent;
        _runner.ReportSilence(_linkSilent ? 12 : 0);
    }

    /// <summary>
    /// Hold the scripted job still for 15 seconds while it keeps looking "running" — which is what a
    /// controller does while it executes a long move with a full planner buffer. That is why the
    /// next acknowledgement was 15–24 s late (a 100 mm `G1` at F400 is 15 s of real machining), and
    /// why a job looked stuck when it was only waiting its turn. Watch the line counter stop while
    /// the frame counter keeps climbing: that difference is the whole diagnosis.
    /// </summary>
    [RelayCommand]
    private async Task SimulateLongMoveAsync()
    {
        StopTimer();

        await Task.Delay(TimeSpan.FromSeconds(15));

        if (_runner.State is Core.Job.JobState.Running)
            Start();
    }

    /// <summary>
    /// Called by the window once per painted frame. The count is sampled every second into
    /// <see cref="FramesPerSecond"/>: a number that drops to zero is a window that stopped
    /// painting, which is what a frozen UI looks like from the outside.
    /// </summary>
    public void RecordFrame(TimeSpan frameTime)
    {
        _frames++;
        FrameCount = _frames;

        TimeSpan elapsed = frameTime - _lastSample;
        if (elapsed < TimeSpan.FromSeconds(1))
            return;

        FramesPerSecond = (_frames - _framesAtLastSample) / elapsed.TotalSeconds;
        _framesAtLastSample = _frames;
        _lastSample = frameTime;
    }

    private void OnTick(object? sender, EventArgs e)
    {
        CurrentLine = _runner.Advance(1);

        if (_runner.State is Core.Job.JobState.Completed)
            StopTimer();
    }

    private TimeSpan TickInterval() =>
        TimeSpan.FromMilliseconds(Math.Max(1, 1000 / Math.Max(1, LinesPerSecond)));

    private void StopTimer() => _timer.Stop();

    private void NotifyProgramChanged()
    {
        OnPropertyChanged(nameof(TotalLines));
        OnPropertyChanged(nameof(Lines));
    }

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

    public void Dispose()
    {
        _timer.Stop();
        Viewer.Dispose();
    }
}
