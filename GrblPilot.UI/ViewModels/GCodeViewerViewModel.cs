/*
 * GCodeViewerViewModel.cs - part of ioSender UI library
 *
 * v0.01 / 2025-06-21 / Io Engineering (Terje Io)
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
using GrblPilot.Core.GCode;
using GrblPilot.Core.GCode.Tokens;
using GrblPilot.Core.GCode.Viewer;

namespace GrblPilot.UI.ViewModels;

/// <summary>
/// ViewModel for the 3D GCode toolpath viewer.
/// Consumes <see cref="IGCodeEmulator"/> to convert parsed tokens
/// into flat toolpath segments, and exposes them for the WPF view.
/// </summary>
public partial class GCodeViewerViewModel : ObservableObject
{
    private readonly IGCodeEmulator _emulator;

    /// <summary>Cut motion segments (G1, G2, G3, G5).</summary>
    public ObservableCollection<ToolpathSegment> CutSegments { get; } = new();

    /// <summary>Rapid motion segments (G0).</summary>
    public ObservableCollection<ToolpathSegment> RapidSegments { get; } = new();

    /// <summary>Retract motion segments (canned cycle retracts).</summary>
    public ObservableCollection<ToolpathSegment> RetractSegments { get; } = new();

    /// <summary>Bounding box of the entire toolpath.</summary>
    [ObservableProperty]
    private GcodeBoundingBox? _boundingBox;

    [ObservableProperty]
    private bool _hasToolpath;

    [ObservableProperty]
    private double _minX, _minY, _minZ, _maxX, _maxY, _maxZ;

    public GCodeViewerViewModel(IGCodeEmulator emulator)
    {
        _emulator = emulator;
    }

    /// <summary>
    /// Load and render a set of parsed GCode tokens.
    /// </summary>
    [RelayCommand]
    private void Render(IReadOnlyList<GCodeToken>? tokens)
    {
        Clear();

        if (tokens == null || tokens.Count == 0)
            return;

        double minX = double.MaxValue, minY = double.MaxValue,
               minZ = double.MaxValue;
        double maxX = double.MinValue, maxY = double.MinValue,
               maxZ = double.MinValue;

        _emulator.SetStartPosition(new Point3D(0, 0, 0));

        foreach (var action in _emulator.Execute(tokens))
        {
            if (action.Token.Command == Commands.Undefined)
                continue;

            // Update bounding box
            minX = Math.Min(minX, Math.Min(action.Start.X, action.End.X));
            minY = Math.Min(minY, Math.Min(action.Start.Y, action.End.Y));
            minZ = Math.Min(minZ, Math.Min(action.Start.Z, action.End.Z));
            maxX = Math.Max(maxX, Math.Max(action.Start.X, action.End.X));
            maxY = Math.Max(maxY, Math.Max(action.Start.Y, action.End.Y));
            maxZ = Math.Max(maxZ, Math.Max(action.Start.Z, action.End.Z));

            var segment = new ToolpathSegment(
                action.Start, action.End,
                ClassifyMove(action),
                action.LineNumber);

            switch (segment.Type)
            {
                case ToolpathMoveType.Cut:
                    CutSegments.Add(segment); break;
                case ToolpathMoveType.Retract:
                    RetractSegments.Add(segment); break;
                default:
                    RapidSegments.Add(segment); break;
            }
        }

        if (CutSegments.Count > 0 || RapidSegments.Count > 0)
        {
            MinX = minX; MinY = minY; MinZ = minZ;
            MaxX = maxX; MaxY = maxY; MaxZ = maxZ;
            HasToolpath = true;
        }
    }

    /// <summary>Clear all rendered toolpaths.</summary>
    [RelayCommand]
    private void Clear()
    {
        CutSegments.Clear();
        RapidSegments.Clear();
        RetractSegments.Clear();
        BoundingBox = null;
        HasToolpath = false;
        MinX = MinY = MinZ = MaxX = MaxY = MaxZ = 0;
    }

    private static ToolpathMoveType ClassifyMove(RunAction action)
    {
        if (action.IsRetract)
            return ToolpathMoveType.Retract;

        return action.Token.Command switch
        {
            Commands.G1 or Commands.G2 or Commands.G3
                or Commands.G5 or Commands.G5_1
                or Commands.G33 or Commands.G76 => ToolpathMoveType.Cut,
            _ => ToolpathMoveType.Rapid
        };
    }
}
