/*
 * PortDialogViewModel.cs - part of ioSender UI library
 *
 * ViewModel for the communication port selection dialog.
 * Supports both serial and network (Telnet / WebSocket) connection
 * configuration.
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

using System.Collections.ObjectModel;
using System.IO.Ports;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace GrblPilot.UI.Features.ToolWindows;

/// <summary>
/// ViewModel for the port selection dialog.
/// Provides serial-port enumeration and network-connection
/// configuration (IP address, port, WebSocket toggle).
/// </summary>
public partial class PortDialogViewModel : ObservableObject
{
    // ── Observable properties ───────────────────────────

    /// <summary>Available serial port names (e.g. "COM1", "COM3").</summary>
    [ObservableProperty]
    private ObservableCollection<string> _availablePorts = new();

    /// <summary>Currently selected serial port.</summary>
    [ObservableProperty]
    private string _selectedPort = string.Empty;

    /// <summary>Common baud rates for the dropdown.</summary>
    [ObservableProperty]
    private ObservableCollection<string> _baudRates = new()
    {
        "9600", "19200", "38400", "57600", "115200", "230400", "460800", "921600"
    };

    /// <summary>Currently selected baud rate.</summary>
    [ObservableProperty]
    private string _selectedBaud = "115200";

    /// <summary>IP address for network connections.</summary>
    [ObservableProperty]
    private string _ipAddress = "192.168.5.1";

    /// <summary>TCP port for network connections.</summary>
    [ObservableProperty]
    private int _netPort = 23;

    /// <summary>When true, use WebSocket protocol instead of raw Telnet.</summary>
    [ObservableProperty]
    private bool _isWebSocket;

    /// <summary>
    /// Selected tab index in the dialog TabControl.
    /// 0 = Serial, 1 = Network.
    /// </summary>
    [ObservableProperty]
    private int _selectedTabIndex;

    // ── Dialog result ────────────────────────────────────

    /// <summary>
    /// Invoked when the dialog closes.
    /// Parameter: true = OK (confirmed), false = Cancel.
    /// </summary>
    private Action<bool>? CloseAction { get; set; }

    // ── Initialisation ───────────────────────────────────

    /// <summary>
    /// Populate available serial ports on construction.
    /// </summary>
    public PortDialogViewModel()
    {
        RefreshPorts();
    }

    // ── Commands ─────────────────────────────────────────

    /// <summary>
    /// Re-enumerate available serial ports.
    /// </summary>
    [RelayCommand]
    private void RefreshPorts()
    {
        AvailablePorts.Clear();

        try
        {
            foreach (string port in SerialPort.GetPortNames())
                AvailablePorts.Add(port);
        }
        catch
        {
            // Port enumeration not available on this platform
        }

        if (AvailablePorts.Count > 0 && string.IsNullOrEmpty(SelectedPort))
            SelectedPort = AvailablePorts[0];
    }

    /// <summary>
    /// Confirm the dialog selection and close.
    /// </summary>
    [RelayCommand]
    private void Ok()
    {
        CloseAction?.Invoke(true);
    }

    /// <summary>
    /// Cancel the dialog and close.
    /// </summary>
    [RelayCommand]
    private void Cancel()
    {
        CloseAction?.Invoke(false);
    }
}
