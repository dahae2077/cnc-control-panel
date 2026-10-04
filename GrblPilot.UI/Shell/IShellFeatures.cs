/*
 * IShellFeatures.cs - part of ioSender UI library
 *
 * The feature ViewModels the shell composes for its binding surface.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

namespace GrblPilot.UI.Shell;

/// <summary>
/// The feature ViewModels the shell composes.
/// <para>
/// The shell (<see cref="MainViewModel"/>) is the one place that has to know every feature's
/// ViewModel — the window chrome and the tab strip bind straight to their commands and readouts.
/// Keeping that knowledge behind this contract means the shell's constructor no longer enumerates
/// the features: it asks for the ones it binds, and a feature that is missing is a clear error
/// instead of a silently null panel.
/// </para>
/// </summary>
public interface IShellFeatures
{
    /// <summary>
    /// The ViewModel of a feature the shell must have. Throws when no feature registered it, which
    /// means the feature is missing from <c>FeatureModules.All</c>.
    /// </summary>
    T Require<T>() where T : class;

    /// <summary>
    /// The ViewModel of a feature the shell can do without, or <c>null</c> when it is not
    /// registered — the panel then simply stays empty.
    /// </summary>
    T? Optional<T>() where T : class;
}
