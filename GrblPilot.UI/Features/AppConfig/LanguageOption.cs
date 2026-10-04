/*
 * LanguageOption.cs - part of ioSender UI library
 *
 * A selectable UI language: its culture code plus the native display name.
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

using GrblPilot.UI.Services;

namespace GrblPilot.UI.Features.AppConfig;

/// <summary>
/// A language the UI can actually display. Every screen that offers a language builds its
/// list from <see cref="ILocalizationService.SupportedCultures"/> through
/// <see cref="FromCultures"/>, so the options, their order and the culture that is applied
/// can never drift apart (see docs/avalonia-app-review.md, finding A-1: the app-settings
/// combo used to hardcode six languages against two supported cultures).
/// </summary>
public sealed class LanguageOption
{
    public LanguageOption(string code, string name)
    {
        Code = code;
        Name = name;
    }

    /// <summary>Culture code, e.g. <c>ko-KR</c>.</summary>
    public string Code { get; }

    /// <summary>Language name, always written in that language.</summary>
    public string Name { get; }

    /// <summary>Display name of a culture code (<c>ko-KR</c> → <c>한국어</c>).</summary>
    public static string NativeName(string culture) => culture switch
    {
        "ko-KR" => "한국어",
        "en-US" => "English",
        _ => culture,
    };

    /// <summary>Builds the option list for the given culture codes, in that order.</summary>
    public static IReadOnlyList<LanguageOption> FromCultures(IEnumerable<string> cultures) =>
        cultures.Select(culture => new LanguageOption(culture, NativeName(culture))).ToList();

    public override string ToString() => $"{Name} ({Code})";
}
