using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using GrblPilot.Avalonia.App.Features.Connection;
using GrblPilot.Core.Communication;
using GrblPilot.Infrastructure;
using GrblPilot.UI.Features.Connection;

namespace GrblPilot.IntegrationTests.UI;

/// <summary>
/// Regression tests for the connection settings view. The baud rate combo used to bind
/// string items to an <c>int</c> property, so the current value was never shown and a
/// user selection was silently dropped.
/// </summary>
public class ConnectionViewTests
{
    private static (Window Host, ConnectionViewModel ViewModel) ShowConnectionView()
    {
        var viewModel = new ConnectionViewModel(Substitute.For<ICommunicationService>());
        var host = new Window
        {
            Content = new ConnectionView { DataContext = viewModel },
            Width = 520,
            Height = 320,
        };
        host.Show();
        return (host, viewModel);
    }

    [AvaloniaFact]
    public void BaudRateCombo_Shows_ViewModel_Value_And_Writes_Selection_Back()
    {
        var (host, viewModel) = ShowConnectionView();
        var baud = host.GetLogicalDescendants().OfType<ComboBox>().Single(c => c.ItemCount == 4);

        baud.SelectedItem.Should().Be(115200, "the combo must display ConnectionViewModel.BaudRate");

        baud.SelectedIndex = 1; // 38400
        viewModel.BaudRate.Should().Be(38400, "a user selection must reach the ViewModel");

        viewModel.BaudRate = 230400;
        baud.SelectedItem.Should().Be(230400, "View changes must be reflected in the combo");
    }

    [AvaloniaFact]
    public void StreamTypeCombo_Shows_Enum_Value_And_Writes_Selection_Back()
    {
        var (host, viewModel) = ShowConnectionView();
        var stream = host.GetLogicalDescendants().OfType<ComboBox>().Single(c => c.ItemCount == 3);

        stream.SelectedItem.Should().Be(StreamType.Serial);

        stream.SelectedIndex = 2; // TCP
        viewModel.StreamType.Should().Be(StreamType.Tcp);
        viewModel.ConnectionString.Should().Be("192.168.1.1:5000",
            "changing the stream type rebuilds the connection string");
    }
}
