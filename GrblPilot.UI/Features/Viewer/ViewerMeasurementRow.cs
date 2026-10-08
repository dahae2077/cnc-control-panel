/*
 * ViewerMeasurementRow.cs - part of ioSender UI library
 *
 * One line of the viewer's measurement listing: a measurement the operator took, and the copy and
 * delete that act on that one measurement.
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

using CommunityToolkit.Mvvm.Input;
using GrblPilot.Core.GCode.Viewer;

namespace GrblPilot.UI.Features.Viewer;

/// <summary>
/// One line of the viewer's measurement listing: what a measurement reads as, and the two actions that
/// take it — copy its numbers, or drop it.
/// </summary>
/// <remarks>
/// <para>
/// A row per measurement rather than a list of the measurements themselves, because the copy and the
/// delete belong to the line they are on and carry that measurement with them. A shared pair of buttons
/// acting on a selected line would need a selection the pane does not otherwise have, on a touch panel
/// where a fingertip is as likely to land on the line's copy as on the line.
/// </para>
/// <para>
/// The automation ids carry the line's number, because the two buttons repeat down the list and a
/// scenario has to be able to name one of them (the shell's duplicate-id audit looks for exactly that
/// mistake).
/// </para>
/// </remarks>
public sealed class ViewerMeasurementRow
{
    /// <summary>Name the row's copy button answers to.</summary>
    public string CopyAutomationId { get; }

    /// <summary>Name the row's delete button answers to.</summary>
    public string DeleteAutomationId { get; }

    /// <summary>A row for the <paramref name="number"/>-th measurement taken.</summary>
    /// <param name="number">1-based position of the measurement in the listing.</param>
    /// <param name="measurement">The measurement the row stands for.</param>
    /// <param name="copy">What the row's copy button does, with the measurement it is on.</param>
    /// <param name="remove">What the row's delete button does, with the measurement it is on.</param>
    public ViewerMeasurementRow(int number, ViewerMeasurement measurement,
                                Action<ViewerMeasurement> copy, Action<ViewerMeasurement> remove)
    {
        ArgumentNullException.ThrowIfNull(copy);
        ArgumentNullException.ThrowIfNull(remove);

        Number = number;
        Measurement = measurement;
        Text = measurement.Summary;

        CopyAutomationId = $"viewer.measure.copy.{number}";
        DeleteAutomationId = $"viewer.measure.delete.{number}";

        CopyCommand = new RelayCommand(() => copy(measurement));
        DeleteCommand = new RelayCommand(() => remove(measurement));
    }

    /// <summary>1-based position of the measurement in the listing.</summary>
    public int Number { get; }

    /// <summary>The measurement this row stands for.</summary>
    public ViewerMeasurement Measurement { get; }

    /// <summary>What the measurement reads as (see <see cref="ViewerMeasurement.Summary"/>).</summary>
    public string Text { get; }

    /// <summary>Put this measurement's numbers on the clipboard.</summary>
    public IRelayCommand CopyCommand { get; }

    /// <summary>Drop this measurement, leaving the others as they were.</summary>
    public IRelayCommand DeleteCommand { get; }
}
