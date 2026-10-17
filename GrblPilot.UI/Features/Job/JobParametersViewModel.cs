/*
 * JobParametersViewModel.cs - part of ioSender UI library
 *
 * ViewModel for the job-parameter configuration dialog.
 * Allows the user to review and adjust scaling, Z axis,
 * feed rates, spindle RPM, tool diameter, and profile
 * before starting a job.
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

using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace GrblPilot.UI.Features.Job;

/// <summary>
/// ViewModel for configuring job-level cutting parameters.
/// Includes scaling, Z-axis heights, feed rates, spindle RPM,
/// tool selection, and profile management.
/// </summary>
public partial class JobParametersViewModel : ObservableObject
{
    public JobParametersViewModel()
    {
        // Seed with a default tool
        Tools = new ObservableCollection<Tool> { new() { Id = 1, Diameter = 3.175 } };
    }

    // ── Profile ─────────────────────────────────────────

    /// <summary>
    /// Currently selected parameter profile name.
    /// Empty string = no profile (default parameters).
    /// </summary>
    [ObservableProperty]
    private string _profile = string.Empty;

    // ── Tool selection ──────────────────────────────────

    /// <summary>When true, the tool-selection UI is enabled.</summary>
    [ObservableProperty]
    private bool _enableToolSelection;

    /// <summary>Available tools in the tool table.</summary>
    public ObservableCollection<Tool> Tools { get; }

    [ObservableProperty]
    private Tool? _selectedTool;

    // ── Scaling ─────────────────────────────────────────

    /// <summary>X-axis scale factor.</summary>
    [ObservableProperty]
    private double _scaleX = 1.0;

    /// <summary>Y-axis scale factor.</summary>
    [ObservableProperty]
    private double _scaleY = 1.0;

    // ── Z-axis heights ──────────────────────────────────

    /// <summary>Z rapids height (mm) — clearance plane for fast moves.</summary>
    [ObservableProperty]
    private double _zRapids = 3.0;

    /// <summary>Z safe height (mm) — safe retract between operations.</summary>
    [ObservableProperty]
    private double _zSafe = 1.0;

    /// <summary>Z minimum / cutting depth (mm).</summary>
    [ObservableProperty]
    private double _zMin = -1.0;

    /// <summary>Z home height (mm) — safe home / park position.</summary>
    [ObservableProperty]
    private double _zHome = 10.0;

    // ── Feed rates ──────────────────────────────────────

    /// <summary>Cutting feed rate (mm/min).</summary>
    [ObservableProperty]
    private double _cutRate = 500.0;

    /// <summary>Plunge feed rate (mm/min).</summary>
    [ObservableProperty]
    private double _plungeRate = 100.0;

    // ── Spindle ─────────────────────────────────────────

    /// <summary>Spindle RPM.</summary>
    [ObservableProperty]
    private double _rpm = 10000.0;

    // ── Tool compensation ───────────────────────────────

    /// <summary>Tool diameter (mm) for radius compensation.</summary>
    [ObservableProperty]
    private double _toolDiameter = 1.0;

    // ── Commands ────────────────────────────────────────

    /// <summary>
    /// Accept the current parameters and close the dialog.
    /// The caller should read the public properties after this command fires.
    /// </summary>
    [RelayCommand]
    private void Ok()
    {
        OnOk?.Invoke(this);
    }

    /// <summary>
    /// Discard changes and close the dialog.
    /// </summary>
    [RelayCommand]
    private void Cancel()
    {
        OnCancel?.Invoke();
    }

    // ── Callbacks ───────────────────────────────────────

    /// <summary>
    /// Callback invoked when the user accepts the parameters.
    /// The ViewModel instance is passed as the argument so the caller
    /// can read all property values.
    /// </summary>
    private Action<JobParametersViewModel>? OnOk { get; set; }

    /// <summary>
    /// Callback invoked when the user cancels.
    /// </summary>
    private Action? OnCancel { get; set; }
}

// ── Nested types ─────────────────────────────────────────

/// <summary>
/// Represents a single tool in the tool table for job parameter selection.
/// </summary>
public partial class Tool : ObservableObject
{
    /// <summary>Tool number / identifier.</summary>
    [ObservableProperty]
    private int _id;

    /// <summary>Tool diameter in millimetres.</summary>
    [ObservableProperty]
    private double _diameter;

    /// <summary>Human-readable display string for the tool.</summary>
    public override string ToString() => $"T{Id} (Ø{Diameter:F3} mm)";
}
