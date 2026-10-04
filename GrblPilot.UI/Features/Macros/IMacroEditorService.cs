/*
 * IMacroEditorService.cs - part of ioSender UI library
 *
 * Abstraction for opening the macro editor dialog.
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
using GrblPilot.Core.GCode;

namespace GrblPilot.UI.Features.Macros;

/// <summary>
/// Service abstraction for opening the macro editor dialog.
/// Implemented in the App layer to decouple ViewModels from windowing concerns.
/// </summary>
public interface IMacroEditorService
{
    /// <summary>
    /// True when the host can actually show a macro editor. Hosts without one leave this
    /// false so the UI can disable the edit action instead of offering a dead button.
    /// </summary>
    bool IsAvailable { get; }

    /// <summary>
    /// Opens the macro editor dialog modally and returns the dialog result.
    /// </summary>
    /// <param name="macros">The macro collection to edit in-place.</param>
    /// <returns><c>true</c> if the user saved changes; <c>false</c> if cancelled.</returns>
    bool? ShowEditor(ObservableCollection<Macro> macros);
}
