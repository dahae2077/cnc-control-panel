/*
 * OutlineViewModel.cs - part of ioSender UI library
 *
 * Outline control ViewModel for boundary tracing along program limits.
 *
 * v0.01 / 2025-07-15 / Io Engineering (Terje Io)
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
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT OWNER OR CONTRIBUTORS BE LIABLE FOR
ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON
ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
*/

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.Core.Grbl;

namespace GrblPilot.UI.Features.Outline;

/// <summary>
/// Outline control — traces the rectangular boundary defined by program limits
/// (MinX, MaxX, MinY, MaxY) at a configurable feed rate.
/// Sends G90 G1 GCode lines via <see cref="IGrblProtocol"/>.
/// </summary>
public partial class OutlineViewModel : ObservableObject
{
    private readonly IGrblProtocol _grbl;

    public OutlineViewModel(IGrblProtocol grbl)
    {
        _grbl = grbl;
    }

    // ── Feed rate ────────────────────────────────────────

    [ObservableProperty]
    private int _feedRate = 500;

    /// <summary>Feed-rate unit string (read-only).</summary>
    public string FeedrateUnit => "mm/min";

    // ── State flags ──────────────────────────────────────

    [ObservableProperty]
    private bool _isFileLoaded;

    [ObservableProperty]
    private bool _isJobRunning;

    // ── Bounding box ─────────────────────────────────────

    [ObservableProperty]
    private double _minX;

    [ObservableProperty]
    private double _maxX;

    [ObservableProperty]
    private double _minY;

    [ObservableProperty]
    private double _maxY;

    /// <summary>True when all four bounds are non-zero (i.e. a valid bounding box exists).</summary>
    private bool HasBoundingBox =>
        MinX != 0.0 || MaxX != 0.0 || MinY != 0.0 || MaxY != 0.0;

    // ── Message callback ─────────────────────────────────

    /// <summary>
    /// Optional callback for displaying messages to the user.
    /// Set by the view or host to surface warnings/errors.
    /// </summary>
    public Action<string>? OnMessage { get; set; }

    // ── Commands ─────────────────────────────────────────

    /// <summary>
    /// Start the outline trace: move to (MinX, MinY), then trace the rectangle
    /// counter-clockwise back to the starting corner.
    /// </summary>
    [RelayCommand]
    private async Task StartOutlineAsync(CancellationToken ct)
    {
        if (!HasBoundingBox)
        {
            OnMessage?.Invoke("프로그램 한계가 설정되지 않았습니다. GCode 파일을 먼저 로드하세요.");
            return;
        }

        try
        {
            // Set absolute positioning (G90), linear move (G1), and feed rate
            await _grbl.SendLineAsync($"G90 G1 F{FeedRate}", ct);

            // Move to the starting corner: (MinX, MinY)
            await _grbl.SendLineAsync($"X{MinX:F3} Y{MinY:F3}", ct);

            // Trace the rectangle: up → right → down → left (back to start)
            await _grbl.SendLineAsync($"Y{MaxY:F3}", ct);
            await _grbl.SendLineAsync($"X{MaxX:F3}", ct);
            await _grbl.SendLineAsync($"Y{MinY:F3}", ct);
            await _grbl.SendLineAsync($"X{MinX:F3}", ct);
        }
        catch (OperationCanceledException)
        {
            // User cancelled — ignore
        }
        catch (Exception ex)
        {
            OnMessage?.Invoke($"외곽선 이동 중 오류: {ex.Message}");
        }
    }
}
