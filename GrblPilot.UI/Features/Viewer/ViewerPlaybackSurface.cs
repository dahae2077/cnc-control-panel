/*
 * ViewerPlaybackSurface.cs - part of ioSender UI library
 *
 * The names a change inside the preview is announced under on the viewer's surface. The names are not the
 * preview's own: what the operator sees is one tool and one highlight, so the preview and the machine's
 * follow are published as the same members.
 *
 * v0.01 / 2026-10-17 / Io Engineering (Terje Io)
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

namespace GrblPilot.UI.Features.Viewer;

/// <summary>
/// What the viewer's surface says when the preview changes: one preview member, and the members the view
/// has to be told about.
/// </summary>
/// <remarks>
/// A table rather than a switch in the view model, because the translation is the only thing here that has
/// to be read against both sides: the preview's names on one side, the names the view binds to on the
/// other. Nothing is announced for a preview member the surface does not publish — there is no member to
/// move.
/// </remarks>
internal static class ViewerPlaybackSurface
{
    /// <summary>
    /// The surface members a change of <paramref name="playbackProperty"/> is announced under, or an empty
    /// list when the surface publishes nothing that moves with it.
    /// </summary>
    /// <param name="playbackProperty">Name of the preview member that changed.</param>
    public static IReadOnlyList<string> NamesOf(string? playbackProperty) => playbackProperty switch
    {
        nameof(ViewerPlayback.IsPlaying) =>
        [
            nameof(GCodeViewerViewModel.IsPlaying),
            nameof(GCodeViewerViewModel.PlaybackButtonText),
            nameof(GCodeViewerViewModel.IsToolMoving)
        ],

        nameof(ViewerPlayback.IsActive) =>
        [
            nameof(GCodeViewerViewModel.IsPlaybackActive),
            nameof(GCodeViewerViewModel.ToolMarker),
            nameof(GCodeViewerViewModel.ExecutedSegmentCount),
            nameof(GCodeViewerViewModel.MachineLine)
        ],

        nameof(ViewerPlayback.Marker) => [nameof(GCodeViewerViewModel.ToolMarker)],
        nameof(ViewerPlayback.ExecutedSegments) => [nameof(GCodeViewerViewModel.ExecutedSegmentCount)],
        nameof(ViewerPlayback.Line) => [nameof(GCodeViewerViewModel.MachineLine)],
        nameof(ViewerPlayback.ElapsedSeconds) =>
            [nameof(GCodeViewerViewModel.PlaybackElapsed), nameof(GCodeViewerViewModel.PlaybackClock)],
        nameof(ViewerPlayback.TotalSeconds) =>
            [nameof(GCodeViewerViewModel.PlaybackTotal), nameof(GCodeViewerViewModel.PlaybackClock)],
        nameof(ViewerPlayback.Progress) => [nameof(GCodeViewerViewModel.PlaybackProgress)],
        nameof(ViewerPlayback.Speed) => [nameof(GCodeViewerViewModel.PlaybackSpeed)],
        nameof(ViewerPlayback.HasTimeline) => [nameof(GCodeViewerViewModel.CanPlay)],

        _ => []
    };
}
