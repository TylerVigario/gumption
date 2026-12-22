using System.Windows.Input;

namespace Gumption.Station.ViewModels;

/// <summary>What a key that types no digit does in the settings PIN window.</summary>
public enum PinKey
{
    /// <summary>Nothing: the key does what it does anywhere, as Tab moves between the buttons.</summary>
    None,

    /// <summary>Takes off the last digit, as the keypad's ⌫ does.</summary>
    Backspace,

    /// <summary>Takes off every digit, as the keypad's C does.</summary>
    Clear,

    /// <summary>As OK.</summary>
    Ok,

    /// <summary>As Cancel.</summary>
    Cancel,
}

/// <summary>
/// The digits entered in the settings PIN window, tapped on its keypad or typed on a
/// keyboard. A keyboard types into the window as soon as it opens, with nothing to click
/// first: the person at the counter has the PIN in their head, not a place to put it.
/// </summary>
public sealed class PinEntry
{
    /// <summary>The most digits a PIN takes; a longer one is no more use at a counter.</summary>
    public const int MostDigits = 12;

    /// <summary>The digits so far.</summary>
    public string Entered { get; private set; } = string.Empty;

    /// <summary>What the window shows of them: a dot each, never the digit.</summary>
    public string Dots => new('●', Entered.Length);

    /// <summary>
    /// What a key that types no digit does. Enter, the number pad's too, is OK; Esc is
    /// Cancel; Delete clears, as the keypad's C does.
    /// </summary>
    public static PinKey For(Key key) => key switch
    {
        Key.Back => PinKey.Backspace,
        Key.Delete => PinKey.Clear,
        Key.Enter => PinKey.Ok,
        Key.Escape => PinKey.Cancel,
        _ => PinKey.None,
    };

    /// <summary>
    /// Adds the digits 0 to 9 in <paramref name="text"/>, from the keypad or a keyboard,
    /// up to <see cref="MostDigits"/>. Anything else is left out: a PIN is checked as the
    /// digits it was made from, and no other key could type it again.
    /// </summary>
    /// <returns>Whether a digit was added.</returns>
    public bool Type(string text)
    {
        int before = Entered.Length;
        foreach (char ch in text)
        {
            if (char.IsAsciiDigit(ch) && Entered.Length < MostDigits)
            {
                Entered += ch;
            }
        }

        return Entered.Length > before;
    }

    /// <summary>Takes off the last digit.</summary>
    public void Backspace() => Entered = Entered.Length > 0 ? Entered[..^1] : string.Empty;

    /// <summary>Takes off every digit.</summary>
    public void Clear() => Entered = string.Empty;
}
