using System.Windows.Controls;

namespace GrblPilot.App.Controls;

/// <summary>
/// Reusable dark-themed pill group control bound to a <see cref="GrblPilot.UI.Controls.BitmaskFieldViewModel"/>.
/// Renders multi-select toggles for bitmasks and radio pills for exclusive enum settings.
/// </summary>
public partial class BitmaskField : UserControl
{
    public BitmaskField() => InitializeComponent();
}
