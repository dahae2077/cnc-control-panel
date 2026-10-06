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

namespace GrblPilot.Wpf.App;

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
    public const string ConvertersUri =
        "pack://application:,,,/GrblPilot.Wpf.App;component/Converters/Converters.xaml";

    /// <summary>The numeric entry field's template and spinner style.</summary>
    public const string ControlsUri =
        "pack://application:,,,/GrblPilot.Wpf.App;component/Controls/NumericField.xaml";

    /// <summary>The shell's main tab strip, sized as finger blocks for the touch panel.</summary>
    public const string TouchTabsUri =
        "pack://application:,,,/GrblPilot.Wpf.App;component/Controls/TouchTabs.xaml";

    /// <summary>The card, field and button look a main tab's content page is built from.</summary>
    public const string ContentPanelsUri =
        "pack://application:,,,/GrblPilot.Wpf.App;component/Controls/ContentPanels.xaml";

    private static bool _installed;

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

        app.Resources.MergedDictionaries.Add(Include(ConvertersUri));
        app.Resources.MergedDictionaries.Add(Include(ControlsUri));
        app.Resources.MergedDictionaries.Add(Include(TouchTabsUri));
        app.Resources.MergedDictionaries.Add(Include(ContentPanelsUri));
        _installed = true;
    }

    private static ResourceDictionary Include(string uri) =>
        new() { Source = new Uri(uri) };
}
