/*
 * WorkParametersViewModel.cs - part of ioSender UI library
 *
 * Work coordinate system, tool, and probe selection ViewModel.
 * Communicates via IGrblProtocol.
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
using GrblPilot.Core.Grbl;

namespace GrblPilot.UI.Features.WorkParameters;

/// <summary>
/// Work-parameter selection ViewModel: coordinate system (G54–G59, G92, G28, G30),
/// tool (T1..Tn), and optional probe selection for machines with multiple probes.
/// All state changes are relayed to the controller via <see cref="IGrblProtocol"/>.
/// </summary>
public partial class WorkParametersViewModel : ObservableObject
{
    private readonly IGrblProtocol _grbl;

    public WorkParametersViewModel(IGrblProtocol grbl)
    {
        _grbl = grbl;

        // Populate coordinate systems
        CoordinateSystems = new List<CoordinateSystemItem>
        {
            new("G54", "G54"),
            new("G55", "G55"),
            new("G56", "G56"),
            new("G57", "G57"),
            new("G58", "G58"),
            new("G59", "G59"),
            new("G92", "G92"),
            new("G28", "G28"),
            new("G30", "G30"),
        };
        _selectedCoordinateSystem = CoordinateSystems[0];

        // Populate tool list (T0 for no tool, then T1–T99 as typical range)
        Tools = new List<ToolItem> { new(-1, "T0") };
        for (int i = 1; i <= 99; i++)
            Tools.Add(new ToolItem(i, $"T{i}"));
        _selectedTool = Tools[0];

        // Probe list — empty by default; populated when MultiProbe is set
        Probes = new List<ProbeItem>();
    }

    // ── Coordinate systems ───────────────────────────────

    /// <summary>Available work coordinate systems (G54–G59, G92, G28, G30).</summary>
    public List<CoordinateSystemItem> CoordinateSystems { get; }

    [ObservableProperty]
    private CoordinateSystemItem? _selectedCoordinateSystem;

    /// <summary>
    /// Send the selected coordinate system code to the controller (e.g. "G54").
    /// </summary>
    [RelayCommand]
    private async Task SelectCoordinateSystemAsync(CoordinateSystemItem cs)
    {
        if (cs == null) return;
        SelectedCoordinateSystem = cs;
        await _grbl.SendLineAsync(cs.Code, CancellationToken.None);
    }

    // ── Tools ────────────────────────────────────────────

    /// <summary>
    /// Available tools. Tool ID -1/T0 represents "no tool".
    /// Tool change commands use the format "T{id}" with id=0 when T0 is chosen.
    /// </summary>
    public List<ToolItem> Tools { get; }

    [ObservableProperty]
    private ToolItem? _selectedTool;

    /// <summary>
    /// Send the selected tool change command to the controller.
    /// Sends "T{id}" (with id=0 for T0/no-tool, i.e. -1 maps to 0).
    /// </summary>
    [RelayCommand]
    private async Task SelectToolAsync(ToolItem tool)
    {
        if (tool == null) return;
        SelectedTool = tool;
        int id = tool.Id == -1 ? 0 : tool.Id;
        await _grbl.SendLineAsync($"T{id}", CancellationToken.None);
    }

    // ── Probes ───────────────────────────────────────────

    /// <summary>
    /// Available probes. Empty unless <see cref="MultiProbe"/> is true.
    /// </summary>
    public List<ProbeItem> Probes { get; }

    [ObservableProperty]
    private ProbeItem? _selectedProbe;

    /// <summary>
    /// Send the probe selection command to the controller.
    /// Sends "G65P5Q{id}".
    /// </summary>
    [RelayCommand]
    private async Task SelectProbeAsync(ProbeItem probe)
    {
        if (probe == null) return;
        SelectedProbe = probe;
        await _grbl.SendLineAsync($"G65P5Q{probe.Id}", CancellationToken.None);
    }

    // ── Status properties ────────────────────────────────

    /// <summary>
    /// When true, a job is running and the controls should be disabled.
    /// Bound to GroupBox.IsEnabled via "!IsJobRunning" in XAML.
    /// </summary>
    [ObservableProperty]
    private bool _isJobRunning;

    /// <summary>True when the tool-length offset (TLO) is active.</summary>
    [ObservableProperty]
    private bool _isToolOffsetActive;

    /// <summary>True when the TLO reference has been set.</summary>
    [ObservableProperty]
    private bool _isTloReferenceSet;

    /// <summary>
    /// True when the machine supports multiple probes.
    /// When set, the probe ComboBox becomes visible and the Probes list can be populated.
    /// </summary>
    [ObservableProperty]
    private bool _multiProbe;

    // ── Nested item types ────────────────────────────────

    /// <summary>
    /// Represents a work coordinate system (G54–G59, G92, G28, G30).
    /// </summary>
    public partial class CoordinateSystemItem : ObservableObject
    {
        public CoordinateSystemItem(string code, string name)
        {
            _code = code;
            _name = name;
        }

        [ObservableProperty]
        private string _code;

        [ObservableProperty]
        private string _name;

        public override string ToString() => Code;
    }

    /// <summary>
    /// Represents a tool in the tool table.
    /// </summary>
    public partial class ToolItem : ObservableObject
    {
        public ToolItem(int id, string code)
        {
            _id = id;
            _code = code;
        }

        [ObservableProperty]
        private int _id;

        [ObservableProperty]
        private string _code;

        public override string ToString() => Code;
    }

    /// <summary>
    /// Represents a probe when multiple probes are supported.
    /// </summary>
    public partial class ProbeItem : ObservableObject
    {
        public ProbeItem(int id, string name)
        {
            _id = id;
            _name = name;
        }

        [ObservableProperty]
        private int _id;

        [ObservableProperty]
        private string _name;

        public override string ToString() => Name;
    }
}
