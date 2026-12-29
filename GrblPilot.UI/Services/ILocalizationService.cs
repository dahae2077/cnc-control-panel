/*
 * ILocalizationService.cs - part of ioSender UI library
 *
 * v0.01 / 2026-10-02 / Io Engineering (Terje Io)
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

namespace GrblPilot.UI.Services;

/// <summary>
/// Switches the UI language at runtime. Implemented per UI framework so ViewModels stay
/// framework-agnostic (each head swaps the merged resource dictionaries).
/// </summary>
public interface ILocalizationService
{
    /// <summary>Culture codes the UI can actually display.</summary>
    IReadOnlyList<string> SupportedCultures { get; }

    /// <summary>Culture code currently applied.</summary>
    string CurrentCulture { get; }

    /// <summary>Raised after the active culture changes.</summary>
    event EventHandler<string>? CultureChanged;

    /// <summary>
    /// Applies a culture immediately. Unknown cultures fall back to the default, so a
    /// stale setting can never leave the UI without strings.
    /// </summary>
    void Apply(string culture);

    /// <summary>
    /// Resolves a localised string by resource key, so code-built UI (dialogs, message
    /// boxes) follows the selected language instead of hardcoding text in one culture.
    /// Returns <paramref name="fallback"/> when the key is missing.
    /// </summary>
    string GetString(string key, string fallback = "");
}
