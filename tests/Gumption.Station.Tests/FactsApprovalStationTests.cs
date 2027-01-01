using Gumption.Configuration;
using Gumption.Rendering;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;
using static Gumption.Station.Tests.Waiting;

namespace Gumption.Station.Tests;

/// <summary>Facts nobody has approved, as staff at the counter and whoever sets the station up are told of them (D80).</summary>
public sealed class FactsApprovalStationTests
{
    private const string Blank = "its facts are not approved: approval is blank (almonds)";

    /// <summary>The north station, asking for approved facts: its almonds' as given, and every other product's approved.</summary>
    private static RunningStation Asking(TempFolder temp, string almonds, string note = "")
    {
        var north = new RunningStation(temp);
        Sites.Edit(Path.Combine(north.Site, "gumption.jsonc"), "\"site\": \"north\" }", "\"site\": \"north\", \"approvalColumn\": \"approval\", \"approvalNoteColumn\": \"why\" }");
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
    public async Task TheCounterIsToldWhyAndCannotPrintUntilTheyAreApproved()
    {
        using var temp = new TempFolder();
        RunningStation north = Asking(temp, string.Empty).Start();
        MainViewModel view = north.Station.View;
        await Show(view, "100001");

        Assert.False(view.LabelPrintable);
        Assert.Contains(Blank, view.Problems);
        Assert.Equal((NoticeKind.Problem, "Will not print: its facts are not approved: approval is blank"), (view.NoteKind, view.NoteText));
        Assert.False(view.PrintCommand.CanExecute(null));
        await Until(() => view.SelectedProduct!.Status == PreflightStatus.Blocked);

        Approve(north, "rejected", "the maker's sheet names sesame");
        await view.LoadAsync();
        await Show(view, "100001");
        Assert.Contains("its facts are not approved: approval is \"rejected\" (almonds: the maker's sheet names sesame)", view.Problems);

        Approve(north, "approved");
        await view.LoadAsync();
        await Show(view, "100001");
        Assert.DoesNotContain(view.Problems, p => p.Contains("approved", StringComparison.Ordinal));
    }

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
