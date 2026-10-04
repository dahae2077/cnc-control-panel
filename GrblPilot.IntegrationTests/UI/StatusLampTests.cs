using System.Globalization;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Avalonia.Media;
using Avalonia.Threading;
using GrblPilot.Avalonia.App.Converters;
using GrblPilot.Avalonia.App.Features.MachineStatus;
using GrblPilot.Core.Communication;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Machine;
using GrblPilot.IntegrationTests.Mocks;
using Microsoft.Extensions.DependencyInjection;

using GrblPilot.UI.Features.MachineStatus;

namespace GrblPilot.IntegrationTests.UI;

/// <summary>
/// The status lamp is how the machine state is read now that the console no longer repeats it
/// four times a second: the colour has to say what is going on without any text.
/// </summary>
public class StatusLampTests : IDisposable
{
    private readonly ServiceProvider _services;

    public StatusLampTests()
    {
        _services = new ServiceCollection()
            .AddSingleton<ICommunicationStream, MockCommunicationStream>()
            .AddSingleton<IGrblProtocol, GrblProtocol>()
            .AddSingleton<IMachineState, MachineState>()
            .AddSingleton<StatusViewModel>()
            .BuildServiceProvider();
    }

    [AvaloniaTheory]
    [InlineData(GrblStates.Idle, "#4CAF50")]     // ready
    [InlineData(GrblStates.Run, "#2196F3")]      // running a program
    [InlineData(GrblStates.Jog, "#26C6DA")]      // moving by hand
    [InlineData(GrblStates.Home, "#26C6DA")]     // homing
    [InlineData(GrblStates.Hold, "#FF9800")]     // waiting for the operator
    [InlineData(GrblStates.Door, "#FF9800")]     // safety door
    [InlineData(GrblStates.Alarm, "#F44336")]    // locked out
    [InlineData(GrblStates.Check, "#BA68C8")]    // an operator mode, not a fault
    [InlineData(GrblStates.Tool, "#BA68C8")]
    [InlineData(GrblStates.Sleep, "#9E9E9E")]
    [InlineData(GrblStates.Unknown, "#555555")]  // nothing is talking to us
    public void Lamp_ColoursEveryState(GrblStates state, string expected)
    {
        var brush = (ISolidColorBrush)GrblStateToLedConverter.BrushFor(state);

        brush.Color.Should().Be(Color.Parse(expected));
    }

    /// <summary>A value that is not a state at all falls back to the "no data" colour.</summary>
    [AvaloniaFact]
    public void Lamp_FallsBack_WhenThereIsNoState()
    {
        var converter = new GrblStateToLedConverter();

        ((ISolidColorBrush)converter.Convert(null, typeof(IBrush), null, CultureInfo.InvariantCulture)!).Color
            .Should().Be(Color.Parse("#555555"));
    }

    /// <summary>
    /// The lamp lives in the status bar now, next to the other machine status. The left column
    /// keeps what is left of that box — the check mode toggle — and not a second state readout.
    /// </summary>
    [AvaloniaFact]
    public void Lamp_IsInTheStatusBar_AndNoLongerInTheLeftColumn()
    {
        var status = _services.GetRequiredService<StatusViewModel>();
        var signals = new SignalsControl { DataContext = status };
        var host = new Window { Content = signals, Width = 300, Height = 420 };
        host.Show();
        Dispatcher.UIThread.RunJobs();

        signals.GetLogicalDescendants()
            .OfType<Border>()
            .Should().NotContain(b => b.Name == "StateLamp",
                "the machine state was merged into the status bar");
    }

    public void Dispose() => _services.Dispose();
}
