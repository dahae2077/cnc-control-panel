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
using GrblPilot.UI.Features;
using GrblPilot.UI.Services;
using GrblPilot.UI.Shell;

namespace GrblPilot.UI.Extensions;

/// <summary>DI registration extension methods for the UI layer.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the shared UI services and every feature module.
    /// <para>
    /// Each feature contributes its own registrations through <see cref="IFeatureModule"/>
    /// (<see cref="FeatureModules.All"/>); this method only knows the shell ViewModel. That is what
    /// keeps adding a feature from touching the composition root.
    /// </para>
    /// </summary>
    public static IServiceCollection AddGrblPilotUI(this IServiceCollection services)
        => services.AddGrblPilotUI(FeatureModules.All);

    /// <summary>
    /// Registers the shared UI services and the given feature modules.
    /// <para>
    /// The explicit-module overload is what makes a single feature testable on its own: a test
    /// registers the shared services plus one module and exercises just that feature, instead of
    /// only ever running against the whole application.
    /// </para>
    /// </summary>
    public static IServiceCollection AddGrblPilotUI(
        this IServiceCollection services, IEnumerable<IFeatureModule> modules)
    {
        // Framework-agnostic defaults; each app registers its own host after this call.
        services.TryAddSingleton<IWindowService, NullWindowService>();
        services.TryAddSingleton<IUiDispatcher, ImmediateUiDispatcher>();

        // The clipboard belongs to the head. Without one, a copy goes nowhere rather than failing, so a
        // headless test can exercise a copy command and read what it produced.
        services.TryAddSingleton<IClipboardService, NullClipboardService>();

        // File dialogs: a ViewModel that saves or opens its own file format (the lathe console's
        // script) asks the head for a path. Without a head the answer is "nothing chosen", so a
        // command that saves is harmless in a test.
        services.TryAddSingleton<IFileDialogService, NullFileDialogService>();

        // Screen requests: a feature (a wizard that just loaded a program) asks for the main screen,
        // and the shell is the one that selects its tab. Framework-agnostic, like the modal state.
        services.TryAddSingleton<IShellNavigation, ShellNavigation>();

        // Modal bookkeeping: the shell dims the main window while a modal is open. The host's
        // window service enters it around every modal show (it is framework-agnostic on purpose, so
        // the shell can bind to it without knowing how a modal is shown).
        services.TryAddSingleton<IModalState, ModalState>();

        // Unified machine operation state and interlock gates (Job / MDI / Jog / DRO / Probe / Home).
        services.TryAddSingleton<IMachineOperationState, MachineOperationState>();

        // The shell — the window chrome and navigation. Not a feature. It reads the feature
        // ViewModels back out of the container (IShellFeatures) instead of taking them one by one.
        services.AddSingleton<IShellFeatures, ShellFeatures>();
        services.AddSingleton<MainViewModel>();

        // The application menu opens dialogs owned by several features, so it is shell, not a feature.
        services.AddSingleton<ToolWindowsViewModel>();

        foreach (IFeatureModule module in modules)
            module.Register(services);

        return services;
    }
}
