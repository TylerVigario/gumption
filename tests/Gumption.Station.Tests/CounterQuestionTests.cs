using Gumption.Configuration;
using Gumption.Data;
using Gumption.Fields;
using Gumption.Rendering;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>What a design asks staff to enter as the label is printed, such as a lot code (D26).</summary>
public sealed class CounterQuestionTests
{
    private static TestStation Station(TempFolder temp, string text)
    {
        TestStation station = TestStation.Starter(temp.File("station"), temp.File("site"));
        Sites.Edit(Path.Combine(temp.File("site"), "designs", "templates", "product-4x6.json"), "Packed {packDate:MM/dd/yyyy}", text);
        station.Clock.Now = new DateTime(2026, 12, 24, 12, 0, 0, DateTimeKind.Local);
        station.View.Initialize();
        Assert.False(station.View.HasLoadErrors, string.Join(Environment.NewLine, station.View.LoadErrors));
        return station;
    }

    private static async Task Settled(MainViewModel view)
    {
        for (int i = 0; i < 200 && !view.LabelPrintable && view.Problems.Count == 0; i++)
        {
            await Task.Delay(25, TestContext.Current.CancellationToken);
        }
    }

    private static string[] Log(TestStation station) =>
        File.ReadAllLines(station.Session.Config!.ResolveRuntimePath(station.Session.Station!.PrintLog!));

    [Theory]
    [InlineData("Lot code", "Lot code", true)]
    [InlineData(" Lot code (optional) ", "Lot code", false)]
    [InlineData("Lot code (Optional)", "Lot code", false)]
    public void AQuestionSaysWhetherItMayBeLeftEmpty(string format, string label, bool required) =>
        Assert.Equal(new CounterQuestion(label, required), CounterQuestions.Parse(format));

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    [InlineData("(optional)")]
    public void APlaceholderThatAsksNothingIsNoQuestion(string? format) => Assert.Null(CounterQuestions.Parse(format));

    [Fact]
    public async Task ALabelWaitsForItsLotAndPrintsAndLogsIt()
    {
        using var temp = new TempFolder();
        TestStation station = Station(temp, "Lot {ask:Lot code}");
        MainViewModel view = station.View;
        Assert.Empty(view.Entries);

        view.SelectedProduct = view.VisibleProducts[0];
        await Settled(view);
        CounterEntry lot = Assert.Single(view.Entries);
        Assert.Equal(("Lot code", true, 1), (lot.Label, lot.IsMissing, view.EntryCount));
        Assert.False(view.PrintCommand.CanExecute(null));
        Assert.Equal("Lot code is not entered", Assert.Single(view.Problems));
        Assert.Equal((NoticeKind.Waiting, "Not ready to print: Lot code is not entered"), (view.NoteKind, view.NoteText)); // Nothing is wrong with it (D63).
        Assert.Equal(view.NoteText, view.NoteSaid);

        lot.Text = "   ";
        await Settled(view);
        Assert.False(view.LabelPrintable);

        lot.Text = " A-17 ";
        await Settled(view);
        Assert.True(view.LabelPrintable, string.Join(Environment.NewLine, view.Problems));
        await view.PrintCommand.ExecuteAsync(null);
        Assert.EndsWith(",packed,entered,bestby,price,size", Log(station)[0], StringComparison.Ordinal);
        Assert.EndsWith(",2026-12-24,Lot code: A-17,,7.99,8 oz", Log(station)[^1], StringComparison.Ordinal);

        // More of the same product: the lot is still there, and still shown.
        Assert.Equal(" A-17 ", Assert.Single(view.Entries).Text);
    }

    [Fact]
    public async Task ALotDoesNotFollowToAnotherProduct()
    {
        using var temp = new TempFolder();
        TestStation station = Station(temp, "Lot {ask:Lot code}");
        MainViewModel view = station.View;
        view.SelectedProduct = view.VisibleProducts[0];
        view.Entries[0].Text = "A17";
        await Settled(view);
        Assert.True(view.LabelPrintable);

        view.SelectedProduct = view.VisibleProducts[1];
        await Settled(view);
        Assert.Empty(Assert.Single(view.Entries).Text);
        Assert.False(view.LabelPrintable);
    }

