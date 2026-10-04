/*
 * AboutViewModel.cs - part of ioSender UI library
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
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.UI.Services;

namespace GrblPilot.UI.Features.ToolWindows;

/// <summary>
/// ViewModel for the About dialog.
/// </summary>
public partial class AboutViewModel : ObservableObject, IClosableDialog
{
    /// <summary>Application name.</summary>
    public string AppName => "GrblPilot";

    /// <summary>Application version.</summary>
    public string Version => "3.0.0";

    /// <summary>Copyright and license information.</summary>
    public string Copyright => "BSD 3-clause / Io Engineering (Terje Io)";

    /// <summary>Application description.</summary>
    public string Description => "Grbl/GrblHAL GCode 송신기";

    /// <summary>Source code repository URL.</summary>
    public string RepositoryUrl => "https://github.com/terjeio/ioSender";

    /// <summary>Callback invoked when the dialog is closed.</summary>
    public Action? OnClose { get; set; }

    /// <summary>
    /// Close the About dialog.
    /// </summary>
    [RelayCommand]
    private void Close()
    {
        OnClose?.Invoke();
    }
}
