using System.Globalization;
using System.Xml.Linq;
using Gumption.Configuration;
using Gumption.Rendering;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>
/// A product's mark in the list is for the label that picking it brings up (D78): on its usual
/// design, or on another chosen for it while that label is on the screen or ticked.
/// </summary>
public sealed class ProductMarksTests
{
    private const string Usual = "product-4x6";

    /// <summary>A design no product's ingredients fit, and one whose weight is as tall as its panel needs.</summary>
    private const string Tight = "tight-4x6", Clean = "clean-4x6";

    /// <summary>Adds the two designs to the starter's in <paramref name="site"/>.</summary>
    internal static void AddDesigns(string site)
    {
        string designs = Path.Combine(site, "designs", "templates");
        string usual = File.ReadAllText(Path.Combine(designs, Usual + ".json"));
        Add(Tight, "Tight label", ("\"height\": \"156diu\"", "\"height\": \"8diu\""));
        Add(Clean, "Clean label", ("\"minLetterHeightField\": \"netQuantityMinHeight\"", "\"minLetterHeight\": \"0.125in\""));

        void Add(string id, string name, (string From, string To) change)
        {
            Assert.Contains(change.From, usual, StringComparison.Ordinal);
            File.WriteAllText(Path.Combine(designs, id + ".json"), usual
                .Replace($"\"id\": \"{Usual}\"", $"\"id\": \"{id}\"", StringComparison.Ordinal)
                .Replace("Product label 4 x 6", name, StringComparison.Ordinal)
                .Replace(change.From, change.To, StringComparison.Ordinal));
        }
    }

    private static async Task<MainViewModel> Open(TempFolder temp, bool marked = true)
    {
        TestStation station = TestStation.Starter(temp.File("station"), temp.File("site"));
        AddDesigns(temp.File("site"));
        await station.View.LoadAsync();
        Assert.False(station.View.HasLoadErrors, string.Join(Environment.NewLine, station.View.LoadErrors));
        if (marked)
        {
            await Waiting.Until(() => station.View.StatusCounts.Count > 0);
        }

        return station.View;
    }

    private static ProductRow Row(MainViewModel view, string code) => view.VisibleProducts.Single(p => p.Code == code);

    private static TemplateSpec Design(MainViewModel view, string id) => view.Templates.Single(t => t.Id == id);

    /// <summary>The list's marks, one letter each: r, prints and needs a look; o, prints; b, cannot print; and a dot, not checked.</summary>
    private static string Marks(MainViewModel view) => string.Concat(view.VisibleProducts.Select(p => p.Status switch
    {
        PreflightStatus.Ok => 'o',
        PreflightStatus.Review => 'r',
        PreflightStatus.Blocked => 'b',
        _ => '.',
    }));

    private static string Counts(MainViewModel view) => string.Join(", ", view.StatusCounts.Select(c => c.Text));

    /// <summary>Waits for the marks, then for whatever is still being checked, and says they are the same.</summary>
    private static async Task Become(MainViewModel view, string marks)
    {
        await Waiting.Until(() => Marks(view) == marks);
        await Task.Delay(150, TestContext.Current.CancellationToken);
        Assert.Equal(marks, Marks(view));
        Assert.Equal(string.Create(CultureInfo.InvariantCulture, $"{marks.Count(m => m == 'o')} ok, {marks.Count(m => m == 'r')} to check, {marks.Count(m => m == 'b')} cannot print"), Counts(view));
    }

    [Fact]
    public void AProductsMarkFollowsTheDesignItsLabelIsOnAndGoesBackWithTheNextProduct() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        MainViewModel view = await Open(temp);
        await Become(view, "rrrr");
        StatusCount[] counts = [.. view.StatusCounts];

        view.SelectedProduct = Row(view, "100003");
        await Become(view, "rrrr");
        view.SelectedTemplate = Design(view, Tight);
        await Become(view, "rrbr");
        Assert.Equal("Cannot print", Row(view, "100003").StatusText);
        await Waiting.Until(() => view.NoteKind == NoticeKind.Problem); // As the note under its label says.

