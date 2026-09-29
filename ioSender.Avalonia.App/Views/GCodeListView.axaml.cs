/*
 * GCodeListView.axaml.cs - part of ioSender App (Avalonia)
 *
 * Code-behind for the GCode list DataGrid view with file drag-and-drop.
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

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using ioSender.UI.ViewModels;

namespace ioSender.Avalonia.App.Views;

/// <summary>
/// GCode list view with DataGrid, context menu, and file drag-and-drop support.
/// </summary>
public partial class GCodeListView : UserControl
{
    private Border? _dropOverlay;
    private bool _isDragOver;

    public GCodeListView()
    {
        InitializeComponent();

        AddHandler(DragDrop.DragEnterEvent, OnDragEnter);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DragLeaveEvent, OnDragLeave);
        AddHandler(DragDrop.DropEvent, OnDrop);
    }

    // ── Drag & Drop ─────────────────────────────────────

    private void OnDragEnter(object? sender, DragEventArgs e)
    {
        if (HasFileDrop(e))
        {
            e.DragEffects = DragDropEffects.Copy;
            _isDragOver = true;
            ShowDropOverlay();
        }
        else
        {
            e.DragEffects = DragDropEffects.None;
        }
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        if (HasFileDrop(e))
        {
            e.DragEffects = DragDropEffects.Copy;
        }
        else
        {
            e.DragEffects = DragDropEffects.None;
        }
    }

    private void OnDragLeave(object? sender, DragEventArgs e)
    {
        _isDragOver = false;
        HideDropOverlay();
    }

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        _isDragOver = false;
        HideDropOverlay();

        if (DataContext is not GCodeListViewModel vm)
            return;

        var files = e.Data.GetFiles();
        if (files is null)
            return;

        // Only accept the first file
        var file = files.FirstOrDefault();
        if (file is null)
            return;

        string? path = file.Path.LocalPath ?? file.Path.AbsolutePath;
        if (string.IsNullOrWhiteSpace(path))
            return;

        await vm.HandleFileDrop(path);
    }

    // ── Helpers ─────────────────────────────────────────

    private static bool HasFileDrop(DragEventArgs e)
    {
        return e.Data.Contains(DataFormats.Files);
    }

    private void ShowDropOverlay()
    {
        if (_dropOverlay != null)
            return;

        _dropOverlay = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(40, 0, 120, 215)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(180, 0, 120, 215)),
            BorderThickness = new global::Avalonia.Thickness(2),
            IsHitTestVisible = false,
            Child = new TextBlock
            {
                Text = "📁 Drop GCode file here",
                FontSize = 18,
                FontWeight = FontWeight.Bold,
                Foreground = new SolidColorBrush(Color.FromArgb(200, 0, 80, 180)),
                HorizontalAlignment = global::Avalonia.Layout.HorizontalAlignment.Center,
                VerticalAlignment = global::Avalonia.Layout.VerticalAlignment.Center
            }
        };

        // Inject overlay into the visual tree
        if (Content is DockPanel panel)
        {
            var host = new Panel();
            host.Children.Add(panel);
            host.Children.Add(_dropOverlay);
            Content = host;
        }
    }

    private void HideDropOverlay()
    {
        if (_dropOverlay?.Parent is Panel host)
        {
            host.Children.Remove(_dropOverlay);
            if (host.Children.Count > 0)
                Content = host.Children[0];
        }

        _dropOverlay = null;
    }
}
