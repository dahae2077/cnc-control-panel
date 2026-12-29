/*
 * ServiceCollectionExtensions.cs - part of ioSender Core library
 *
 * v0.02 / 2026-10-09 / Io Engineering (Terje Io)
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
using GrblPilot.Core.Communication;
using GrblPilot.Core.Diagnostics;
using GrblPilot.Core.Expressions;
using GrblPilot.Core.GCode.Parsing;
using GrblPilot.Core.GCode.Program;
using GrblPilot.Core.GCode.Viewer;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Job;
using GrblPilot.Core.Lathe;
using GrblPilot.Core.Machine;
using GrblPilot.Core.Macros;
using GrblPilot.Core.Milling;
using GrblPilot.Core.Probing;
using GrblPilot.Core.Protocol;
using GrblPilot.Core.Updates;

namespace GrblPilot.Core.Extensions;

/// <summary>DI registration extension methods for the Core layer.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers Core services: GCode parser, machine state, controller protocol, job runner,
    /// and diagnostics.
    /// </summary>
    public static IServiceCollection AddGrblPilotCore(this IServiceCollection services)
    {
        // GCode
        // Transient: a parser holds the modal state of the block it last read, so callers that
        // parse a whole program (the viewer) take a fresh instance per load.
        services.AddTransient<IGCodeParser, GCodeParser>();

        // Machine
        services.AddSingleton<IMachineState, MachineState>();
        services.AddSingleton<IMachine, MachineStateView>();

        // Keeps the machine model current from the controller's reports. Resolving it starts the
        // mirror; whoever needs it (the viewer, for the travel limits) triggers that.
        services.AddSingleton<IMachineModelUpdater, MachineModelUpdater>();

        // The evaluator also reads the operator's tool table (#<_tool_table_size>), which the
        // controller does not report: the tools panel's table, or Core's empty default.
        services.AddTransient<INGCExpressionEvaluator>(provider =>
            new NGCExpr(provider.GetRequiredService<IMachine>(),
                        provider.GetRequiredService<IToolLengthSource>()));

        // Job
        services.AddSingleton<GCodeStreamer>();
        services.AddSingleton<IJobRunner, JobRunner>();

        // The milling wizard's CAM: the GCode its parameters turn into. Pure and stateless, and it
        // never sends anything itself — the wizard hands its program to the job runner above.
        services.AddSingleton<IMillingProgramGenerator, MillingProgramGenerator>();

        // The wizard's own picture: the block from above and from the front, and the levels between,
        // built from the same parameters and the same pass schedule as the program (MillingGeometry).
        services.AddSingleton<IMillingPreviewBuilder, MillingPreviewBuilder>();

        // The lathe wizard's CAM. The same shape as the milling one — pure and stateless, and it
        // hands its program to the job runner rather than sending anything to a controller.
        services.AddSingleton<ILatheProgramGenerator, LatheProgramGenerator>();

        // The console's transpiler: the steps the operator pressed, turned into one program. Built on
        // the same CAM as the wizard, so a step cuts exactly what the wizard would have cut.
        services.AddSingleton<ILatheTranspiler, LatheTranspiler>();

        // The console's own file format: a sequence as Korean text a person reads and edits, and the
        // same text read back. Pure — the console decides which file the text goes to.
        services.AddSingleton<ILatheScript, LatheScript>();

        // The console's words: a step said back to the operator before it is taken ("무엇을 할지"),
        // and the operator's own sentence read into a step. Pure and culture-independent, so the
        // console asks and understands without a controller or a screen in sight.
        services.AddSingleton<ILatheNarrator, LatheNarrator>();
        services.AddSingleton<ILatheCommandParser, LatheCommandParser>();

        // What the sequence would run into before it runs: the chuck, the slide's stroke, and a
        // spindle told to follow the surface speed with nothing to stop it. It says so; it does not
        // refuse — the operator knows the holding better than the console does.
        services.AddSingleton<ILatheValidator, LatheValidator>();

        // The two tables the console fills numbers from: a standard thread's pitch, and the speeds a
        // material starts at. Lookups by name, so "M16" and "m16x1.5" both find their thread.
        services.AddSingleton<ILatheLibrary, LatheLibrary>();

        // The wizard's own picture: the material, the finished part and the steps between, built from
        // the same parameters and the same pass schedule as the program (LatheGeometry).
        services.AddSingleton<ILathePreviewBuilder, LathePreviewBuilder>();

        // The console's machine view: what is left of the bar after the steps that have been taken,
        // and the machine it is being cut in. The material builder is the one place a cut is taken
        // off the work, so the picture and the program cannot drift apart.
        services.AddSingleton<ILatheMaterialBuilder, LatheMaterialBuilder>();
        services.AddSingleton<ILatheSceneBuilder, LatheSceneBuilder>();

        // A controller that stops answering must end the run instead of hanging it: the watchdog is
        // what notices the silence and what the UI shows the operator (see ILinkWatchdog).
        services.AddSingleton<ILinkWatchdog, LinkWatchdog>();

        // The probing panel's one command: a probe is a single line, not a program, so it does not go
        // through the job runner — it goes down the link on its own and is answered by [PRB:…].
        services.AddSingleton<IProbeRunner, ProbeRunner>();

        // A macro the operator presses: its lines go out on the streamer above, one at a time, so a
        // macro pressed mid-job cannot make the two count each other's acknowledgements.
        services.AddSingleton<IMacroRunner, MacroRunner>();

        // Controller link
        services.AddSingleton<ICommunicationStream, NullCommunicationStream>();

        // One arbiter for every command conversation on the link: the protocol's commands and a
        // streaming job must not answer over each other's heads (see ICommandArbiter).
        services.AddSingleton<ICommandArbiter, CommandArbiter>();

        // Grbl/grblHAL is the controller protocol the app speaks today. A custom protocol is
        // another IControllerProtocol implementation, registered here instead. The settings half is
        // the same instance, so the settings panel and the machine model share one cached load.
        services.AddSingleton<IControllerProtocol, GrblProtocol>();
        services.AddSingleton<IControllerSettings>(provider =>
            provider.GetRequiredService<IControllerProtocol>());

        // Diagnostics
        services.AddSingleton<IDiagnosticsService, DiagnosticsService>();

        // Updates safety guard (never exit/replace while machining)
        services.AddSingleton<IUpdateGuard, MachineUpdateGuard>();

        // GCode Viewer
        // The emulator keeps per-run modal state (machine position, plane, distance mode), so
        // it is registered transient and the geometry builder takes a fresh instance per
        // build — the viewer builds geometry off the UI thread while the user keeps working.
        services.AddTransient<IGCodeEmulator, GCodeEmulator>();
        services.AddSingleton<WorkOffsetSource>();
        services.AddSingleton<IWorkOffsetSource>(provider =>
            provider.GetRequiredService<WorkOffsetSource>());

        // A program's G43 H… reads the tool table, which the controller does not report. The
        // default knows no tools; the tools panel replaces it (its feature module registers the
        // table it owns).
        services.AddSingleton<IToolLengthSource, NullToolLengthSource>();

        services.AddSingleton<IGCodeGeometryBuilder>(provider =>
            new GCodeGeometryBuilder(
                () => provider.GetRequiredService<IGCodeEmulator>(),
                provider.GetRequiredService<IWorkOffsetSource>(),
                provider.GetRequiredService<IMachineState>(),
                provider.GetRequiredService<IToolLengthSource>()));
        services.AddSingleton<IGCodeViewerConfig, GCodeViewerConfig>();

        // The program as the controller will run it: subroutines expanded where they are called, loops
        // unrolled, conditionals resolved. Both the preview and the time estimate are built on it, and
        // each takes its own compiler run (the walk holds the parser that reads the blocks).
        services.AddSingleton<IGCodeProgramCompiler>(provider =>
            new GCodeProgramCompiler(() => provider.GetRequiredService<IGCodeParser>()));

        services.AddSingleton<IViewerProgramLoader>(provider =>
            new ViewerProgramLoader(
                provider.GetRequiredService<IGCodeProgramCompiler>(),
                provider.GetRequiredService<IGCodeGeometryBuilder>()));

        // The loaded program's expected run time: the same compiled program, walked for time instead of
        // geometry (see ProgramTimeEstimator). A fresh emulator per estimate, for the same reason as
        // above — an emulator carries the modal state of the program it last read.
        services.AddSingleton<IProgramTimeEstimator>(provider =>
            new ProgramTimeEstimator(
                provider.GetRequiredService<IGCodeProgramCompiler>(),
                () => provider.GetRequiredService<IGCodeEmulator>()));

        return services;
    }
}