        view.SelectedTemplate = Design(view, Clean);
        await Become(view, "rror");
        await Waiting.Until(() => view.LabelPrintable && view.NoteKind == NoticeKind.None);

        view.SelectedProduct = Row(view, "100001");
        Assert.Equal(Usual, view.SelectedTemplate!.Id);
        await Become(view, "rrrr");

        view.SelectedProduct = Row(view, "100003");
        view.SelectedTemplate = Design(view, Tight);
        Assert.Equal("rrbr", Marks(view)); // Known already.
        view.SelectedProduct = null;
        await Become(view, "rrrr");

        // Changed where they are: new ones would be said again by a screen reader, all three.
        Assert.Equal(counts, view.StatusCounts);
    });

    /// <summary>What is found of a design comes later than the choice of it, and may no longer be wanted.</summary>
    [Fact]
    public void ADesignLeftBeforeItWasCheckedMarksNothing() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        MainViewModel view = await Open(temp);
        view.SelectedProduct = Row(view, "100003");
        view.SelectedTemplate = Design(view, Tight);
        view.SelectedTemplate = Design(view, Usual);
        await Become(view, "rrrr");
        view.SelectedTemplate = Design(view, Tight);
        view.SelectedTemplate = Design(view, Clean);
        await Become(view, "rror");
    });

    [Fact]
    public void ADesignChosenWhileTheListIsStillCheckedIsWhatTheMarkEndsAs() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        MainViewModel view = await Open(temp, marked: false);
        view.SelectedProduct = Row(view, "100002");
        view.SelectedTemplate = Design(view, Tight);
        await Become(view, "rbrr");
    });

    /// <summary>Picking a ticked product brings its ticked label back, design and all, so its mark stays that label's.</summary>
    [Fact]
    public void ATickedProductKeepsTheMarkOfTheLabelItWasTickedWith() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        MainViewModel view = await Open(temp);
        ProductRow ticked = Row(view, "100002");
        view.SelectedProduct = ticked;
        view.SelectedTemplate = Design(view, Tight);
        view.Tick(ticked);
        await Become(view, "rbrr");

        view.SelectedProduct = Row(view, "100003");
        await Become(view, "rbrr");
        view.SelectedProduct = ticked;
        Assert.Equal(Tight, view.SelectedTemplate!.Id);
        view.SelectedTemplate = Design(view, Clean); // Changed in the run.
        await Become(view, "rorr");
        view.SelectedProduct = Row(view, "100003");
        await Become(view, "rorr");

        view.Untick(ticked);
        await Become(view, "rrrr");
    });

    [Fact]
    public void AnUntickedLabelStillOnTheScreenKeepsItsMark() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        MainViewModel view = await Open(temp);
        ProductRow ticked = Row(view, "100002");
        view.SelectedProduct = ticked;
        view.SelectedTemplate = Design(view, Tight);
        view.Tick(ticked);
        view.Untick(ticked);
        await Become(view, "rbrr");

        view.Tick(ticked);
        view.ClearRun(); // Which takes it off the screen too.
        await Become(view, "rrrr");
    });

    /// <summary>Picking a product with several labels in the run brings the last of them.</summary>
    [Fact]
    public void OfSeveralLabelsInTheRunTheLastIsTheOneMarked() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        MainViewModel view = await Open(temp);
        ProductRow ticked = Row(view, "100002");
        view.SelectedProduct = ticked;
        view.SelectedTemplate = Design(view, Tight);
        view.Tick(ticked);
        Assert.True(view.AddAnother(view.Run[0]));
        view.SelectedTemplate = Design(view, Clean);
        Assert.Equal([Tight, Clean], view.Run.Select(l => l.Design));
        view.SelectedProduct = Row(view, "100003");
        await Become(view, "rorr");
        view.RemoveFromRun(view.Run[1]);
        await Become(view, "rbrr");
        view.SelectedProduct = ticked;
        Assert.Equal(Tight, view.SelectedTemplate!.Id);
    });

    /// <summary>
    /// The counts change without being said, since only their numbers do. The picker shows a
    /// design's name alone: with the mark in it, a small screen with large text had no room
    /// for the label.
    /// </summary>
    [Fact]
    public void TheScreenSaysNoCountsAtAChoiceAndLeavesTheNameItsRoom()
    {
        XDocument screen = XDocument.Load(Path.Combine(Repo.Root, "src", "Gumption.Station", "MainWindow.xaml"));
        XElement Named(string name) => screen.Descendants().Single(e => e.Attributes().Any(a => a.Name.LocalName == "Name" && a.Value == name && a.Name.NamespaceName.Length > 0));
        XElement count = Named("Counts").Descendants().Single(e => e.Name.LocalName == "TextBlock");
        Assert.Equal("True", count.Attributes().Single(a => a.Name.LocalName == "Announce.ExceptNumbers").Value);
        XElement picker = Named("TemplatePicker");
        Assert.DoesNotContain(picker.Elements(), e => e.Name.LocalName == "ComboBox.ItemTemplate");
        Assert.Contains(picker.Descendants(), e => e.Name.LocalName == "MultiBinding" && e.Attribute("ConverterParameter")?.Value == "named");
    }

    /// <summary>What was found of a design is not kept past a reload, which may have changed it.</summary>
    [Fact]
    public void AReloadForgetsWhatWasFoundOfTheOtherDesigns() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        MainViewModel view = await Open(temp);
        view.SelectedProduct = Row(view, "100003");
        view.SelectedTemplate = Design(view, Tight);
        await Become(view, "rrbr");

        Sites.Edit(Path.Combine(temp.File("site"), "designs", "templates", Tight + ".json"), "\"height\": \"8diu\"", "\"height\": \"156diu\"");
        await view.ReloadCommand.ExecuteAsync(null);
        await Become(view, "rrrr");
        view.SelectedProduct = Row(view, "100003");
        view.SelectedTemplate = Design(view, Tight);
        await Become(view, "rrrr");
    });

    [Fact]
    public void ThePickerSaysWhichDesignIsTheUsualOne() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        MainViewModel view = await Open(temp);
        Assert.Equal((null, string.Empty, string.Empty), (view.UsualDesign, view.UsualDesignText, view.DesignHelp));

        view.SelectedProduct = Row(view, "100001");
        Assert.Equal((Usual, string.Empty, "The usual design for this product"), (view.UsualDesign?.Id, view.UsualDesignText, view.DesignHelp));
        string[] changed = Told(view, () => view.SelectedTemplate = Design(view, Clean));
        Assert.Equal(("Usual: Product label 4 x 6", "Usual design: Product label 4 x 6"), (view.UsualDesignText, view.DesignHelp));
        Assert.Contains(nameof(MainViewModel.UsualDesignText), changed);
        Assert.Contains(nameof(MainViewModel.DesignHelp), changed);

        view.SelectedProduct = Row(view, "100002");
        Assert.Empty(view.UsualDesignText);
        view.SelectedProduct = null;
        Assert.Equal((null, string.Empty, string.Empty), (view.UsualDesign, view.UsualDesignText, view.DesignHelp));

        var tag = new UsualDesignTag();
        string Say(object? item, object? usual, string? how = null) => (string)tag.Convert([item!, usual!], typeof(string), how!, CultureInfo.InvariantCulture);
        TemplateSpec one = Design(view, Usual), other = Design(view, Clean);
        Assert.Equal(["Usual", "", "", ""], [Say(one, one), Say(other, one), Say(one, null), Say(null, one)]);
        Assert.Equal(["Product label 4 x 6, usual", "Clean label", "Product label 4 x 6"], [Say(one, one, "named"), Say(other, one, "named"), Say(one, null, "named")]);
    });

    private static string[] Told(MainViewModel view, Action change)
    {
        var names = new List<string>();
        void Heard(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => names.Add(e.PropertyName ?? string.Empty);
        view.PropertyChanged += Heard;
        change();
        view.PropertyChanged -= Heard;
        return [.. names];
    }
}
