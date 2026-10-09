/*
 * ViewerPlayback.cs - part of ioSender UI library
 *
 * Playing the loaded program through the viewer without the machine: a clock over the path's own
 * times, which the tool marker and the progress highlight follow while it runs.
 *
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
 */

/*
Copyright (c) 2025, Io Engineering (Terje Io)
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
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE FOR
ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON
ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
*/

using CommunityToolkit.Mvvm.ComponentModel;
using GrblPilot.Core.GCode.Tokens;
using GrblPilot.Core.GCode.Viewer;
using GrblPilot.UI.Services;

using GrblPilot.Core.GCode.Data;

namespace GrblPilot.UI.Features.Viewer;

/// <summary>
/// Plays the loaded path through the viewer: a clock over <see cref="ToolpathTimeline"/> that walks the
/// tool from move to move at the pace the program describes, with no machine involved.
/// </summary>
/// <remarks>
/// <para>
/// This is a preview, not a run: nothing is sent, and the tool marker and the progress highlight it
/// publishes are drawn instead of the machine's own while it is engaged (see
/// <see cref="GCodeViewerViewModel"/>). The pace is the same one the job's estimate is built on, so what
/// the operator watches here is the time they will spend cutting.
/// </para>
/// <para>
/// The clock is <b>wall time</b>, advanced a tick at a time and marshalled to the UI thread: reports from
/// a controller arrive in the same shape (see <c>ViewerFollow</c>), so the two read alike and a follow of
/// a real machine is not a special case inside the drawing. The arithmetic itself is Core's
/// (<see cref="ToolpathTimeline"/>); this holds only the clock and the flag that says the preview is up.
/// </para>
/// </remarks>
internal sealed partial class ViewerPlayback : ObservableObject, IDisposable
{
    /// <summary>How often the clock moves the tool on.</summary>
    /// <remarks>
    /// Fast enough that the marker reads as travelling rather than stepping; slow enough that a large
    /// program is not repainted more often than a person can watch it.
    /// </remarks>
    private const int TickMilliseconds = 33;

    private readonly IUiDispatcher _dispatcher;
    private readonly IGCodeViewerConfig _config;

    /// <summary>The clock over the loaded path.</summary>
    private ToolpathTimeline _timeline = ToolpathTimeline.Empty;

    /// <summary>How far into the run the clock stands, in seconds.</summary>
    private double _seconds;

    /// <summary>Bumped whenever the run in flight must stop (pause, stop, a new path, dispose).</summary>
    private int _generation;

    public ViewerPlayback(IUiDispatcher dispatcher, IGCodeViewerConfig config)
    {
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _config = config ?? throw new ArgumentNullException(nameof(config));
    }

    /// <summary>True while the clock is running the program.</summary>
    [ObservableProperty]
    private bool _isPlaying;

    /// <summary>
    /// True while the preview is up — running, paused, or standing where it was scrubbed to. What the view
    /// model reads to decide whose marker and highlight the view draws.
    /// </summary>
    [ObservableProperty]
    private bool _isActive;

    /// <summary>How far into the run the clock stands, in seconds.</summary>
    [ObservableProperty]
    private double _elapsedSeconds;

    /// <summary>How long the whole run takes, in seconds.</summary>
    [ObservableProperty]
    private double _totalSeconds;

    /// <summary>How much of the run is behind the clock, 0 to 1 (the timeline slider's value).</summary>
    [ObservableProperty]
    private double _progress;

    /// <summary>Where the preview draws the tool, in machine coordinates.</summary>
    [ObservableProperty]
    private Point3D _marker;

    /// <summary>Segments the preview has played out — the highlight it draws.</summary>
    [ObservableProperty]
    private int _executedSegments;

    /// <summary>The program line the preview has reached, for the views that show progress by line.</summary>
    [ObservableProperty]
    private int _line;

    /// <summary>True when there is a path to play.</summary>
    [ObservableProperty]
    private bool _hasTimeline;

    /// <summary>How many times real time the clock runs at; saved with the viewer's other options.</summary>
    public double Speed
    {
        get => _config.PlaybackSpeed;
        set
        {
            double wanted = value > 0d ? value : 1d;

            if (_config.PlaybackSpeed.Equals(wanted))
                return;

            _config.PlaybackSpeed = wanted;
            OnPropertyChanged();
        }
    }

