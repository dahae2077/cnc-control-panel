/*
 * ErrorsAndAlarmsViewModel.cs - part of ioSender UI library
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

using System;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.UI.Services;

namespace GrblPilot.UI.Features.ToolWindows;

/// <summary>
/// ViewModel for the Errors and Alarms reference window.
/// Displays Grbl alarm codes and error codes with descriptions.
/// </summary>
public partial class ErrorsAndAlarmsViewModel : ObservableObject, IClosableDialog
{
    public ErrorsAndAlarmsViewModel()
    {
        // Populate default Grbl alarm codes
        Alarms = new ObservableCollection<AlarmItem>
        {
            new(1, "Hard limit triggered"),
            new(2, "Soft limit triggered"),
            new(3, "Abort during cycle"),
            new(4, "Probe fail"),
            new(5, "Homing fail"),
            new(6, "Homing fail - reset"),
            new(7, "Homing fail - door"),
            new(8, "Homing fail - pulloff"),
            new(9, "Homing fail - approach"),
        };

        // Populate default Grbl error codes
        Errors = new ObservableCollection<ErrorItem>
        {
            new(1, "Expected command letter"),
            new(2, "Bad number format"),
            new(3, "Invalid statement"),
            new(4, "Value < 0"),
            new(5, "Setting disabled"),
            new(6, "Value < 3 usec"),
            new(7, "EEPROM read fail"),
            new(8, "Not idle"),
            new(9, "GCode locked"),
            new(10, "Homing not enabled"),
            new(11, "Line overflow"),
            new(12, "Max travel exceeded"),
        };
    }

    /// <summary>Window title.</summary>
    public string Title => "에러/알람 코드";

    /// <summary>Collection of Grbl alarm codes.</summary>
    public ObservableCollection<AlarmItem> Alarms { get; }

    /// <summary>Collection of Grbl error codes.</summary>
    public ObservableCollection<ErrorItem> Errors { get; }

    /// <summary>Callback invoked when the dialog is closed.</summary>
    public Action? OnClose { get; set; }

    /// <summary>
    /// Close the Errors and Alarms window.
    /// </summary>
    [RelayCommand]
    private void Close()
    {
        OnClose?.Invoke();
    }

    /// <summary>
    /// Represents a single Grbl alarm entry.
    /// </summary>
    public class AlarmItem
    {
        public AlarmItem(int code, string description)
        {
            Code = code;
            Description = description;
        }

        /// <summary>Alarm code number.</summary>
        public int Code { get; }

        /// <summary>Human-readable alarm description.</summary>
        public string Description { get; }

        /// <inheritdoc />
        public override string ToString() => $"ALARM: {Code} - {Description}";
    }

    /// <summary>
    /// Represents a single Grbl error entry.
    /// </summary>
    public class ErrorItem
    {
        public ErrorItem(int code, string description)
        {
            Code = code;
            Description = description;
        }

        /// <summary>Error code number.</summary>
        public int Code { get; }

        /// <summary>Human-readable error description.</summary>
        public string Description { get; }

        /// <inheritdoc />
        public override string ToString() => $"ERROR: {Code} - {Description}";
    }
}
