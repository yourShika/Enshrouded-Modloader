using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Esl.Launcher;

/// <summary>
/// A switch that never flips on its own: it runs its command and shows what the view model says afterwards.
/// So a refused change cannot leave it in the wrong position, and a screen reader, which toggles without a
/// click, has the same effect as the mouse.
/// </summary>
public sealed class CommandToggle : ToggleButton
{
    private bool isClick;

    protected override void OnClick()
    {
        isClick = true;
        base.OnClick();
        isClick = false;
    }

    protected override void OnToggle()
    {
        if (!isClick)
            OnClick();
    }
}

/// <summary>The same as a check box.</summary>
public sealed class CommandCheckBox : CheckBox
{
    private bool isClick;

    protected override void OnClick()
    {
        isClick = true;
        base.OnClick();
        isClick = false;
    }

    protected override void OnToggle()
    {
        if (!isClick)
            OnClick();
    }
}
