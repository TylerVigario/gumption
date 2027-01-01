using System.Text.Json;
using Gumption.Configuration;
using Gumption.Rendering;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;
using static Gumption.Station.Tests.Waiting;

namespace Gumption.Station.Tests;

/// <summary>What nobody has approved, as staff at the counter and whoever sets the station up are told of it (D80, D81).</summary>
public sealed class ApprovalStationTests
{
    private const string Blank = "its facts are not approved: \"approval\" is blank (almonds)";

    /// <summary>The north station, asking for approved facts: its almonds' as given, and every other product's approved.</summary>
    private static RunningStation Asking(TempFolder temp, string almonds, string note = "", string? approved = null)
    {
        var north = new RunningStation(temp);
        Sites.Edit(Path.Combine(north.Site, "gumption.jsonc"), "\"ingredients\": \"facts.ingredients|ingredients\"", "\"ingredients\": \"facts.ingredients|ingredients\", \"approval\": \"facts.approval\", \"approvalNote\": \"facts.why\"");
        if (approved is not null)
        {
            Sites.Edit(Path.Combine(north.Site, "gumption.jsonc"), "\"columns\": {", $"\"approved\": {JsonSerializer.Serialize(approved)}, \"columns\": {{");
        }

        Approve(north, almonds, note);
        return north;
    }

    private static void Approve(RunningStation north, string almonds, string note = "")
    {
        string[] lines = File.ReadAllLines(north.Facts);
        File.WriteAllLines(north.Facts, lines.Select((line, i) => i == 0
            ? $"{line.Replace(",approval,why", string.Empty, StringComparison.Ordinal)},approval,why"
            : $"{Bare(line)},{(line.StartsWith("almonds", StringComparison.Ordinal) ? $"{almonds},{note}" : "approved,")}"));

        // Without the two values a call before this one gave the row.
        string Bare(string line) => lines[0].EndsWith(",approval,why", StringComparison.Ordinal) ? line[..line[..line.LastIndexOf(',')].LastIndexOf(',')] : line;
    }

    private static async Task Show(MainViewModel view, string code)
    {
        view.SelectedProduct = view.VisibleProducts.Single(p => p.Code == code);
        await Until(() => view.LabelPrintable || view.Problems.Count > 0);
    }

    [Fact]
    public void TheCounterIsToldWhyAndCannotPrintUntilTheyAreApproved() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        RunningStation north = Asking(temp, string.Empty).Start();
        MainViewModel view = north.Station.View;
        await Show(view, "100001");

        Assert.False(view.LabelPrintable);
        Assert.Contains(Blank, view.Problems);
        Assert.Equal((NoticeKind.Problem, "Will not print: its facts are not approved: \"approval\" is blank"), (view.NoteKind, view.NoteText));
        Assert.False(view.PrintCommand.CanExecute(null));
        await Until(() => view.SelectedProduct!.Status == PreflightStatus.Blocked);

        Approve(north, "rejected", "the maker's sheet names sesame");
        await view.LoadAsync();
        await Show(view, "100001");
        Assert.Contains("its facts are not approved: \"approval\" is \"rejected\" (almonds: the maker's sheet names sesame)", view.Problems);

