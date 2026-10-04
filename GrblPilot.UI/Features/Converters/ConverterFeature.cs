/*
 * ConverterFeature.cs - part of ioSender UI library
 *
 * Feature module: file converters and small numeric input helpers.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using GrblPilot.UI.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace GrblPilot.UI.Features.Converters;

/// <summary>Converters (Excellon / HPGL, rotate, wrap) and the reusable numeric input ViewModels.</summary>
public sealed class ConverterFeature : IFeatureModule
{
    public string Name => "Converters";

    public void Register(IServiceCollection services)
    {
        services.AddTransient<ExcellonConverterViewModel>();
        services.AddTransient<HpglConverterViewModel>();
        services.AddTransient<GCodeRotateViewModel>();
        services.AddTransient<GCodeWrapViewModel>();
        services.AddTransient<NumericFieldViewModel>();
        services.AddTransient<NumericComboBoxViewModel>();
        services.AddTransient<LEDControlViewModel>();
    }
}
