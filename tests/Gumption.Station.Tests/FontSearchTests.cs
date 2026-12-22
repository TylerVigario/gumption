using System.Xml.Linq;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>Finding a font family on the Design screen by what is typed.</summary>
public sealed class FontSearchTests
{
    /// <summary>Made-up families, in the order a computer's are listed: alphabetical.</summary>
    private static readonly string[] Families =
    [
        "Acme Sans",
        "Acme Sans Condensed",
        "Artisans Script",
        "Brook Serif",
        "Cascade Mono",
        "Noto Sans",
        "Old Sans Light",
        "Sansome Display",
    ];

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void NothingTypedListsEveryFamily(string typed) =>
        Assert.Equal(Families, FontSearch.Find(Families, typed, "Brook Serif"));

    /// <summary>The field opens showing the face's family: the list is every family, to browse from it.</summary>
    [Theory]
    [InlineData("Brook Serif")]
    [InlineData("brook serif ")]
    public void TheFamilyTheFaceHasListsEveryFamily(string typed)
    {
        Assert.Equal(Families, FontSearch.Find(Families, typed, "Brook Serif"));
        Assert.True(FontSearch.ListsEvery(typed, "Brook Serif"));
        Assert.False(FontSearch.ListsEvery("Brook", "Brook Serif"));
    }

    [Fact]
    public void APartOfTheNameFindsItWhereverItIs() =>
        Assert.Equal(["Acme Sans Condensed"], FontSearch.Find(Families, "cond", "Brook Serif"));

    [Fact]
    public void EveryWordTypedIsInTheNameFound()
    {
        Assert.Equal(["Old Sans Light"], FontSearch.Find(Families, "SANS light", "Brook Serif"));
        Assert.Equal(["Old Sans Light"], FontSearch.Find(Families, "light sans", "Brook Serif"));
    }

    /// <summary>
    /// A name that starts with what is typed, then a name with a word that does, then a name
    /// that only holds it; in the order given within each.
    /// </summary>
    [Fact]
    public void NamesThatStartWithWhatIsTypedComeFirst() =>
        Assert.Equal(
            ["Sansome Display", "Acme Sans", "Acme Sans Condensed", "Noto Sans", "Old Sans Light", "Artisans Script"],
            FontSearch.Find(Families, "sans", "Brook Serif"));

    [Fact]
    public void ANameNoFamilyHasFindsNone() =>
        Assert.Empty(FontSearch.Find(Families, "Gothic", "Brook Serif"));

    /// <summary>
    /// Enter takes the family marked: searching, the best match, as the drop-down this
    /// replaced completed "Ari" to Arial; browsing, the face's own, so Enter changes nothing.
    /// </summary>
    [Fact]
    public void EnterTakesTheBestMatchOrTheFamilyTheFaceHas()
    {
        IReadOnlyList<string> found = FontSearch.Find(Families, "sans", "Brook Serif");
        Assert.Equal("Sansome Display", found[FontSearch.Marked(found, "sans", "Brook Serif")]);

        IReadOnlyList<string> all = FontSearch.Find(Families, "brook serif", "Brook Serif");
        Assert.Equal("Brook Serif", all[FontSearch.Marked(all, "brook serif", "Brook Serif")]);
    }

    /// <summary>With nothing to mark, Enter keeps what is typed: a font this computer does not have, named for one that does.</summary>
    [Fact]
    public void NothingIsMarkedWhenNothingMatchesOrTheFaceHasAFamilyNotListed()
    {
        Assert.Equal(-1, FontSearch.Marked(FontSearch.Find(Families, "Gothic", "Brook Serif"), "Gothic", "Brook Serif"));
        Assert.Equal(-1, FontSearch.Marked(Families, string.Empty, "Station Gothic"));
    }

    /// <summary>
    /// Both of a face's family fields find as they are typed, and hand on the family only
    /// when it is chosen, entered or left: letter by letter, a search would redraw the label
    /// as a face it is not, and change the design.
    /// </summary>
    [Fact]
    public void TheDesignScreensFamilyFieldsFindAsTheyAreTyped()
    {
        string folder = Path.Combine(Repo.Root, "src", "Gumption.Station");
        XDocument design = XDocument.Load(Path.Combine(folder, "DesignWindow.xaml"));
        List<string?> bound = [.. design.Descendants().Where(e => e.Name.LocalName == "FontFamilyBox").Select(e => (string?)e.Attribute("Family"))];
        Assert.Equal(["{Binding FaceFamily}", "{Binding FallbackFamily}"], bound);
        Assert.DoesNotContain(design.Descendants(), e => e.Name.LocalName == "ComboBox" && ((string?)e.Attribute("Text") ?? string.Empty).Contains("Family", StringComparison.Ordinal));

        XElement field = XDocument.Load(Path.Combine(folder, "FontFamilyBox.xaml")).Descendants().Single(e => e.Name.LocalName == "TextBox");
        Assert.Contains("UpdateSourceTrigger=Explicit", (string?)field.Attribute("Text"), StringComparison.Ordinal);
        Assert.Equal("OnTyped", (string?)field.Attribute("TextChanged"));
    }
}