    /// <summary>Take <paramref name="geometry"/> as the path to play, and start the run over.</summary>
    /// <remarks>
    /// A new path is a new run: the clock goes back to the start and the preview is put away, so the view
    /// falls back to the machine's own marker until the operator asks for a preview of the new program.
    /// </remarks>
    public void Track(ToolpathGeometry geometry)
    {
        ArgumentNullException.ThrowIfNull(geometry);

        _generation++;
        IsPlaying = false;

        _timeline = new ToolpathTimeline(geometry);
        _seconds = 0d;

        TotalSeconds = _timeline.TotalSeconds;
        HasTimeline = !_timeline.IsEmpty;

        Publish();
    }

    /// <summary>Start the clock, from the start when it has already run the program out.</summary>
    public void Play()
    {
        if (_timeline.IsEmpty)
            return;

        if (_seconds >= _timeline.TotalSeconds)
            _seconds = 0d;

        if (IsPlaying)
            return;

        IsPlaying = true;
        IsActive = true;

        _ = RunAsync(++_generation);
    }

    /// <summary>Hold the clock where it stands.</summary>
    public void Pause()
    {
        if (!IsPlaying)
            return;

        _generation++;
        IsPlaying = false;
    }

    /// <summary>Run when stopped, stop when running.</summary>
    public void TogglePlay()
    {
        if (IsPlaying)
            Pause();
        else
            Play();
    }

    /// <summary>Put the clock back to the start and take the preview down.</summary>
    public void Stop()
    {
        _generation++;
        IsPlaying = false;

        _seconds = 0d;

        Publish();
    }

    /// <summary>
    /// Put the clock at <paramref name="seconds"/> into the run. A time outside the run is clamped, so the
    /// timeline slider can hand its value straight over.
    /// </summary>
    /// <param name="seconds">How far into the run to stand.</param>
    public void Seek(double seconds)
    {
        if (_timeline.IsEmpty)
            return;

        _seconds = Math.Clamp(seconds, 0d, _timeline.TotalSeconds);

        Publish();
    }

    /// <summary>Put the clock at <paramref name="fraction"/> of the run (0 to 1).</summary>
    /// <param name="fraction">How much of the run to stand past.</param>
    public void SeekFraction(double fraction) =>
        Seek(Math.Clamp(fraction, 0d, 1d) * _timeline.TotalSeconds);

    /// <summary>The whole run in one step: back to the start, run it out, or on to the end.</summary>
    /// <param name="seconds">Seconds to move the clock by; negative moves it back.</param>
    public void Step(double seconds) => Seek(_seconds + seconds);

    /// <summary>
    /// Run the clock out, one tick at a time.
    /// </summary>
    /// <remarks>
    /// Each tick advances the clock by the <b>real time that has passed</b> times the speed, so a slow
    /// tick does not slow the run down and a fast one does not hurry it: what the toolbar shows is the
    /// clock's own value, not how often this loop happens to wake.
    /// </remarks>
    private async Task RunAsync(int generation)
    {
        long last = Environment.TickCount64;

        while (generation == _generation && IsPlaying)
        {
            await Task.Delay(TickMilliseconds).ConfigureAwait(false);

            long now = Environment.TickCount64;
            double elapsed = (now - last) / 1000d;
            last = now;

            double speed = Speed;

            _dispatcher.Post(() =>
            {
                if (generation != _generation)
                    return;

                _seconds = Math.Min(_timeline.TotalSeconds, _seconds + (elapsed * speed));

                Publish();

                if (_seconds >= _timeline.TotalSeconds)
                {
                    // Ran out: the clock stops on its own last frame, and the preview stays up showing the
                    // finished part.
                    _generation++;
                    IsPlaying = false;
                }
            });
        }
    }

    /// <summary>Publish where the clock now stands: the marker, the highlight, the line, and the readout.</summary>
    private void Publish()
    {
        ToolpathCursor cursor = _timeline.At(_seconds);

        Marker = cursor.Position;
        ExecutedSegments = cursor.ExecutedSegments;
        Line = _timeline.LineAt(cursor.ExecutedSegments);
        ElapsedSeconds = cursor.Seconds;
        Progress = TotalSeconds > 0d ? cursor.Seconds / TotalSeconds : 0d;

        // The preview is up while it is running or standing somewhere past the start; at the very start
        // there is nothing to show, so the machine's own marker is what the view draws.
        IsActive = IsPlaying || _seconds > 0d;
    }

    public void Dispose()
    {
        // Ends the run in flight.
        _generation++;
        IsPlaying = false;
    }
}
