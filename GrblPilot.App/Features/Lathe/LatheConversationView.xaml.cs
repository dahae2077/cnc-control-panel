/*
 * LatheConversationView.xaml.cs - part of ioSender App (WPF)
 *
 * v0.01 / 2026-10-17 / Io Engineering (Terje Io)
 */

using System.Windows.Controls;

namespace GrblPilot.App.Features.Lathe;

/// <summary>
/// The console's talk — what the operator said, what the console answered, and the line to say it
/// with. Everything it does lives in <c>LatheConversationViewModel</c> behind
/// <c>LatheViewModel.Conversation</c>.
/// </summary>
public partial class LatheConversationView : UserControl
{
    public LatheConversationView() => InitializeComponent();
}
