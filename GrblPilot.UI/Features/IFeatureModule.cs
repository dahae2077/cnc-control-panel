/*
 * IFeatureModule.cs - part of ioSender UI library
 *
 * Contract for a self-contained feature module.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using Microsoft.Extensions.DependencyInjection;

namespace GrblPilot.UI.Features;

/// <summary>
/// A self-contained feature of the application UI.
/// <para>
/// A feature owns the ViewModels that make it work and contributes its own registrations, so the
/// composition root (<c>AddGrblPilotUI</c>) never has to know how the feature is built. Registering
/// one module at a time is also what lets a single feature be exercised on its own in a test
/// container instead of only through the whole application.
/// </para>
/// </summary>
public interface IFeatureModule
{
    /// <summary>Human-readable feature name, used in diagnostics and test messages.</summary>
    string Name { get; }

    /// <summary>Adds the feature's ViewModels and feature-local services to <paramref name="services"/>.</summary>
    void Register(IServiceCollection services);
}
