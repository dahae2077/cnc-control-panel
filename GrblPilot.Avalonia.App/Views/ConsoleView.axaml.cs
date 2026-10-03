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
using GrblPilot.UI.ViewModels;

namespace GrblPilot.Avalonia.App.Views;

/// <summary>
/// Console view: filterable Grbl response log with MDI input and auto-scroll.
/// </summary>
public partial class ConsoleView : UserControl
{
    private ConsoleViewModel? _viewModel;

    public ConsoleView()
    {
        InitializeComponent();

        DataContextChanged += OnDataContextChanged;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Subscribe(DataContext as ConsoleViewModel);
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
    }

    private void OnOutputLogChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        // Auto-scroll to the last item when new entries are added
        if (e.Action != NotifyCollectionChangedAction.Add || OutputListBox.ItemCount == 0)
            return;

        Dispatcher.UIThread.Post(
            () => OutputListBox.ScrollIntoView(OutputListBox.ItemCount - 1),
            DispatcherPriority.Background);
    }
}
