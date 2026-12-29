/*
 * LocalizationService.cs - part of ioSender App (WPF)
 *
 * Runtime language switching by swapping the merged string dictionary.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Globalization;
using System.Windows;
using GrblPilot.UI.Services;

namespace GrblPilot.App.Services;

/// <summary>
/// WPF implementation of <see cref="ILocalizationService"/>. Each culture has a resource dictionary
/// (<c>Locale/Strings.&lt;culture&gt;.xaml</c>) that is merged into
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
    public event EventHandler<string>? CultureChanged;

    /// <inheritdoc />
    public void Apply(string culture) => Install(Application.Current, culture, this);

    /// <inheritdoc />
    public string GetString(string key, string fallback = "")
    {
        if (Application.Current?.TryFindResource(key) is string text)
            return text;

        return fallback;
    }

    /// <summary>
    /// Merges the dictionary of <paramref name="culture"/>, replacing any previously merged language
    /// dictionary. Usable without DI (the UI tests call it directly).
    /// </summary>
    public static void Install(Application? app, string? culture, LocalizationService? service = null)
    {
        string normalized = Normalize(culture);
        if (app is null)
            return;

        var merged = app.Resources.MergedDictionaries;
        ResourceDictionary? previous = merged
            .FirstOrDefault(dictionary => IsLanguageDictionary(dictionary.Source));

        if (previous is not null)
            merged.Remove(previous);

        merged.Add(Include(normalized));
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(normalized);

        if (service is not null)
        {
            bool changed = !string.Equals(service.CurrentCulture, normalized, StringComparison.OrdinalIgnoreCase);
            service.CurrentCulture = normalized;
            if (changed)
                service.CultureChanged?.Invoke(service, normalized);
        }
    }

    /// <summary>Pack URI of the dictionary for a culture (also used by the resource tests).</summary>
    public static string UriFor(string culture) =>
        $"pack://application:,,,/GrblPilot.App;component/Locale/Strings.{culture}.xaml";

    /// <summary>Maps any culture onto a supported one, defaulting to <see cref="DefaultCulture"/>.</summary>
    public static string Normalize(string? culture)
    {
        if (string.IsNullOrWhiteSpace(culture))
            return DefaultCulture;

        string? match = Cultures.FirstOrDefault(
            supported => string.Equals(supported, culture.Trim(), StringComparison.OrdinalIgnoreCase));

        return match ?? DefaultCulture;
    }

    private static bool IsLanguageDictionary(Uri? source) =>
        source?.OriginalString.Contains("/Locale/Strings.", StringComparison.Ordinal) == true;

    private static ResourceDictionary Include(string culture) =>
        new() { Source = new Uri(UriFor(culture)) };
}
