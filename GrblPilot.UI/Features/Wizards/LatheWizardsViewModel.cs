/*
 * LatheWizardsViewModel.cs - part of ioSender UI library
 *
 * Container ViewModel for the lathe wizards tab control.
 * Hosts four tabs: Turning, Parting, Facing, Threading.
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
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.Core.Machine;

namespace GrblPilot.UI.Features.Wizards;

/// <summary>
/// Container for the lathe wizards tab control.
/// Manages four wizard tabs (Turning, Parting, Facing, Threading)
/// and routes activation calls to the selected tab.
/// </summary>
public partial class LatheWizardsViewModel : ObservableObject
{
    // ── Tab collection ─────────────────────────────────

    /// <summary>The four lathe wizard tab items.</summary>
    public ObservableCollection<ILatheWizardTab> WizardTabs { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEnabled))]
    private ILatheWizardTab? _selectedTab;

    /// <summary>
    /// Whether the container is enabled and the selected tab
    /// can be activated.
    /// </summary>
    public bool IsEnabled => SelectedTab != null;

    // ── Constructor ────────────────────────────────────

    public LatheWizardsViewModel()
    {
        WizardTabs.Add(new LatheWizardTabItem(LatheWizardType.Turning, "Turning"));
        WizardTabs.Add(new LatheWizardTabItem(LatheWizardType.Parting, "Parting"));
        WizardTabs.Add(new LatheWizardTabItem(LatheWizardType.Facing, "Facing"));
        WizardTabs.Add(new LatheWizardTabItem(LatheWizardType.Threading, "Threading"));

        SelectedTab = WizardTabs[0];
    }

    // ── Commands ───────────────────────────────────────

    /// <summary>
    /// Activate the currently selected tab.
    /// Deactivates the previously active tab first.
    /// </summary>
    [RelayCommand]
    private void Activate()
    {
        foreach (var tab in WizardTabs)
        {
            tab.Activate(tab == SelectedTab);
        }
    }

    // ── Partial property-change hooks ──────────────────

    /// <summary>
    /// Called when <see cref="SelectedTab"/> changes.
    /// Automatically activates the newly selected tab.
    /// </summary>
    partial void OnSelectedTabChanged(ILatheWizardTab? value)
    {
        Activate();
    }
}

/// <summary>
/// Simple data-object implementation of <see cref="ILatheWizardTab"/>
/// used as tab header items inside the wizard container.
/// </summary>
public sealed class LatheWizardTabItem : ObservableObject, ILatheWizardTab
{
    public LatheWizardTabItem(LatheWizardType wizardType, string tabName)
    {
        LatheWizardType = wizardType;
        _tabName = tabName;
    }

    /// <inheritdoc/>
    public LatheWizardType LatheWizardType { get; }

    private string _tabName;

    /// <inheritdoc/>
    public string TabName
    {
        get => _tabName;
        set => SetProperty(ref _tabName, value);
    }

    private bool _isActive;

    /// <inheritdoc/>
    public bool IsActive
    {
        get => _isActive;
        private set => SetProperty(ref _isActive, value);
    }

    /// <inheritdoc/>
    public void Activate(bool activate)
    {
        IsActive = activate;
    }

    /// <summary>Human-readable label for the tab.</summary>
    public override string ToString() => TabName;
}
