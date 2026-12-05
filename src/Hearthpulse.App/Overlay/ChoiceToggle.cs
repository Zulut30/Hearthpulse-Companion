using System.Windows.Controls.Primitives;

namespace Hearthpulse.App.Overlay;

/// <summary>
/// A toggle whose checked state comes only from the view model (the Library's tier shields and tribe chips): a click
/// runs the command and leaves <c>IsChecked</c> to its binding, so a press the view model refuses (the last tier on show)
/// changes nothing on screen. UI Automation's Toggle runs the same command.
/// </summary>
public class ChoiceToggle : ToggleButton
{
    private bool _clicking;

    protected override void OnClick()
    {
        // ToggleButton.OnClick toggles first and then runs the command; the toggle is skipped while it does.
        _clicking = true;
        try
        {
            base.OnClick();
        }
        finally
        {
            _clicking = false;
        }
    }

    protected override void OnToggle()
    {
        // The automation peer's Toggle calls this without a click.
        if (!_clicking && Command is { } command && command.CanExecute(CommandParameter))
        {
            command.Execute(CommandParameter);
        }
    }
}
