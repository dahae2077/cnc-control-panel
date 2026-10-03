/*
 * ILatheWizardTab.cs - part of ioSender Core library
 *
 * Interface for lathe wizard tab items in the tabbed wizard container.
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

namespace GrblPilot.Core.Machine;

/// <summary>
/// Represents a single tab within the lathe wizards container.
/// Each tab corresponds to a <see cref="LatheWizardType"/>.
/// </summary>
public interface ILatheWizardTab
{
    /// <summary>The wizard operation type this tab represents.</summary>
    LatheWizardType LatheWizardType { get; }

    /// <summary>The display name shown on the tab header.</summary>
    string TabName { get; }

    /// <summary>Whether this tab is currently the active selection.</summary>
    bool IsActive { get; }

    /// <summary>
    /// Called by the container to activate or deactivate this tab.
    /// </summary>
    /// <param name="activate"><see langword="true"/> when the tab is selected;
    /// <see langword="false"/> when it is being deselected.</param>
    void Activate(bool activate);
}