    [Fact]
    public async Task ALotDoesNotFollowToAnotherDay()
    {
        using var temp = new TempFolder();
        TestStation station = Station(temp, "Lot {ask:Lot code}");
        MainViewModel view = station.View;
        view.SelectedProduct = view.VisibleProducts[0];
        view.Entries[0].Text = "A17";
        await Settled(view);

        station.Clock.Now = station.Clock.Now.AddDays(1);
        await view.PrintCommand.ExecuteAsync(null);
        Assert.Equal("NOT PRINTED: it is a new day, so what was entered for the label is cleared. Check the label, and press Print again", view.StatusMessage);
        Assert.False(File.Exists(station.Session.Config!.ResolveRuntimePath(station.Session.Station!.PrintLog!)));
        Assert.Empty(view.Entries[0].Text);
    }

    [Fact]
    public async Task AnOptionalQuestionMayBeLeftEmpty()
    {
        using var temp = new TempFolder();
        TestStation station = Station(temp, "Lot {ask:Lot code (optional)}");
        MainViewModel view = station.View;
        view.SelectedProduct = view.VisibleProducts[0];
        await Settled(view);
        CounterEntry lot = Assert.Single(view.Entries);
        Assert.Equal(("Lot code (optional)", false), (lot.Label, lot.IsMissing));
        Assert.True(view.LabelPrintable, string.Join(Environment.NewLine, view.Problems));
        await view.PrintCommand.ExecuteAsync(null);
        Assert.EndsWith(",2026-12-24,,,7.99,8 oz", Log(station)[^1], StringComparison.Ordinal);
    }

    [Fact]
    public void TheOnScreenKeyboardTypesWhereItWasLastSentTo()
    {
        using var temp = new TempFolder();
        MainViewModel view = Station(temp, "Lot {ask:Lot code}").View;
        view.SelectedProduct = view.VisibleProducts[0];
        view.TypeInto(view.Entries[0]);
        view.KeyCommand.Execute("A");
        view.KeyCommand.Execute("7");
        view.KeyBackspaceCommand.Execute(null);
        Assert.Equal(("A", string.Empty), (view.Entries[0].Text, view.SearchText));

        view.TypeInto(null);
        view.KeyCommand.Execute("T");
        Assert.Equal(("A", "T"), (view.Entries.FirstOrDefault()?.Text ?? "A", view.SearchText));
    }

    /// <summary>The checks run with no one to ask: the rest of the label is checked, and a question is no fault.</summary>
    [Fact]
    public void ThePreflightDoesNotFaultADesignForAsking()
    {
        using var temp = new TempFolder();
        TestStation plain = TestStation.Starter(temp.File("plain"), temp.File("plain-site"));
        plain.View.Initialize();
        TestStation asks = Station(temp, "Lot {ask:Lot code}");
        PreflightStatus[] Statuses(TestStation s) => [.. Preflight.Run(s.Session.Config!, s.Session.Station!, s.Session.Products).Select(r => r.Status)];
        Assert.Equal(Statuses(plain), Statuses(asks));
    }

    [Fact]
    public void AQuestionIsAskedOnceAndOnlyWhereItsElementPrints()
    {
        ZoneSpec Zone(string id, string text, string? when = null) => new()
        {
            Id = id, X = Length.Zero, Y = Length.Zero, Width = Length.Parse("1in"), Height = Length.Parse("1in"), Text = text, When = when,
        };
        using var temp = new TempFolder();
        TestStation station = Station(temp, "x");
        TemplateSpec template = station.Session.Config!.Templates[0];
        template.Zones.Clear();
        template.Zones.Add(Zone("a", "Lot {ask:Lot code (optional)}"));
        template.Zones.Add(Zone("b", "{ask:lot code}"));
        template.Zones.Add(Zone("c", "{ask:Cage}", "{eggs}"));
        FieldContext For(string eggs) => new(Product.FromFields("1", new Dictionary<string, string> { ["eggs"] = eggs }), station.Session.Station!, template, DateTime.Today);

        Assert.Equal([new CounterQuestion("Lot code", true)], CounterQuestions.For(template, For("")));
        Assert.Equal([new CounterQuestion("Lot code", true), new CounterQuestion("Cage", true)], CounterQuestions.For(template, For("yes")));
        Assert.Equal("Cage", CounterQuestions.StandIns(template, station.Session.Products[0])["cage"]);
    }

    [Fact]
    public void AskingNothingIsAnError()
    {
        using var temp = new TempFolder();
        TestStation station = Station(temp, "x");
        station.Session.Config!.Templates[0].Zones.First(z => z.Type == ZoneType.Text).Text = "Lot {ask}";
        Assert.Contains(ConfigLoader.Validate(station.Session.Config!), i => i.Severity == IssueSeverity.Error && i.Message.StartsWith("{ask} does not say what to ask", StringComparison.Ordinal));
    }
}
