/*
 * GCodeViewerView.xaml.cs - part of ioSender App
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

using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using ioSender.Core.GCode.Viewer;
using ioSender.UI.ViewModels;

namespace ioSender.App.Views;

/// <summary>
/// 3D GCode toolpath viewer — HelixToolkit WPF viewport.
/// Binds to <see cref="GCodeViewerViewModel"/> for toolpath data.
/// </summary>
public partial class GCodeViewerView : UserControl
{
    private GCodeViewerViewModel? _vm;
    private readonly Point3DCollection _cutPoints = new();
    private readonly Point3DCollection _rapidPoints = new();
    private readonly Point3DCollection _retractPoints = new();

    // ── Bindable colour properties for XAML ──

    public static readonly DependencyProperty CutColorProperty =
        DependencyProperty.Register(nameof(CutColor), typeof(Color), typeof(GCodeViewerView),
            new PropertyMetadata(Colors.Red));
    public static readonly DependencyProperty RapidColorProperty =
        DependencyProperty.Register(nameof(RapidColor), typeof(Color), typeof(GCodeViewerView),
            new PropertyMetadata(Colors.LightPink));
    public static readonly DependencyProperty RetractColorProperty =
        DependencyProperty.Register(nameof(RetractColor), typeof(Color), typeof(GCodeViewerView),
            new PropertyMetadata(Colors.Green));
    public static readonly DependencyProperty CanvasBrushProperty =
        DependencyProperty.Register(nameof(CanvasBrush), typeof(Brush), typeof(GCodeViewerView),
            new PropertyMetadata(Brushes.White));
    public static readonly DependencyProperty ShowViewCubeProperty =
        DependencyProperty.Register(nameof(ShowViewCube), typeof(bool), typeof(GCodeViewerView),
            new PropertyMetadata(true));
    public static readonly DependencyProperty ShowCoordinateSystemProperty =
        DependencyProperty.Register(nameof(ShowCoordinateSystem), typeof(bool), typeof(GCodeViewerView),
            new PropertyMetadata(false));

    public Color CutColor { get => (Color)GetValue(CutColorProperty); set => SetValue(CutColorProperty, value); }
    public Color RapidColor { get => (Color)GetValue(RapidColorProperty); set => SetValue(RapidColorProperty, value); }
    public Color RetractColor { get => (Color)GetValue(RetractColorProperty); set => SetValue(RetractColorProperty, value); }
    public Brush CanvasBrush { get => (Brush)GetValue(CanvasBrushProperty); set => SetValue(CanvasBrushProperty, value); }
    public bool ShowViewCube { get => (bool)GetValue(ShowViewCubeProperty); set => SetValue(ShowViewCubeProperty, value); }
    public bool ShowCoordinateSystem { get => (bool)GetValue(ShowCoordinateSystemProperty); set => SetValue(ShowCoordinateSystemProperty, value); }

    public GCodeViewerView()
    {
        InitializeComponent();

        DataContextChanged += OnDataContextChanged;

        CutLines.Points = _cutPoints;
        RapidLines.Points = _rapidPoints;
        RetractLines.Points = _retractPoints;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_vm is not null)
        {
            _vm.CutSegments.CollectionChanged -= OnSegmentsChanged;
            _vm.RapidSegments.CollectionChanged -= OnSegmentsChanged;
            _vm.RetractSegments.CollectionChanged -= OnSegmentsChanged;
        }

        _vm = e.NewValue as GCodeViewerViewModel;

        if (_vm is not null)
        {
            _vm.CutSegments.CollectionChanged += OnSegmentsChanged;
            _vm.RapidSegments.CollectionChanged += OnSegmentsChanged;
            _vm.RetractSegments.CollectionChanged += OnSegmentsChanged;

            RebuildAllLines();
            UpdateCamera();
        }
    }

    private void OnSegmentsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        RebuildAllLines();
    }

    private void RebuildAllLines()
    {
        if (_vm is null) return;

        _cutPoints.Clear();
        foreach (var seg in _vm.CutSegments)
            AppendSegment(_cutPoints, seg);

        _rapidPoints.Clear();
        foreach (var seg in _vm.RapidSegments)
            AppendSegment(_rapidPoints, seg);

        _retractPoints.Clear();
        foreach (var seg in _vm.RetractSegments)
            AppendSegment(_retractPoints, seg);
    }

    private static void AppendSegment(Point3DCollection collection, ToolpathSegment seg)
    {
        collection.Add(new System.Windows.Media.Media3D.Point3D(seg.Start.X, seg.Start.Y, seg.Start.Z));
        collection.Add(new System.Windows.Media.Media3D.Point3D(seg.End.X, seg.End.Y, seg.End.Z));
    }

    private void UpdateCamera()
    {
        if (_vm is null || !_vm.HasToolpath) return;

        double cx = (_vm.MinX + _vm.MaxX) / 2;
        double cy = (_vm.MinY + _vm.MaxY) / 2;
        double cz = (_vm.MinZ + _vm.MaxZ) / 2;
        double dx = _vm.MaxX - _vm.MinX;
        double dy = _vm.MaxY - _vm.MinY;
        double dz = _vm.MaxZ - _vm.MinZ;
        double dist = Math.Max(dx, Math.Max(dy, dz)) * 1.5;

        Viewport.Camera.Position = new Point3D(cx + dist, cy + dist, cz + dist);
        Viewport.Camera.LookDirection = new Vector3D(-1, -1, -1);
        Viewport.Camera.UpDirection = new Vector3D(0, 0, 1);
    }
}
