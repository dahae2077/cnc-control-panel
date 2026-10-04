/*
 * ShellFeatures.cs - part of ioSender UI library
 *
 * Resolves the shell's feature ViewModels from the container the feature modules populate.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

namespace GrblPilot.UI.Shell;

/// <summary>
/// Reads the shell's feature ViewModels back out of the container.
/// <para>
/// Each feature registers its own ViewModel (see <c>IFeatureModule</c>), so the shell can ask for
/// one by type instead of taking twenty constructor parameters. A missing ViewModel means a feature
/// module is missing, and <see cref="Require{T}"/> says so with the feature's name.
/// </para>
/// </summary>
public sealed class ShellFeatures(IServiceProvider services) : IShellFeatures
{
    /// <inheritdoc />
    public T Require<T>() where T : class =>
        Optional<T>() ?? throw new InvalidOperationException(
            $"The shell needs {typeof(T).Name}, but no feature registered it — " +
            "its IFeatureModule is probably missing from FeatureModules.All.");

    /// <inheritdoc />
    public T? Optional<T>() where T : class => services.GetService(typeof(T)) as T;
}
