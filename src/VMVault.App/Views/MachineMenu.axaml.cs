using Avalonia.Controls;

namespace VMVault.App.Views;

/// <summary>Context menu for a machine row (MachineRowViewModel as DataContext).</summary>
public partial class MachineMenu : ContextMenu
{
    public MachineMenu() => InitializeComponent();
    protected override Type StyleKeyOverride => typeof(ContextMenu);
}
