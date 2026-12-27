using Gumption.Rendering;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>Why a product is marked to check, said beside its label (D53).</summary>
public sealed class ProductChecksTests
{
    private static MainViewModel Start(TempFolder temp, Action<string>? change = null)
    {
        TestStation station = TestStation.Starter(temp.File("station"), temp.File("site"));
        change?.Invoke(temp.File("site"));
        station.View.Initialize();
        Assert.False(station.View.HasLoadErrors, string.Join(Environment.NewLine, station.View.LoadErrors));
        return station.View;
    }

    private static async Task Show(MainViewModel view, string code)
    {
        view.SelectedProduct = view.VisibleProducts.Single(p => p.Code == code);
        for (int i = 0; i < 200 && !view.LabelPrintable && view.Problems.Count == 0; i++)
        {
            await Task.Delay(25, TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task ALabelThatPrintsWithoutAStatementSaysSoInBriefAndInFull()
    {
        using var temp = new TempFolder();
        MainViewModel view = Start(temp, site =>
        {
            string path = Path.Combine(site, "sample", "products.csv");
            string header = File.ReadLines(path).First();
            File.WriteAllLines(path, [header, string.Join(',', header.Split(',').Select(c => c switch { "itemNumber" => "900001", "name" => "Plain Nuts", "price" => "4.99", _ => string.Empty }))]);
        });
        await Show(view, "900001");
        Assert.True(view.LabelPrintable, string.Join(Environment.NewLine, view.Problems));
        Assert.Contains("no ingredients", view.Checks);
        Assert.StartsWith("Prints, but: no ingredients; no allergens; no net weight or count", view.ChecksText, StringComparison.Ordinal);
        Assert.Contains(Preflight.NoNetQuantity, view.Checks); // In full, with the rule.
        Assert.False(view.ShowsAllChecks);
        view.ToggleChecksCommand.Execute(null);
        Assert.True(view.ShowsAllChecks);

        view.SelectedProduct = null;
        Assert.Empty(view.Checks);
        Assert.Empty(view.ChecksText);
        Assert.False(view.ShowsAllChecks);
    }

    /// <summary>What stops a label is said in red and is what to act on; the rest would only bury it.</summary>
    [Fact]
    public async Task ALabelThatCannotPrintSaysOnlyWhatStopsIt()
    {
        using var temp = new TempFolder();
        MainViewModel view = Start(temp);
        await Show(view, "100001");
        Assert.NotEmpty(view.Checks);
        Sites.Edit(Path.Combine(temp.File("site"), "designs", "templates", "product-4x6.json"), "Packed {packDate:MM/dd/yyyy}", "{packDate:MM/dd/yy} {ask:Lot code}");
        view.ReloadCommand.ExecuteAndWait();
        await Show(view, "100001");
        Assert.False(view.LabelPrintable);
        Assert.NotEmpty(view.Problems);
        Assert.Empty(view.Checks);

        view.Entries[0].Text = "A17";
        await Show(view, "100001");
        Assert.True(view.LabelPrintable);
        Assert.NotEmpty(view.Checks);
    }

    /// <summary>The marks are shapes to look at, so each has words as well.</summary>
    [Fact]
    public async Task TheStatusBarCountsEachMarkAndEachRowHasItsWords()
    {
        using var temp = new TempFolder();
        MainViewModel view = Start(temp);
        for (int i = 0; i < 200 && view.StatusCounts.Count == 0; i++)
        {
            await Task.Delay(25, TestContext.Current.CancellationToken);
        }

        Assert.Equal(["0 ok", "4 to check", "0 cannot print"], view.StatusCounts.Select(c => c.Text));
        Assert.Empty(view.PreflightSummary);
        Assert.All(view.VisibleProducts, p => Assert.Equal("Prints, with something to check", p.StatusText));
    }

    [Theory]
    [InlineData("no ingredients", "no ingredients")]
    [InlineData("weight: no letter height for this product, so its letters are small (21 CFR 101.7(i))", "weight: no letter height for this product")]
    [InlineData("allergens: it says \"Tree Nuts; other (all)\" and not which: name each kind (21 U.S.C. 321(qq))", "allergens: it says \"Tree Nuts; other (all)\" and not which: name each kind")]
    [InlineData("no net weight or count; the panel must declare one", "no net weight or count")]
    public void AFindingInBriefIsItsFirstClause(string finding, string brief) => Assert.Equal(brief, Preflight.Brief(finding));
}
