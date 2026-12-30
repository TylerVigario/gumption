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
            File.WriteAllLines(path, [header, string.Join(',', header.Split(',').Select(c => c switch { "itemNumber" => "900001", "name" => "Plain Nuts", "price" => "4.99", "ingredients" => "Peanut-free nuts.", _ => string.Empty }))]);
        });
        await Show(view, "900001");
        Assert.True(view.LabelPrintable, string.Join(Environment.NewLine, view.Problems));
        Assert.Contains("no allergens", view.NoteLines);
        Assert.StartsWith("Prints, but: no allergens; no net weight or count", view.NoteText, StringComparison.Ordinal);
        Assert.Contains(Preflight.NoNetQuantity, view.NoteLines); // In full, with the rule.
        Assert.False(view.ShowsWholeNote);
        view.ToggleNoteCommand.Execute(null);
        Assert.True(view.ShowsWholeNote);

        view.SelectedProduct = null;
        Assert.Empty(view.NoteLines);
        Assert.Empty(view.NoteText);
        Assert.False(view.ShowsWholeNote);
    }

    /// <summary>
    /// Ingredients nobody has recorded stop a label rather than leave it to be looked at, and
    /// the product that says it needs none prints (D66).
    /// </summary>
    [Fact]
    public async Task ALabelWithNoIngredientsRecordedDoesNotPrintUntilItIsSaidToNeedNone()
    {
        using var temp = new TempFolder();
        MainViewModel view = Start(temp, site => File.WriteAllLines(Path.Combine(site, "sample", "products.csv"),
        [
            "itemNumber,name,price,fixedWeight,ingredients,noIngredientList",
            "900001,Snack Mix,4.99,8,,",
            "900002,Gift Tin,4.99,8,,yes",
        ]));

        await Show(view, "900001");
        Assert.False(view.LabelPrintable);
        Assert.Equal(NoticeKind.Problem, view.NoteKind);
        Assert.Equal("Will not print: ingredients: no ingredients recorded", view.NoteText);
        Assert.Contains("give it noIngredientList yes in the item values", Assert.Single(view.NoteLines), StringComparison.Ordinal);

        await Show(view, "900002");
        Assert.True(view.LabelPrintable, string.Join(Environment.NewLine, view.Problems));
        Assert.DoesNotContain(view.NoteLines, l => l.Contains("ingredient", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// What stops a label is a note as what is worth a look is, in brief until it is tapped,
    /// and says first what is wrong and then what staff have yet to enter (D63).
    /// </summary>
    [Fact]
    public async Task WhatStopsALabelIsANoteInBriefAndInFull()
    {
        using var temp = new TempFolder();
        MainViewModel view = Start(temp, site =>
        {
            string path = Path.Combine(site, "sample", "products.csv");
            string header = File.ReadLines(path).First();
            string ingredients = $"\"{string.Join(", ", Enumerable.Repeat("almonds roasted in oil", 400))}\"";
            File.WriteAllLines(path, [header, .. new[] { "900001", "900002" }.Select(code => string.Join(',', header.Split(',').Select(c => c switch { "itemNumber" => code, "name" => "Long List", "price" => "4.99", "ingredients" => ingredients, _ => string.Empty })))]);
            Sites.Edit(Path.Combine(site, "designs", "templates", "product-4x6.json"), "Packed {packDate:MM/dd/yyyy}", "{packDate:MM/dd/yy} {ask:Lot code}");
        });
        var said = new List<string>();
        view.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(view.NoteSaid) && view.NoteSaid.Length > 0)
            {
                said.Add(view.NoteSaid);
            }
        };
        await Show(view, "900001");
        Assert.Equal((NoticeKind.Problem, "Will not print:"), (view.NoteKind, view.NoteOpening));
        Assert.Equal(view.Problems, view.NoteLines);
        Assert.StartsWith("ingredients: ", view.Problems[0], StringComparison.Ordinal);
        Assert.Equal("Lot code is not entered", view.Problems[^1]);
        Assert.Equal($"Will not print: {view.NoteBrief}", view.NoteText);
        Assert.True(view.NoteBrief.Length < view.Problems.Sum(p => p.Length), view.NoteBrief);
        view.ToggleNoteCommand.Execute(null);
        Assert.True(view.ShowsWholeNote);

        // Entered, it is no longer said; what is wrong still is, and the note stays open.
        view.Entries[0].Text = "A17";
        for (int i = 0; i < 200 && view.NoteLines.Contains("Lot code is not entered"); i++)
        {
            await Task.Delay(25, TestContext.Current.CancellationToken);
        }

        Assert.DoesNotContain("Lot code is not entered", view.NoteLines);
        Assert.Equal(NoticeKind.Problem, view.NoteKind);
        Assert.True(view.ShowsWholeNote);

        // The next product has the same note: in brief again, and said again.
        said.Clear();
        await Show(view, "900002");
        for (int i = 0; i < 200 && view.NoteSaid.Length == 0; i++)
        {
            await Task.Delay(25, TestContext.Current.CancellationToken);
        }

        Assert.False(view.ShowsWholeNote);
        Assert.Equal(view.NoteText, Assert.Single(said));
        view.SelectedProduct = null;
        Assert.Equal((NoticeKind.None, string.Empty, string.Empty), (view.NoteKind, view.NoteText, view.NoteSaid));
    }

    /// <summary>What stops a label is what to act on; the rest would only bury it.</summary>
    [Fact]
    public async Task ALabelThatCannotPrintSaysOnlyWhatStopsIt()
    {
        using var temp = new TempFolder();
        MainViewModel view = Start(temp);
        await Show(view, "100001");
        Assert.NotEmpty(view.NoteLines);
        Sites.Edit(Path.Combine(temp.File("site"), "designs", "templates", "product-4x6.json"), "Packed {packDate:MM/dd/yyyy}", "{packDate:MM/dd/yy} {ask:Lot code}");
        view.ReloadCommand.ExecuteAndWait();
        await Show(view, "100001");
        Assert.False(view.LabelPrintable);
        Assert.NotEmpty(view.Problems);
        Assert.Equal(view.Problems, view.NoteLines);

        view.Entries[0].Text = "A17";
        await Show(view, "100001");
        Assert.True(view.LabelPrintable);
        Assert.NotEmpty(view.NoteLines);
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
