using System.Windows.Input;

namespace Gumption.Station.ViewModels;

/// <summary>Where the Design screen's keyboard is, as its arrow keys and Delete see it.</summary>
public enum KeysAt
{
    /// <summary>The label, a button, or nothing: nothing there uses the arrows or Delete itself.</summary>
    Label,

    /// <summary>A text field or a drop-down, whose arrows and Delete are for its text or its choices.</summary>
    Field,

    /// <summary>A list, or a row of choices, whose arrows move through it.</summary>
    List,

    /// <summary>The Elements list: its arrows move through it, and what it lists are the elements.</summary>
    Elements,
}

/// <summary>
/// What the Design screen's arrow keys and Delete do to the selected element. They move it
/// and delete it only where nothing else uses them: in a field the arrows move through its
/// text, and in a list through the list, as a keyboard and a screen reader expect, so a
/// key meant for the list never moves the element or deletes it. Delete in the Elements
/// list deletes the element, as Delete does to what a list holds.
/// </summary>
public static class DesignKeys
{
    /// <summary>
    /// How far, in DIU, <paramref name="key"/> moves the selected element with the keyboard
    /// <paramref name="at"/> there: 1, or 10 when <paramref name="tenfold"/>; null if it
    /// does not move it.
    /// </summary>
    public static (double X, double Y)? Move(KeysAt at, Key key, bool tenfold)
    {
        if (at != KeysAt.Label)
        {
            return null;
        }

        double step = tenfold ? 10 : 1;
        return key switch
        {
            Key.Left => (-step, 0),
            Key.Right => (step, 0),
            Key.Up => (0, -step),
            Key.Down => (0, step),
            _ => null,
        };
    }

    /// <summary>
    /// Whether <paramref name="key"/> undoes, true, or redoes, false, a change to the
    /// designs; null if it does neither. A field first takes back what is being typed in it,
    /// <paramref name="fieldCanUndo"/> and <paramref name="fieldCanRedo"/>, as every Windows
    /// field does.
    /// </summary>
    public static bool? Undoes(Key key, ModifierKeys held, bool fieldCanUndo, bool fieldCanRedo) => (key, held) switch
    {
        (Key.Z, ModifierKeys.Control) => fieldCanUndo ? null : true,
        (Key.Y, ModifierKeys.Control) or (Key.Z, ModifierKeys.Control | ModifierKeys.Shift) => fieldCanRedo ? null : false,
        _ => null,
    };

    /// <summary>True if <paramref name="key"/> deletes the selected element with the keyboard <paramref name="at"/> there.</summary>
    public static bool Deletes(KeysAt at, Key key) => key == Key.Delete && at is KeysAt.Label or KeysAt.Elements;
}
