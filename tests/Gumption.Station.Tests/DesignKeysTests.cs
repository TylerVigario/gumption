using System.Windows.Input;
using System.Xml.Linq;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>What the Design screen's arrow keys and Delete do, by where the keyboard is.</summary>
public sealed class DesignKeysTests
{
    [Theory]
    [InlineData(Key.Left, -1, 0)]
    [InlineData(Key.Right, 1, 0)]
    [InlineData(Key.Up, 0, -1)]
    [InlineData(Key.Down, 0, 1)]
    public void TheArrowsMoveTheElementOneDiuFromTheLabel(Key key, double x, double y) =>
        Assert.Equal((x, y), DesignKeys.Move(KeysAt.Label, key, tenfold: false));

    [Fact]
    public void ShiftMovesItTen() =>
        Assert.Equal((0d, -10d), DesignKeys.Move(KeysAt.Label, Key.Up, tenfold: true));

    /// <summary>A field's arrows move through its text, and a list's through the list: never the element.</summary>
    [Theory]
    [InlineData(KeysAt.Field)]
    [InlineData(KeysAt.List)]
    [InlineData(KeysAt.Elements)]
    public void TheArrowsAreTheirsWhereAFieldOrAListHasTheKeyboard(KeysAt at)
    {
        foreach (Key key in (Key[])[Key.Left, Key.Right, Key.Up, Key.Down])
        {
            Assert.Null(DesignKeys.Move(at, key, tenfold: false));
            Assert.Null(DesignKeys.Move(at, key, tenfold: true));
        }
    }

    /// <summary>
    /// Delete deletes the element from the label, and from the Elements list, whose items are
    /// the elements; in a field it deletes text, and in another list, such as Designs, nothing.
    /// </summary>
    [Theory]
    [InlineData(KeysAt.Label, true)]
    [InlineData(KeysAt.Elements, true)]
    [InlineData(KeysAt.Field, false)]
    [InlineData(KeysAt.List, false)]
    public void DeleteDeletesTheElementOnlyFromTheLabelOrTheElementsList(KeysAt at, bool deletes) =>
        Assert.Equal(deletes, DesignKeys.Deletes(at, Key.Delete));

    [Theory]
    [InlineData(Key.Back)]
    [InlineData(Key.Space)]
    [InlineData(Key.Enter)]
    [InlineData(Key.A)]
    public void NoOtherKeyMovesOrDeletesIt(Key key)
    {
        Assert.Null(DesignKeys.Move(KeysAt.Label, key, tenfold: false));
        Assert.False(DesignKeys.Deletes(KeysAt.Label, key));
        Assert.False(DesignKeys.Deletes(KeysAt.Elements, key));
    }

    /// <summary>
    /// The label takes the keyboard, so the arrows can move the element after a list has had
    /// them; and it is named, for a screen reader reaching it with the Tab key.
    /// </summary>
    [Fact]
    public void TheLabelTakesTheKeyboardAndIsNamed()
    {
        XDocument design = XDocument.Load(Path.Combine(Repo.Root, "src", "Gumption.Station", "DesignWindow.xaml"));
        XName name = XName.Get("Name", "http://schemas.microsoft.com/winfx/2006/xaml");
        XElement surface = design.Descendants().Single(e => (string?)e.Attribute(name) == "Surface");
        Assert.Equal("True", (string?)surface.Attribute("Focusable"));
        Assert.False(string.IsNullOrWhiteSpace((string?)surface.Attribute("AutomationProperties.Name")));
    }
}
