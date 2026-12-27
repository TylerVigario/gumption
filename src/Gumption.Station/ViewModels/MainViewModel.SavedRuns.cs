using System.Globalization;
using Gumption.Configuration;
using Gumption.Fields;
using Gumption.Printing;
using Microsoft.Extensions.Logging;

namespace Gumption.Station.ViewModels;

/// <summary>A saved run as the list of them shows it.</summary>
public sealed record SavedRunRow(SavedRun Run)
{
    public string Name => Run.Name;

    public string What => $"{Counted.Of(Run.Lines.Count, "product")}, {Counted.Of(Run.Lines.Sum(l => l.Quantity), "label")}";

    /// <summary>The first few of its products: a row, and a screen reader's name for it, are to know the run by.</summary>
    public string Products => string.Join(", ", Run.Lines.Take(MostNamed).Select(l => $"{l.Quantity.ToString(CultureInfo.InvariantCulture)} x {l.Name}"))
        + (Run.Lines.Count > MostNamed ? $" and {Run.Lines.Count - MostNamed} more" : string.Empty);

    private const int MostNamed = 5;

    /// <summary>What a screen reader, or UI automation, calls the row.</summary>
    public override string ToString() => $"{Name}. {What}: {Products}";
}

/// <summary>
/// Runs kept by name (D40). Opening one fills the run, and nothing prints until the run's own
/// Print: every label is made from the product list and the design as they are now, and dated
/// today.
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>The name the run was opened from or saved as, offered when it is saved again.</summary>
    public string RunName { get; private set; } = string.Empty;

    /// <summary>The runs saved at this station, by name. Throws as <see cref="SavedRunStore.Load"/> does.</summary>
    public IReadOnlyList<SavedRunRow> SavedRuns() => _session.Ready ? [.. _session.SavedRuns.Load().Select(r => new SavedRunRow(r))] : [];

    /// <summary>
    /// Keeps the run's products and quantities as <paramref name="name"/>. What was entered or
    /// chosen for one day's packing is not kept, so two lots of a product are one line, and a
    /// weighed product, each of whose packages is a line, is one label to weigh again. Two
    /// numbered sets stay two.
    /// </summary>
    public void SaveRun(string name)
    {
        name = name.Trim();
        if (!_session.Ready || Run.Count == 0 || name.Length is 0 or > SavedRunStore.LongestName)
        {
            return;
        }

        SavedRunLine[] lines = [.. Run.GroupBy(l => (l.Code, l.Design, Set: Numbered(l.Design) ? Run.IndexOf(l) : 0)).Select(g => new SavedRunLine(
            g.Key.Code,
            g.First().Name,
            g.Key.Design,
            Find(g.Key.Code) is { } row && WeighedPackage.Is(row.Product) ? 1 : Math.Min(MaxQuantity, g.Sum(l => l.Quantity))))];
        _session.SavedRuns.Save(new SavedRun(name, lines));
        RunName = name;
        RunNote = $"Saved as {name}: {Counted.Of(lines.Length, "product")} and how many labels of each. The day, and anything entered such as a lot, are not saved.";
        _logger.LogInformation("Saved the run {Name}, {Count} products", name, lines.Length);
    }

    private bool Numbered(string design) => _session.Config!.FindTemplate(design) is { } template && LabelNumbers.Print(template);

    public void DeleteSavedRun(string name)
    {
        if (_session.Ready)
        {
            _session.SavedRuns.Delete(name);
            _logger.LogInformation("Deleted the saved run {Name}", name);
        }
    }

    /// <summary>
    /// Puts a saved run's products in the run, beginning one if there is none. One already in
    /// the run is left as it is, so opening the same twice prints nothing twice. One whose
    /// product or design is gone is left out, and the run says so.
    /// </summary>
    public void OpenRun(SavedRun saved)
    {
        if (!_session.Ready || IsBusy)
        {
            return;
        }

        CheckDay();
        bool first = Run.Count == 0;
        StartRun();
        DateOnly today = Today;
        int added = 0;
        RunLine[] before = [.. Run];
        var gone = new List<string>();
        foreach (SavedRunLine line in saved.Lines)
        {
            if (WhyNot(line.Code, line.Design, today) is { } why)
            {
                gone.Add($"{line.Name} ({char.ToLowerInvariant(why[0])}{why[1..]})");
                continue;
            }

            if (before.Any(l => l.Code == line.Code && l.Design == line.Design))
            {
                continue;
            }

            ProductRow row = Find(line.Code)!;
            Insert(LineOf(row, _session.Config!.FindTemplate(line.Design)!, today, WeighedPackage.Is(row.Product) ? 1 : line.Quantity, new Dictionary<string, string>()));
            added++;
        }

        // Added to another run, it is no longer the one saved under this name.
        RunName = first ? saved.Name : string.Empty;
        ShowRun();
        if (gone.Count > 0)
        {
            RunNote = $"LEFT OUT of {saved.Name}: {string.Join(", ", gone)}. {RunNote}";
        }

        StatusMessage = $"Opened {saved.Name}: {Counted.Of(added, "product")} added to the run" + (gone.Count > 0 ? $", {gone.Count} left out" : string.Empty);
    }

    /// <summary>A label nobody has had on the screen, dated today: its answers are those <paramref name="given"/> holds, and it says what it is still asked for.</summary>
    private RunLine LineOf(ProductRow row, TemplateSpec template, DateOnly today, int quantity, IReadOnlyDictionary<string, string> given, OrderRow? from = null)
    {
        CounterQuestion[] asked = [.. CounterQuestions.For(template, new FieldContext(row.Product, _session.Station!, template, today.ToDateTime(TimeOnly.MinValue))).Where(q => q != LabelNumbers.Question)];
        Dictionary<string, string> answers = new(StringComparer.OrdinalIgnoreCase);
        foreach (CounterQuestion question in asked)
        {
            if (given.GetValueOrDefault(question.Label) is { Length: > 0 } answer)
            {
                answers[question.Label] = answer;
            }
        }

        return new RunLine(row.Code, row.Name, template.Id, template.Stock.Name ?? template.Stock.Id, today, PrintsDay(template), answers,
            string.Join("; ", asked.Where(q => !answers.ContainsKey(q.Label)).Select(q => $"{q.Label} not entered{(q.Required ? string.Empty : " (optional)")}")))
        {
            Quantity = Math.Clamp(quantity, 1, MaxQuantity),
            From = from,
        };
    }
}
