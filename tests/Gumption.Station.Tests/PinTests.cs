using System.Windows.Input;
using System.Xml.Linq;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>The settings PIN window: its keypad, and a keyboard typing into it.</summary>
public sealed class PinTests
{
    /// <summary>Digits tapped on the keypad and typed on a keyboard make one PIN, shown as dots.</summary>
    [Fact]
    public void TappedAndTypedDigitsMakeOnePinShownAsDots()
    {
        var entry = new PinEntry();

        Assert.True(entry.Type("1"));
        Assert.True(entry.Type("23"));

        Assert.Equal("123", entry.Entered);
        Assert.Equal("●●●", entry.Dots);
    }

    /// <summary>
    /// Only 0 to 9 are taken: a PIN is checked as the digits it was made from, and a letter,
    /// a space or another script's digit is a key no keypad could type again.
    /// </summary>
    [Theory]
    [InlineData("a")]
    [InlineData(" ")]
    [InlineData("\u0663")]
    [InlineData("\uFF15")]
    public void OnlyTheDigitsZeroToNineAreTaken(string typed)
    {
        var entry = new PinEntry();
        entry.Type("7");

        Assert.False(entry.Type(typed));
        Assert.Equal("7", entry.Entered);
    }

    [Fact]
    public void APinTakesTwelveDigitsAtMost()
    {
        var entry = new PinEntry();

        entry.Type("1234567890123");

        Assert.Equal("123456789012", entry.Entered);
        Assert.False(entry.Type("4"));
    }

    [Fact]
    public void BackspaceTakesOffOneDigitAndClearTakesOffAll()
    {
        var entry = new PinEntry();
        entry.Type("1234");

        entry.Backspace();
        Assert.Equal("123", entry.Entered);

        entry.Clear();
        Assert.Equal(string.Empty, entry.Entered);

        entry.Backspace();
        Assert.Equal(string.Empty, entry.Entered);
    }

    /// <summary>
    /// The keys that type no digit do what the window's buttons do: Enter, the number
    /// pad's too, is OK, Esc is Cancel, Delete is C and Backspace is ⌫. Any other, such as
    /// Tab, is left to do what it does anywhere.
    /// </summary>
    [Theory]
    [InlineData(Key.Back, PinKey.Backspace)]
    [InlineData(Key.Delete, PinKey.Clear)]
    [InlineData(Key.Enter, PinKey.Ok)]
    [InlineData(Key.Escape, PinKey.Cancel)]
    [InlineData(Key.Tab, PinKey.None)]
    [InlineData(Key.Space, PinKey.None)]
    public void AKeyThatTypesNoDigitDoesWhatItsButtonDoes(Key key, PinKey expected) =>
        Assert.Equal(expected, PinEntry.For(key));

    /// <summary>
    /// A keyboard types into the window as soon as it opens: the window takes the keyboard
    /// when it loads, and reads keys before any button in it does, so nothing has to be
    /// clicked first, and Enter after a tapped digit answers OK rather than tapping it again.
    /// </summary>
    [Fact]
    public void AKeyboardTypesIntoTheWindowAsItOpens()
    {
        string folder = Path.Combine(Repo.Root, "src", "Gumption.Station");
        XElement window = XDocument.Load(Path.Combine(folder, "PinWindow.xaml")).Root!;

        Assert.Equal("OnTyped", (string?)window.Attribute("PreviewTextInput"));
        Assert.Equal("OnKey", (string?)window.Attribute("PreviewKeyDown"));

        string code = File.ReadAllText(Path.Combine(folder, "PinWindow.xaml.cs"));
        Assert.Matches(@"_entry\.Type\(e\.Text\)", code);
        Assert.Matches(@"switch \(PinEntry\.For\(e\.Key\)\)", code);
    }
}
