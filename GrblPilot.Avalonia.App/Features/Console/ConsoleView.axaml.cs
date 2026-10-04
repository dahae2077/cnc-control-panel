/*
 * ConsoleView.axaml.cs - part of ioSender App (Avalonia)
 *
 * Console output with auto-scroll. The auto-scroll hook is the only view concern here;
 * it is attached and detached with the view so a singleton ViewModel cannot keep views
 * alive (or scroll several of them) after they leave the tree.
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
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
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using GrblPilot.UI.Features.Console;

namespace GrblPilot.Avalonia.App.Features.Console;

/// <summary>
/// Console view: numbered Grbl response log with filters and tail-following auto-scroll.
/// <para>
/// The log follows its newest line, but only while the operator has not scrolled away from it:
/// reading back through the protocol trace must not be interrupted by every incoming line, and
/// returning to the bottom resumes following.
/// </para>
/// </summary>
public partial class ConsoleView : UserControl
{
    /// <summary>
    /// True while the view follows the newest line. Set false when the operator scrolls away from
    /// the tail, true again once they come back to it.
    /// </summary>
    private bool _followTail = true;

    private ConsoleViewModel? _viewModel;

    public ConsoleView()
    {
        InitializeComponent();

        DataContextChanged += OnDataContextChanged;

        // Raised by the list's own ScrollViewer. It is how this view tells "the operator scrolled"
        // from "a line arrived" — the second keeps following, the first is the operator's choice.
        OutputListBox.AddHandler(ScrollViewer.ScrollChangedEvent, OnScrollChanged);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Subscribe(DataContext as ConsoleViewModel);
        FollowTail();   // opening the console shows the newest line, not the oldest
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Subscribe(null);
        base.OnDetachedFromVisualTree(e);
    }

    private void OnDataContextChanged(object? sender, EventArgs e) =>
        Subscribe(DataContext as ConsoleViewModel);

    /// <summary>Attaches/detaches the auto-scroll hook exactly once per ViewModel.</summary>
    private void Subscribe(ConsoleViewModel? viewModel)
    {
        if (ReferenceEquals(_viewModel, viewModel))
            return;

        if (_viewModel is not null)
            _viewModel.OutputLog.CollectionChanged -= OnOutputLogChanged;

        _viewModel = viewModel;

        if (_viewModel is not null)
            _viewModel.OutputLog.CollectionChanged += OnOutputLogChanged;

        _followTail = true;   // a new session starts at its tail
    }

    private void OnOutputLogChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        // A cleared log is a fresh start: follow its tail again.
        if (e.Action == NotifyCollectionChangedAction.Reset)
            _followTail = true;
    }

    private void OnScrollChanged(object? sender, ScrollChangedEventArgs e)
    {
        if (e.Source is not ScrollViewer scroll)
            return;

        if (e.ExtentDelta != default)
        {
            // The log grew: a new line is only interesting when we are following the tail.
            if (_followTail)
                FollowTail();

            return;
        }

        // Nothing was added, so the operator moved the view. Follow again only once they are
        // back at the newest line.
        if (e.OffsetDelta != default || e.ViewportDelta != default)
            _followTail = IsAtBottom(scroll);
    }

    private void FollowTail()
    {
        if (OutputListBox.ItemCount == 0)
            return;

        // Posted: the new line is not laid out yet when the collection reports it.
        Dispatcher.UIThread.Post(
            () => OutputListBox.ScrollIntoView(OutputListBox.ItemCount - 1),
            DispatcherPriority.Background);
    }

    /// <summary>True while the view sits at the newest line (a pixel of slack for rounding).</summary>
    private static bool IsAtBottom(ScrollViewer scroll) =>
        scroll.Offset.Y >= scroll.Extent.Height - scroll.Viewport.Height - 1;
}
