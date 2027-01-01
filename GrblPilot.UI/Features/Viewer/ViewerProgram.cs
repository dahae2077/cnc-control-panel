/*
 * ViewerProgram.cs - part of ioSender UI library
 *
 * The loaded program's toolpath: one immutable snapshot, built off the UI thread, with the counts a
 * viewer shows of it.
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
using GrblPilot.Core.Job;
using GrblPilot.UI.Services;

namespace GrblPilot.UI.Features.Viewer;

/// <summary>
/// The toolpath of the loaded program, as one immutable snapshot: replaced as a whole, so nothing ever
/// reads a half-built path.
/// </summary>
/// <remarks>
/// <para>
/// A program arrives from the job runner, and building its geometry can block — a large one is hundreds
/// of thousands of moves — so <see cref="OnFileChanged"/> builds it on a worker thread and comes back to
/// the UI thread to publish it. Two loads in flight must not race: the later file wins and the earlier
/// one is dropped when it finishes.
/// </para>
/// <para>
/// What the viewer <em>does</em> about a new path is not decided here. <see cref="GeometryReplaced"/> is
/// raised on the UI thread and the view model resets what it holds — the pointer's reading, the
/// machine's place on the path, the framing — because those are the pane's, not the program's.
/// </para>
/// </remarks>
internal sealed partial class ViewerProgram : ObservableObject, IDisposable
{
    private readonly IViewerProgramLoader _loader;
    private readonly IJobRunner _runner;
    private readonly IUiDispatcher _dispatcher;
    private readonly IGCodeViewerConfig _config;

    private int _loadGeneration;

    public ViewerProgram(IViewerProgramLoader loader, IJobRunner runner, IUiDispatcher dispatcher,
                         IGCodeViewerConfig config)
    {
        _loader = loader ?? throw new ArgumentNullException(nameof(loader));
        _runner = runner ?? throw new ArgumentNullException(nameof(runner));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _config = config ?? throw new ArgumentNullException(nameof(config));

        // The viewer follows the loaded program: a new file becomes a new toolpath.
        _runner.FileChanged += OnFileChanged;
    }

    /// <summary>Raised with the new snapshot every time the path is replaced, on the UI thread.</summary>
    public event EventHandler<ToolpathGeometry>? GeometryReplaced;

    /// <summary>
    /// The toolpath snapshot. Replaced as a whole; the properties below it are notified from it.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Bounds))]
    [NotifyPropertyChangedFor(nameof(HasToolpath))]
    [NotifyPropertyChangedFor(nameof(SegmentCount))]
    [NotifyPropertyChangedFor(nameof(CutCount))]
    [NotifyPropertyChangedFor(nameof(RapidCount))]
    [NotifyPropertyChangedFor(nameof(RetractCount))]
    private ToolpathGeometry _geometry = ToolpathGeometry.Empty;

    /// <summary>Bounds of the loaded toolpath, in millimetres. Zeroed when no program is loaded.</summary>
    public GcodeBoundingBox Bounds => Geometry.Bounds;

    /// <summary>True when the loaded program has at least one drawable move.</summary>
    public bool HasToolpath => !Geometry.IsEmpty;

    /// <summary>Number of segments in the loaded toolpath.</summary>
    public int SegmentCount => Geometry.SegmentCount;

    /// <summary>Number of cutting segments.</summary>
    public int CutCount => Geometry.CountOf(ToolpathMoveType.Cut);

    /// <summary>Number of rapid segments.</summary>
    public int RapidCount => Geometry.CountOf(ToolpathMoveType.Rapid);

    /// <summary>Number of canned-cycle retract segments.</summary>
    public int RetractCount => Geometry.CountOf(ToolpathMoveType.Retract);

    /// <summary>
    /// Build the toolpath for a whole program and take it as the new snapshot.
    /// </summary>
    /// <param name="lines">Program lines, as read from the file.</param>
    /// <remarks>
    /// CPU bound: the caller runs this away from the UI thread. The file path goes through
    /// <see cref="OnFileChanged"/> instead, which is the same work with the marshalling built in.
    /// </remarks>
    public void Load(IReadOnlyList<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);

        Show(_loader.Load(lines, _config));
    }

    /// <summary>Drop the toolpath.</summary>
    public void Clear() => Show(ToolpathGeometry.Empty);

    /// <summary>Take <paramref name="geometry"/> as the snapshot and tell whoever is watching.</summary>
    private void Show(ToolpathGeometry geometry)
    {
        Geometry = geometry;
        GeometryReplaced?.Invoke(this, geometry);
    }

    /// <summary>
    /// A new program was loaded: build its toolpath off the UI thread, then show it.
    /// </summary>
    private async void OnFileChanged(object? sender, EventArgs e)
    {
        IReadOnlyList<string> lines = _runner.Lines;

        if (lines.Count == 0)
        {
            Interlocked.Increment(ref _loadGeneration);
            _dispatcher.Post(Clear);
            return;
        }

        // Two loads in flight must not race: the later file wins, and the earlier one is dropped when it
        // finishes.
        int generation = Interlocked.Increment(ref _loadGeneration);

        ToolpathGeometry geometry;
        try
        {
            geometry = await Task.Run(() => _loader.Load(lines, _config));
        }
        catch (Exception)
        {
            // A program that cannot be turned into geometry must not take the app down; the viewer simply
            // keeps showing what it had.
            return;
        }

        if (generation != Volatile.Read(ref _loadGeneration))
            return;

        // This runs on the streaming thread: the snapshot is only published on the UI thread.
        _dispatcher.Post(() => Show(geometry));
    }

    public void Dispose() => _runner.FileChanged -= OnFileChanged;
}
