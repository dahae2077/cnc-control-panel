/*
 * StatusPollingService.cs - part of ioSender App (Avalonia)
 *
 * Periodically asks the controller for a status report so the DRO, signals and buffer
 * levels update while a program runs.
 *
 * StatusViewModel documents "the status polling loop" as its update source, but no loop
 * existed: nothing periodic sent the request, so every reading stayed frozen until the
 * user pressed the refresh button.
 *
 * v0.01 / 2026-10-02 / Io Engineering (Terje Io)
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

using GrblPilot.Core.Diagnostics;
using GrblPilot.Core.Grbl;
using GrblPilot.Infrastructure;
using Microsoft.Extensions.Hosting;

using GrblPilot.UI.Features.MachineStatus;

namespace GrblPilot.Avalonia.App.Services;

/// <summary>
/// Hosted service that requests a status report while a connection is open.
/// <para>
/// Real-time status requests do not consume the planner buffer, so the machine keeps
/// running at full speed while these are sent. Polling is skipped entirely while nothing
/// is connected, which also keeps the headless tests (same composition root) quiet.
/// </para>
/// </summary>
public sealed class StatusPollingService : BackgroundService
{
    /// <summary>
    /// Poll interval. 4 Hz keeps a DRO readable without flooding a serial link; realtime
    /// status requests are single bytes and bypass the command queue.
    /// </summary>
    public static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(250);

    private readonly IGrblProtocol _grbl;
    private readonly ICommunicationService _comms;
    private readonly IDiagnosticsService? _diagnostics;

    public StatusPollingService(
        IGrblProtocol grbl,
        ICommunicationService comms,
        IDiagnosticsService? diagnostics = null)
    {
        _grbl = grbl;
        _comms = comms;
        _diagnostics = diagnostics;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (_comms.ActiveStream?.IsOpen == true)
                    await _grbl.StatusReportAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                // One failed poll must not end the loop — the next tick retries.
                _diagnostics?.LogWarning($"Status poll failed: {ex.Message}");
            }

            try
            {
                await Task.Delay(Interval, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }
}
