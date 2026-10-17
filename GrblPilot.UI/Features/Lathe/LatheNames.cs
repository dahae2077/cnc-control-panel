/*
 * LatheNames.cs - part of ioSender UI library
 *
 * The names the console puts on a program, in the operator's own language.
 *
 * v0.01 / 2026-10-17 / Io Engineering (Terje Io)
 */

using GrblPilot.UI.Services;

namespace GrblPilot.UI.Features.Lathe;

/// <summary>
/// How the console names what it made — the title the job bar shows and the default file name.
/// </summary>
/// <remarks>
/// One place for it because two of the console's parts name a program (the presses that hand a program
/// to the job, and the script that saves one to a file), and a file saved under a different title from
/// the one the job shows would be two names for one program.
/// </remarks>
internal static class LatheNames
{
    /// <summary>The console's own name for a program: the wizard's title and what the program is.</summary>
    /// <param name="localization">The operator's language, or none before a view has registered one.</param>
    /// <param name="what">What the program is — the action, or the sequence.</param>
    public static string Program(ILocalizationService? localization, string what) =>
        $"{localization?.GetString("Menu_LatheWizards", "Lathe wizard") ?? "Lathe wizard"} · {what}";

    /// <summary>
    /// A UI string in the operator's language, for the console's own sentences — the ones built in code
    /// because they carry numbers. English where no view has registered a localization service.
    /// </summary>
    public static string Text(ILocalizationService? localization, string key, string fallback) =>
        localization?.GetString(key, fallback) ?? fallback;
}
