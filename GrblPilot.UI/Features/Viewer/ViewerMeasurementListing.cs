/*
 * ViewerMeasurementListing.cs - part of ioSender UI library
 *
 * The measurements the operator has taken, as the listing shows them: one numbered line each, carrying
 * that line's copy and delete.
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

using System.Collections.ObjectModel;

using GrblPilot.Core.GCode.Viewer;
using GrblPilot.UI.Services;

namespace GrblPilot.UI.Features.Viewer;

/// <summary>
/// The viewer's measurement listing: a line per measurement, numbered, with that line's own copy and
/// delete, and the whole set as one block of text.
/// </summary>
/// <remarks>
/// Rebuilt whenever a measurement is taken or dropped, so the numbers always count the lines that are up.
/// The copy and the delete are on the line rather than shared above the list, because a shared pair would
/// need a selection the pane does not otherwise have — on a touch panel where a fingertip is as likely to
/// land on the line's copy as on the line. What a delete does is handed in rather than done here: the
/// pointer owns the measurements, and a listing that removed them itself would be a second owner.
/// </remarks>
internal sealed class ViewerMeasurementListing
{
    private readonly IClipboardService _clipboard;

    /// <summary>List the measurements, copying through <paramref name="clipboard"/>.</summary>
    public ViewerMeasurementListing(IClipboardService clipboard) =>
        _clipboard = clipboard ?? throw new ArgumentNullException(nameof(clipboard));

    /// <summary>The lines the listing shows, in the order the measurements were taken.</summary>
    public ObservableCollection<ViewerMeasurementRow> Rows { get; } = [];

    /// <summary>Rebuild the listing out of the measurements that are up.</summary>
    /// <param name="measurements">The measurements, in the order they were taken.</param>
    /// <param name="remove">What a line's delete button does, with the measurement it is on.</param>
    public void Rebuild(IReadOnlyList<ViewerMeasurement> measurements, Action<ViewerMeasurement> remove)
    {
        ArgumentNullException.ThrowIfNull(measurements);
        ArgumentNullException.ThrowIfNull(remove);

        Rows.Clear();

        for (int index = 0; index < measurements.Count; index++)
        {
            ViewerMeasurement measurement = measurements[index];

            Rows.Add(new ViewerMeasurementRow(
                index + 1, measurement,
                taken => _clipboard.SetText(taken.Summary),
                remove));
        }
    }

    /// <summary>Every measurement, numbered, as one block of text.</summary>
    public string Report(IReadOnlyList<ViewerMeasurement> measurements)
    {
        ArgumentNullException.ThrowIfNull(measurements);

        return string.Join(Environment.NewLine,
            measurements.Select((measurement, index) => $"{index + 1}. {measurement.Summary}"));
    }
}
