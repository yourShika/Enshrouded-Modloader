using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Esl.Launcher.Controls;

/// <summary>A button that opens its ContextMenu below itself, for the rarer actions of a row or page.</summary>
public sealed class MenuButton : Button
{
    protected override void OnClick()
    {
        base.OnClick();
        Prepare();
        if (ContextMenu != null)
            ContextMenu.IsOpen = true;
    }

    // The menu is no child of the button, so it does not inherit the data.
    internal void Prepare()
    {
        if (ContextMenu is not ContextMenu menu)
            return;
        menu.DataContext = DataContext;
        menu.PlacementTarget = this;
        menu.Placement = PlacementMode.Bottom;
    }

    protected override void OnContextMenuOpening(ContextMenuEventArgs e)
    {
        Prepare();
        base.OnContextMenuOpening(e);
    }
}
