/*
 * ConnectionView.xaml.cs - part of ioSender App (WPF)
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GrblPilot.Core.Communication;
using GrblPilot.UI.Features.Connection;

namespace GrblPilot.App.Features.Connection;

/// <summary>
/// Communication connection bar — COM port, baud rate, connect/disconnect.
/// </summary>
public partial class ConnectionView : UserControl
{
    public ConnectionView() => InitializeComponent();

    private void SerialPortComboBox_DropDownOpened(object? sender, EventArgs e)
    {
        if (DataContext is ConnectionViewModel vm)
            vm.RefreshSerialPorts();
    }

    private void DiscoveredControllers_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is not ConnectionViewModel vm || sender is not ListBox listBox)
            return;

        if (e.OriginalSource is not DependencyObject source)
            return;

        ListBoxItem? item = FindAncestor<ListBoxItem>(source);
        if (item?.DataContext is not DiscoveredController controller)
            return;

        if (vm.ConnectControllerCommand.CanExecute(controller))
            vm.ConnectControllerCommand.Execute(controller);
    }

    private static T? FindAncestor<T>(DependencyObject current) where T : DependencyObject
    {
        for (DependencyObject? node = current; node is not null; node = VisualTreeHelper.GetParent(node))
        {
            if (node is T match)
                return match;
        }
        return null;
    }
}