        Approve(north, "approved");
        await view.LoadAsync();
        await Show(view, "100001");
        Assert.DoesNotContain(view.Problems, p => p.Contains("approved", StringComparison.Ordinal));
    });

    /// <summary>What Stations counts as held, and what the preview says, are what the counter would.</summary>
    [Fact]
    public void TheDesignScreenSaysTheSame() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        RunningStation north = Asking(temp, string.Empty);
        DesignerViewModel design = TestStation.Own(temp.File("station"), Path.Combine(north.Site, "gumption.jsonc"), new LocalSettings { Station = "north" }).Design();
        design.Start(null);

        RuleRow held = Assert.Single(design.RuleRows, r => r.Code == "100001");
        Assert.Equal(("Held", Blank), (held.Status, held.Reason));

        design.SelectedTemplate = design.Templates.Single(t => t.Id == "standard");
        design.SelectedProduct = design.Products.Single(p => p.Code == "100001");
        await Until(() => design.RenderSummary.Contains("Almonds", StringComparison.Ordinal));
        Assert.StartsWith($"Will not print for {design.SelectedProduct.Name}: {Blank}", design.RenderSummary, StringComparison.Ordinal);
        Assert.False(design.RenderOk);

        await design.TestPrintCommand.ExecuteAsync(null);
        Assert.Equal($"Not printed: {Blank}", design.Status);
    });

    /// <summary>It is chosen on Stations as any column is, and the row says what choosing it does (D81).</summary>
    [Fact]
    public void StationsMapsItAsItDoesAnyOtherField() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        var north = new RunningStation(temp);
        Approve(north, string.Empty);
        DesignerViewModel design = TestStation.Own(temp.File("station"), Path.Combine(north.Site, "gumption.jsonc"), new LocalSettings { Station = "north" }).Design();
        design.Start(null);
        StationColumn approval = Assert.Single(design.StationColumns, c => c.Field == "approval");

        Assert.Equal(
            ("", "Optional. Once a column is chosen, a label that prints ingredients or another statement is refused unless the row they come from is approved."),
            (approval.Column, approval.Note));
        Assert.Contains("facts.approval", design.ListColumns);
        Assert.DoesNotContain(design.RuleRows, r => r.Status == "Held");

        approval.Column = "facts.approval";
        await design.ListBeingRead;

        Assert.StartsWith("A label that prints ingredients or another statement is refused", approval.Note, StringComparison.Ordinal);
        Assert.Equal(
            [("100001", Blank), ("100003", "its row in the product list is not approved: no column there is mapped to approval; it has no facts to approve (no facts mapping for this code)")],
            design.RuleRows.Where(r => r.Status == "Held").Select(r => (r.Code, r.Reason)));

        approval.Column = string.Empty;
        await design.ListBeingRead;
        Assert.DoesNotContain(design.RuleRows, r => r.Status == "Held");
        Assert.False(design.SelectedStation!.Products.Columns.ContainsKey("approval"));
    });

    /// <summary>What counts as approved is chosen beside the column, in words, and the products are read again with each choice.</summary>
    [Fact]
    public void WhatCountsAsApprovedIsChosenThere() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        var north = new RunningStation(temp);
        Approve(north, "Ann B.");
        DesignerViewModel design = TestStation.Own(temp.File("station"), Path.Combine(north.Site, "gumption.jsonc"), new LocalSettings { Station = "north" }).Design();
        design.Start(null);
        ProductSourceSpec spec = design.SelectedStation!.Products;
        Assert.False(design.AsksApproval);

        StationColumn approval = Assert.Single(design.StationColumns, c => c.Field == "approval");
        approval.Column = "facts.approval";
        Assert.True(design.AsksApproval);
        Assert.Equal((DesignerViewModel.TheWordApproved, false, ""), (design.ApprovedChoice, design.TypesApproved, design.ApprovedNote));
        Assert.DoesNotContain(DesignerViewModel.APattern, design.ApprovedChoices);
        Assert.True(await IsHeld());

        design.ApprovedChoice = DesignerViewModel.AnythingWritten;
        Assert.Equal(".+", spec.Approved);
        Assert.Contains("\"rejected\" count too", design.ApprovedNote, StringComparison.Ordinal);
        Assert.False(await IsHeld());

        // Nothing typed yet, it is as strict as it was.
        var told = new HashSet<string?>();
        design.PropertyChanged += (_, e) => told.Add(e.PropertyName);
        design.ApprovedChoice = DesignerViewModel.OtherWords;
        Assert.Superset(new HashSet<string?> { "AsksApproval", "ApprovedChoices", "ApprovedChoice", "TypesApproved", "ApprovedWords", "ApprovedNote" }, told);
        Assert.Equal(("approved", true, "approved"), (spec.Approved, design.TypesApproved, design.ApprovedWords));
        Assert.True(await IsHeld());

        // Another station has a choice of its own, though as yet both say the same.
        StationProfile here = design.SelectedStation!;
        design.SelectedStation = design.Stations.First(s => s != here);
        Assert.Equal(DesignerViewModel.TheWordApproved, design.ApprovedChoice);
        design.SelectedStation = here;
        Assert.Equal(DesignerViewModel.OtherWords, design.ApprovedChoice);

        design.ApprovedWords = " ann b. ,, C|D,Ann B.";
        Assert.Equal((@"ann b\.|C\|D", "ann b., C|D", DesignerViewModel.OtherWords), (spec.Approved, design.ApprovedWords, design.ApprovedChoice));
        Assert.False(await IsHeld());

        design.ApprovedWords = " , ";
        Assert.Equal(("approved", "approved"), (spec.Approved, design.ApprovedWords));
        Assert.True(await IsHeld());

        design.ApprovedChoice = DesignerViewModel.TheWordApproved;
        Assert.Equal(("approved", false), (spec.Approved, design.TypesApproved));

        // With the column taken out again, a choice that is left is still shown, since the configuration warns of it.
        design.ApprovedChoice = DesignerViewModel.AnythingWritten;
        approval.Column = string.Empty;
        Assert.True(design.AsksApproval);
        design.ApprovedChoice = DesignerViewModel.TheWordApproved;
        Assert.False(design.AsksApproval);

        async Task<bool> IsHeld()
        {
            await design.ListBeingRead;
            return design.RuleRows.Any(r => r is { Code: "100001", Status: "Held" });
        }
    });

    /// <summary>A pattern written in the file is shown as one and kept, and a word there is shown as a word.</summary>
    [Theory]
    [InlineData("yes", DesignerViewModel.OtherWords, "yes")]
    [InlineData("Approved", DesignerViewModel.TheWordApproved, "Approved")]
    [InlineData("AB|CD", DesignerViewModel.OtherWords, "AB, CD")]
    [InlineData(".+", DesignerViewModel.AnythingWritten, "")]
    [InlineData(@"\d{4}-\d\d-\d\d", DesignerViewModel.APattern, "")]
    [InlineData("Smith, Ann", DesignerViewModel.APattern, "")]
    public void WhatTheFileSaysIsShown(string approved, string choice, string words) => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        RunningStation north = Asking(temp, "approved", approved: approved);
        DesignerViewModel design = TestStation.Own(temp.File("station"), Path.Combine(north.Site, "gumption.jsonc"), new LocalSettings { Station = "north" }).Design();
        design.Start(null);
        await design.ListBeingRead;

        Assert.Equal((true, choice, words), (design.AsksApproval, design.ApprovedChoice, design.ApprovedWords));
        Assert.Contains(choice, design.ApprovedChoices);
        design.ApprovedChoice = choice;
        design.ApprovedChoice = null!;
        Assert.Equal(approved, design.SelectedStation!.Products.Approved);
        Assert.Equal(choice == DesignerViewModel.APattern, design.ApprovedNote.Contains(approved, StringComparison.Ordinal));
    });

    /// <summary>A product held for any other reason was said to print here, and refused at the counter.</summary>
    [Fact]
    public void ThePreviewOfAProductThatIsHeldSaysSo() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        var north = new RunningStation(temp);
        Sites.Edit(Path.Combine(north.Site, "gumption.jsonc"), "\"facts\": { \"table\": \"facts/products.csv\", \"keys\": \"facts/keys.csv\", \"site\": \"north\" }",
            "\"rules\": [{ \"step\": \"quantity\", \"tag\": \"weight-in-name\", \"from\": \"name\", \"units\": [\"oz\"] }], \"facts\": { \"table\": \"facts/products.csv\", \"keys\": \"facts/keys.csv\", \"site\": \"north\" }");
        DesignerViewModel design = TestStation.Own(temp.File("station"), Path.Combine(north.Site, "gumption.jsonc"), new LocalSettings { Station = "north" }).Design();
        design.Start(null);
        design.SelectedTemplate = design.Templates.Single(t => t.Id == "standard");
        design.SelectedProduct = design.Products.Single(p => p.Code == "100001");
        string hold = Assert.Single(design.SelectedProduct.Holds);

        await Until(() => design.RenderSummary.Contains("Almonds", StringComparison.Ordinal));

        Assert.StartsWith($"Will not print for {design.SelectedProduct.Name}: {hold}", design.RenderSummary, StringComparison.Ordinal);
        Assert.False(design.RenderOk);
    });
}
