/*
 * GrblStateToLedConverter.cs - part of ioSender App (Avalonia)
 *
 * v0.01 / 2026-10-04 / Io Engineering (Terje Io)
 */

/*
Copyright (c) 2026, Io Engineering (Terje Io)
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

using System.Globalization;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Media;
using GrblPilot.Core.Grbl;

namespace GrblPilot.Avalonia.App.Converters;

/// <summary>
/// Turns the controller state into the colour of a status lamp, so the machine state is read at
/// a glance instead of by scrolling a log:
/// <list type="bullet">
/// <item>Idle — green: ready for a command.</item>
/// <item>Run — blue, Jog / Home — cyan: the machine is moving.</item>
/// <item>Hold / Door — amber: stopped, waiting for the operator.</item>
/// <item>Alarm — red: the controller is locked.</item>
/// <item>Check / Tool — purple: an operator mode, not a fault.</item>
/// <item>Sleep / Unknown — grey, dark for Unknown: nothing is talking to us.</item>
/// </list>
/// One-way only; a lamp does not set the state.
/// </summary>
public sealed class GrblStateToLedConverter : IValueConverter
{
    private static readonly SolidColorBrush ReadyBrush = new(Color.Parse("#4CAF50"));
    private static readonly SolidColorBrush MovingBrush = new(Color.Parse("#2196F3"));
    private static readonly SolidColorBrush ManualBrush = new(Color.Parse("#26C6DA"));
    private static readonly SolidColorBrush WaitingBrush = new(Color.Parse("#FF9800"));
    private static readonly SolidColorBrush FaultBrush = new(Color.Parse("#F44336"));
    private static readonly SolidColorBrush OperatorModeBrush = new(Color.Parse("#BA68C8"));
    private static readonly SolidColorBrush AsleepBrush = new(Color.Parse("#9E9E9E"));
    private static readonly SolidColorBrush OfflineBrush = new(Color.Parse("#555555"));

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is GrblStates state ? BrushFor(state) : OfflineBrush;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => BindingOperations.DoNothing;

    /// <summary>The lamp colour for <paramref name="state"/>.</summary>
    public static IBrush BrushFor(GrblStates state) => state switch
    {
        GrblStates.Idle => ReadyBrush,
        GrblStates.Run => MovingBrush,
        GrblStates.Jog or GrblStates.Home => ManualBrush,
        GrblStates.Hold or GrblStates.Door => WaitingBrush,
        GrblStates.Alarm => FaultBrush,
        GrblStates.Check or GrblStates.Tool => OperatorModeBrush,
        GrblStates.Sleep => AsleepBrush,
        _ => OfflineBrush,
    };
}
