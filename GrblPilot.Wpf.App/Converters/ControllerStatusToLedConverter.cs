/*
 * ControllerStatusToLedConverter.cs - part of ioSender App (WPF)
 *
 * v0.02 / 2026-10-09 / Io Engineering (Terje Io)
 */

using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using GrblPilot.Core.Protocol;

namespace GrblPilot.Wpf.App.Converters;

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
public sealed class ControllerStatusToLedConverter : IValueConverter
{
    private static readonly SolidColorBrush ReadyBrush = FromHex("#4CAF50");
    private static readonly SolidColorBrush MovingBrush = FromHex("#2196F3");
    private static readonly SolidColorBrush ManualBrush = FromHex("#26C6DA");
    private static readonly SolidColorBrush WaitingBrush = FromHex("#FF9800");
    private static readonly SolidColorBrush FaultBrush = FromHex("#F44336");
    private static readonly SolidColorBrush OperatorModeBrush = FromHex("#BA68C8");
    private static readonly SolidColorBrush AsleepBrush = FromHex("#9E9E9E");
    private static readonly SolidColorBrush OfflineBrush = FromHex("#555555");

    /// <inheritdoc />
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is ControllerStatus state ? BrushFor(state) : OfflineBrush;

    /// <inheritdoc />
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => DependencyProperty.UnsetValue;

    /// <summary>The lamp colour for <paramref name="state"/>.</summary>
    /// <remarks>
    /// <see cref="Brush"/>, not Avalonia's <c>IBrush</c>: WPF has no brush interface, and every
    /// consumer here (a <c>Background</c> or <c>Fill</c>) takes the abstract class anyway.
    /// </remarks>
    public static Brush BrushFor(ControllerStatus state) => state switch
    {
        ControllerStatus.Idle => ReadyBrush,
        ControllerStatus.Run => MovingBrush,
        ControllerStatus.Jog or ControllerStatus.Home => ManualBrush,
        ControllerStatus.Hold or ControllerStatus.Door => WaitingBrush,
        ControllerStatus.Alarm => FaultBrush,
        ControllerStatus.Check or ControllerStatus.Tool => OperatorModeBrush,
        ControllerStatus.Sleep => AsleepBrush,
        _ => OfflineBrush,
    };

    /// <summary>
    /// A frozen brush from <c>#RRGGBB</c>. WPF's <see cref="Color"/> has no <c>Parse</c>
    /// (Avalonia's does), so the string goes through <see cref="ColorConverter"/>; freezing keeps the
    /// brushes cheap to reuse across the views.
    /// </summary>
    private static SolidColorBrush FromHex(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)!);
        brush.Freeze();
        return brush;
    }
}
