/*
 * ServiceCollectionExtensions.cs - part of ioSender UI library
 *
 * v0.01 / 2025-07-15 / Io Engineering (Terje Io)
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

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using GrblPilot.UI.Services;
using GrblPilot.UI.ViewModels;

namespace GrblPilot.UI.Extensions;

/// <summary>DI registration extension methods for the UI layer.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers all ViewModels used by the GrblPilot App.
    /// </summary>
    public static IServiceCollection AddGrblPilotUI(this IServiceCollection services)
    {
        // Framework-agnostic default; each app registers its own host after this call.
        services.TryAddSingleton<IWindowService, NullWindowService>();
        services.TryAddSingleton<IUiDispatcher, ImmediateUiDispatcher>();

        services.AddSingleton<MainViewModel>();
        services.AddSingleton<ConnectionViewModel>();
        services.AddSingleton<StatusViewModel>();
        services.AddSingleton<JogViewModel>();
        services.AddTransient<JobViewModel>();
        services.AddSingleton<MDIViewModel>();
        services.AddSingleton<ConsoleViewModel>();
        services.AddSingleton<SettingsViewModel>();
        services.AddSingleton<OffsetViewModel>();
        services.AddSingleton<ToolViewModel>();
        services.AddSingleton<AppConfigViewModel>();

        // Phase 1-2: New ViewModels for migrated controls
        services.AddTransient<GCodeListViewModel>();
        services.AddSingleton<MacroExecuteViewModel>();
        services.AddTransient<MacroEditorViewModel>();
        services.AddSingleton<GotoViewModel>();
        services.AddSingleton<WorkParametersViewModel>();
        services.AddSingleton<OutlineViewModel>();
        services.AddSingleton<MachinePositionViewModel>();
        services.AddSingleton<THCMonitorViewModel>();

        services.AddSingleton<LanguageViewModel>();

        // Auxiliary windows / dialogs
        services.AddSingleton<AboutViewModel>();
        services.AddSingleton<ErrorsAndAlarmsViewModel>();
        services.AddSingleton<PIDLogViewModel>();
        services.AddSingleton<StepperCalibrationViewModel>();
        services.AddSingleton<TrinamicViewModel>();
        services.AddSingleton<ToolWindowsViewModel>();

        // Phase 3-6: Special-purpose and dialog ViewModels
        services.AddTransient<LatheWizardsViewModel>();
        services.AddTransient<DragKnifeViewModel>();
        services.AddTransient<CameraViewModel>();
        services.AddTransient<ExcellonConverterViewModel>();
        services.AddTransient<HpglConverterViewModel>();
        services.AddTransient<JobParametersViewModel>();
        services.AddTransient<PortDialogViewModel>();
        services.AddTransient<GCodeRotateViewModel>();
        services.AddTransient<GCodeWrapViewModel>();
        services.AddTransient<NumericFieldViewModel>();
        services.AddTransient<LEDControlViewModel>();
        services.AddTransient<NumericComboBoxViewModel>();

        // GCode Viewer
        services.AddSingleton<GCodeViewerViewModel>();
        services.AddSingleton<GCodeViewerConfigViewModel>();

        return services;
    }
}
