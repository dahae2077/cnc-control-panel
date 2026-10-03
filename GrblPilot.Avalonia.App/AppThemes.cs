/*
 * AppThemes.cs - part of ioSender App (Avalonia)
 *
 * Shared visual setup (styles, control themes, converter resources) so the production
 * application and the headless end-to-end test application load exactly the same
 * resources. Without the DataGrid control theme the program listing renders nothing,
 * which is why this lives in one place instead of being duplicated per host.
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

using Avalonia;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Themes.Fluent;

namespace GrblPilot.Avalonia.App;

/// <summary>
/// Installs the application-wide styles and resources. Called by the production
/// <see cref="App"/> and by the headless test application in GrblPilot.IntegrationTests.
/// </summary>
public static class AppThemes
{
    /// <summary>Converter resources shared by every host.</summary>
    public const string ConvertersUri = "avares://GrblPilot.Avalonia.App/Converters/Converters.axaml";

    /// <summary>Control theme for <c>Avalonia.Controls.DataGrid</c> (program listing).</summary>
    public const string DataGridThemeUri = "avares://Avalonia.Controls.DataGrid/Themes/Fluent.xaml";

    /// <summary>Adds the Fluent theme, the DataGrid control theme and the converters.</summary>
    public static void Install(Application app)
    {
        app.Styles.Add(new FluentTheme());
        app.Styles.Add(Include(DataGridThemeUri));

        app.Resources.MergedDictionaries.Add(
            new ResourceInclude(new Uri(ConvertersUri)) { Source = new Uri(ConvertersUri) });
    }

    private static StyleInclude Include(string uri) =>
        new(new Uri(uri)) { Source = new Uri(uri) };
}
