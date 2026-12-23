namespace Gumption.Station.ViewModels;

/// <summary>
/// Choosing a new settings PIN: the PIN, then the same again, in one window. One window,
/// not one for each: a program brought to the front as the first window closed left the
/// second opening behind it, where nothing typed reached it.
/// </summary>
public sealed class PinChoice
{
    /// <summary>The fewest digits a new PIN takes.</summary>
    public const int LeastDigits = 4;

    /// <summary>What the window asks first.</summary>
    public const string Choose = "Choose a settings PIN (4 or more digits)";

    /// <summary>What it asks once a PIN long enough was entered.</summary>
    public const string Again = "Enter the new PIN again";

    private string? _first;

    /// <summary>What to ask now.</summary>
    public string Prompt => _first is null ? Choose : Again;

    /// <summary>The PIN chosen, once it was entered twice alike; null until then.</summary>
    public string? Chosen { get; private set; }

    /// <summary>
    /// OK, with <paramref name="entered"/>. A PIN too short is asked for again; one long
    /// enough is asked for a second time; the second, if it is the first, is the PIN chosen,
    /// and if not, the choice starts over. Each time but the last, what is entered is
    /// cleared for the next.
    /// </summary>
    /// <returns>Whether the PIN is chosen, and what to tell the person, if anything.</returns>
    public (bool Done, string? Message) Ok(string entered)
    {
        if (_first is null)
        {
            if (entered.Length < LeastDigits)
            {
                return (false, $"Use at least {LeastDigits} digits");
            }

            _first = entered;
            return (false, null);
        }

        if (string.Equals(entered, _first, StringComparison.Ordinal))
        {
            Chosen = entered;
            return (true, null);
        }

        _first = null;
        return (false, "The two were different: choose again");
    }
}
