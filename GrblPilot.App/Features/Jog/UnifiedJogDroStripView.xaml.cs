using System.Windows.Controls;

namespace GrblPilot.App.Features.Jog;

/// <summary>
/// Unified 6-axis Jog &amp; DRO inline strip widget (Strategy 1).
/// DataContext is the shell <c>MainViewModel</c> (binds <c>Status</c> and <c>Jog</c>).
/// </summary>
public partial class UnifiedJogDroStripView : UserControl
{
    public UnifiedJogDroStripView() => InitializeComponent();
}
