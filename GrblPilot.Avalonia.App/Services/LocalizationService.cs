/*
 * LocalizationService.cs - part of ioSender App (Avalonia)
 *
 * Runtime language switching by swapping the merged string dictionary.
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

using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml.Styling;
using GrblPilot.UI.Services;

namespace GrblPilot.Avalonia.App.Services;

/// <summary>
/// Avalonia implementation of <see cref="ILocalizationService"/>. Each culture has a
/// resource dictionary (<c>Locale/Strings.&lt;culture&gt;.axaml</c>) that is merged into
/// <see cref="Application.Resources"/>; because views reference strings with
/// <c>{DynamicResource Key}</c>, swapping the dictionary updates the whole UI at once.
/// </summary>
public sealed class LocalizationService : ILocalizationService
{
    /// <summary>Culture used when nothing (valid) is configured.</summary>
    public const string DefaultCulture = "ko-KR";

    private static readonly string[] Cultures = [DefaultCulture, "en-US"];

    /// <inheritdoc />
    public IReadOnlyList<string> SupportedCultures => Cultures;

    /// <inheritdoc />
    public string CurrentCulture { get; private set; } = DefaultCulture;

    /// <inheritdoc />
    public void Apply(string culture) => Install(Application.Current, culture, this);

    /// <inheritdoc />
    public string GetString(string key, string fallback = "")
    {
        if (Application.Current?.TryFindResource(key, out var value) == true && value is string text)
            return text;

        return fallback;
    }

    /// <summary>
    /// Merges the dictionary of <paramref name="culture"/>, replacing any previously merged
    /// language dictionary. Usable without DI (the headless test application calls it).
    /// </summary>
    public static void Install(Application? app, string? culture, LocalizationService? service = null)
    {
        string normalized = Normalize(culture);
        if (app is null)
            return;

        var merged = app.Resources.MergedDictionaries;
        var previous = merged
            .OfType<ResourceInclude>()
            .FirstOrDefault(include => IsLanguageDictionary(include.Source));

        if (previous is not null)
            merged.Remove(previous);

        merged.Add(Include(normalized));
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(normalized);

        if (service is not null)
            service.CurrentCulture = normalized;
    }

    /// <summary>URI of the dictionary for a culture (also used by the resource tests).</summary>
    public static string UriFor(string culture) =>
        $"avares://GrblPilot.Avalonia.App/Locale/Strings.{culture}.axaml";

    /// <summary>Maps any culture onto a supported one, defaulting to <see cref="DefaultCulture"/>.</summary>
    public static string Normalize(string? culture)
    {
        if (string.IsNullOrWhiteSpace(culture))
            return DefaultCulture;

        var match = Cultures.FirstOrDefault(
            supported => string.Equals(supported, culture.Trim(), StringComparison.OrdinalIgnoreCase));

        return match ?? DefaultCulture;
    }

    private static bool IsLanguageDictionary(Uri? source) =>
        source?.OriginalString.Contains("/Locale/Strings.", StringComparison.Ordinal) == true;

    private static ResourceInclude Include(string culture)
    {
        var uri = new Uri(UriFor(culture));
        return new ResourceInclude(uri) { Source = uri };
    }
}
