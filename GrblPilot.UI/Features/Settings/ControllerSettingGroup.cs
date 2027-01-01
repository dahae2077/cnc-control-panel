/*
 * ControllerSettingGroup.cs - part of ioSender UI library
 *
 * A named group of controller settings, as the settings panel lays them out.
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
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT OWNER OR CONTRIBUTORS BE LIABLE FOR
ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON
ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
*/

using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using GrblPilot.Core.Protocol;

namespace GrblPilot.UI.Features.Settings;

/// <summary>
/// A named group of controller settings, as the settings panel shows them: one expander in the
/// dialog's list.
/// </summary>
/// <remarks>
/// The name is the controller's own (<c>$EG</c>), which is what makes the grouping the machine's
/// rather than one this panel invented.
/// </remarks>
public partial class ControllerSettingGroup : ObservableObject
{
    /// <summary>The group's name, from the controller.</summary>
    public string GroupName { get; set; } = string.Empty;

    /// <summary>Whether the group header renders as a collapsible Detail expander.</summary>
    public bool IsCollapsible { get; set; }

    /// <summary>Whether the group's rows are currently visible.</summary>
    [ObservableProperty]
    private bool _isExpanded = true;

    /// <summary>The settings in the group, in the order the controller listed them.</summary>
    public ObservableCollection<ControllerSetting> Settings { get; } = new();

    /// <summary>View-ready row wrappers carrying typed editors (CheckBox, Bitmask, Radio, Text).</summary>
    public ObservableCollection<ControllerSettingRowViewModel> Rows { get; } = new();
}
