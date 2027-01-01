/*
 * AppThemes.cs - part of ioSender App (WPF)
 *
 * Shared visual setup so the production application and the UI tests load exactly the same
 * resources. Without the converter dictionary a view that uses StaticResource looks up nothing,
 * which is why this lives in one place instead of being duplicated per host.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Windows;

namespace GrblPilot.App;

/// <summary>
/// Installs the application-wide resources (the converter dictionary and the control templates).
/// Called by the production <see cref="App"/> and by the UI test harness (<c>GrblPilot.UITests</c>).
/// </summary>
/// <remarks>
/// The Fluent theme itself is not merged here: it comes from <c>Application.ThemeMode</c> in
/// App.xaml, which is the API the design chose (ADR-W5). Localisation dictionaries are owned by
/// <c>LocalizationService</c>, because switching culture has to replace them at runtime.
/// </remarks>
public static class AppThemes
{
    /// <summary>Converter resources shared by every host.</summary>
    private const string ConvertersUri =
        "pack://application:,,,/GrblPilot.App;component/Converters/Converters.xaml";

    /// <summary>The numeric entry field's template and spinner style.</summary>
    private const string ControlsUri =
        "pack://application:,,,/GrblPilot.App;component/Controls/NumericField.xaml";

    /// <summary>The shell's main tab strip, sized as finger blocks for the touch panel.</summary>
    private const string TouchTabsUri =
        "pack://application:,,,/GrblPilot.App;component/Controls/TouchTabs.xaml";

    /// <summary>The card, field and button look a main tab's content page is built from.</summary>
    private const string ContentPanelsUri =
        "pack://application:,,,/GrblPilot.App;component/Controls/ContentPanels.xaml";

    /// <summary>Application-wide default typography sized for senior operators.</summary>
    private const string TypographyUri =
        "pack://application:,,,/GrblPilot.App;component/Themes/Typography.xaml";

    /// <summary>Application-wide spacing and corner radius tokens (Aurora Focus).</summary>
    private const string SpacingUri =
        "pack://application:,,,/GrblPilot.App;component/Themes/Spacing.xaml";

    /// <summary>Shared Aurora Focus control styles (cards, dialogs, buttons, inputs).</summary>
    private const string AuroraControlsUri =
        "pack://application:,,,/GrblPilot.App;component/Themes/AuroraControls.xaml";

    /// <summary>Shared widget styles (DRO, Jog, Job bar, Spindle, Coolant, AppConfig, charts).</summary>
    private const string WidgetStylesUri =
        "pack://application:,,,/GrblPilot.App;component/Themes/WidgetStyles.xaml";

    /// <summary>Colour palettes swapped at runtime by <c>WpfThemeService</c>.</summary>
    private const string DarkPaletteUri =
        "pack://application:,,,/GrblPilot.App;component/Themes/Dark.xaml";

    private const string LightPaletteUri =
        "pack://application:,,,/GrblPilot.App;component/Themes/Light.xaml";

    private static bool _installed;
    private static ResourceDictionary? _activePalette;

    /// <summary>
    /// Adds the shared dictionaries to <paramref name="app"/>. Idempotent: the application is
    /// process-wide, so both the production entry point and repeated test sessions call this and only
    /// the first call merges anything.
    /// </summary>
    public static void Install(Application app)
    {
        ArgumentNullException.ThrowIfNull(app);

        if (_installed)
            return;

        _activePalette = Include(DarkPaletteUri);
        app.Resources.MergedDictionaries.Add(_activePalette);
        app.Resources.MergedDictionaries.Add(Include(SpacingUri));
        app.Resources.MergedDictionaries.Add(Include(TypographyUri));
        app.Resources.MergedDictionaries.Add(Include(AuroraControlsUri));
        app.Resources.MergedDictionaries.Add(Include(ConvertersUri));
        app.Resources.MergedDictionaries.Add(Include(ControlsUri));
        app.Resources.MergedDictionaries.Add(Include(TouchTabsUri));
        app.Resources.MergedDictionaries.Add(Include(ContentPanelsUri));
        app.Resources.MergedDictionaries.Add(Include(WidgetStylesUri));
        _installed = true;
    }

    /// <summary>
    /// Swaps the active colour palette dictionary so every <c>{DynamicResource}</c> brush updates
    /// in place when the theme variant changes.
    /// </summary>
    public static void ApplyPalette(Application app, bool isDark)
    {
        ArgumentNullException.ThrowIfNull(app);

        var next = Include(isDark ? DarkPaletteUri : LightPaletteUri);
        var dicts = app.Resources.MergedDictionaries;
        if (_activePalette is not null)
        {
            var idx = dicts.IndexOf(_activePalette);
            if (idx >= 0)
                dicts[idx] = next;
            else
                dicts.Insert(0, next);
        }
        else
        {
            dicts.Insert(0, next);
        }

        _activePalette = next;
    }

    private static ResourceDictionary Include(string uri) =>
        new() { Source = new Uri(uri) };
}
