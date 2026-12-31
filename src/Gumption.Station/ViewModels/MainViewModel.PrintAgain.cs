using System.Globalization;
using Gumption.Configuration;
using Gumption.Fields;
using Gumption.Printing;

namespace Gumption.Station.ViewModels;

/// <summary>Labels printed before, as Printed labels lists them (D27).</summary>
/// <param name="Problem">Why they cannot be printed again as they were; null when they can.</param>
public sealed record PrintedRow(PrintedLabel Label, bool ShowDay, string? Problem)
{
    public string When => Label.Time.ToString("ddd, MMM d, h:mm tt", CultureInfo.InvariantCulture);

    /// <summary>What they were called, with the size where the log says it and the name does not.</summary>
    public string Name => Label.NameAndSize;

    public string What => $"{Label.Quantity} x {Name}";

    /// <summary>What set these apart: the day, where the design prints one, and what was entered.</summary>
    public string Details => string.Join("; ", new[]
    {
        ShowDay ? $"Packed {Label.Packed.ToString("ddd, MMM d, yyyy", CultureInfo.InvariantCulture)}" : string.Empty,
        Label.Entered,
    }.Where(d => d.Length > 0));

    public bool CanPrintAgain => Problem is null;

    /// <summary>What a screen reader, or UI automation, calls the row.</summary>
    public override string ToString() => string.Join(". ", new[] { What, When, Details, Problem ?? string.Empty }.Where(t => t.Length > 0));
}

/// <summary>
/// Printing a label again (D27): the print log's row fills the station screen with its
/// product, design, day and what was entered, and Print prints it, once the preview has
/// been looked at, under every check a first print is.
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>The most Printed labels lists.</summary>
    public const int MostPrinted = 200;

    /// <summary>Whether this station keeps a print log to read.</summary>
    public bool KeepsPrintLog => _session.Log is not null;

    /// <summary>What this station printed last, newest first. Read away from the screen: a log may be on a share.</summary>
    public async Task<IReadOnlyList<PrintedRow>> PrintedLabelsAsync()
    {
        if (!_session.Ready || _session.Log is not { } log)
        {
            return [];
        }

        CheckDay();
        string station = _session.Station!.Id;
        IReadOnlyList<PrintedLabel> printed = await Task.Run(() => log.Recent(station, MostPrinted));
        return [.. printed.Select(p => new PrintedRow(p, PrintsDay(p), WhyNotAgain(p)))];
    }

    private static string Day(DateOnly day) => day.ToString("MMM d, yyyy", CultureInfo.InvariantCulture);

    private bool PrintsDay(PrintedLabel printed) => _session.Config?.FindTemplate(printed.Template) is { } template && PrintsDay(template);

    private static bool PrintsDay(TemplateSpec template) =>
        template.Zones
            .SelectMany(z => new[] { z.Text, z.When })
            .SelectMany(text => FieldFormatter.Placeholders(text ?? string.Empty))
            .Any(p => p.Name.Equals("packDate", StringComparison.OrdinalIgnoreCase) || p.Name.Equals("bestBy", StringComparison.OrdinalIgnoreCase));

    private ProductRow? Find(string code) => _all.FirstOrDefault(r => r.Code.Equals(code, StringComparison.OrdinalIgnoreCase));

    /// <summary>Why a label chosen before cannot be what it was: its product or design has gone, or its day may no longer be chosen.</summary>
    private string? WhyNot(string code, string design, DateOnly packed)
    {
        if (Find(code) is null)
        {
            return "No longer in the product list";
        }

        if (_session.Config!.FindTemplate(design) is not { } template)
        {
            return "Its design is no longer here";
        }

        // Dated today it would not be the same label, and nothing on it would say so.
        return PrintsDay(template) && !PackDays.Any(d => d.Date == packed)
            ? "That day is outside the pack dates Stations lets staff choose"
            : null;
    }

    private string? WhyNotAgain(PrintedLabel printed)
    {
        if (WhyNot(printed.Code, printed.Template, printed.Packed) is { } why)
        {
            return why;
        }

        // Its shelf life has been lengthened since. States forbid a replacement label a later date than the first.
        return printed.BestBy is { } first
            && BestByDate.Printed(_session.Config!.FindTemplate(printed.Template)!, Find(printed.Code)!.Product, printed.Packed.ToDateTime(TimeOnly.MinValue)) is { } now && now > first
            ? $"Its best-by date would now be {Day(now)}, later than the {Day(first)} it printed with"
            : null;
    }

    /// <summary>Fills the screen with <paramref name="row"/>'s label, one to print. False, saying why, when it can no longer be.</summary>
    public bool PrintAgain(PrintedRow row)
    {
        PrintedLabel printed = row.Label;
        CheckDay();
        if (!_session.Ready || WhyNotAgain(printed) is not null)
        {
            StatusMessage = $"{row.Name} cannot be printed again as it was: {(_session.Ready ? WhyNotAgain(printed) : "nothing is loaded")}";
            return false;
        }

        // With products ticked nothing prints from this screen, so it joins them, as a label of its own.
        RunLine? line = null;
        if (HasRun)
        {
            TemplateSpec template = _session.Config!.FindTemplate(printed.Template)!;
            line = new RunLine(printed.Code, Find(printed.Code)!.NameAndSize).Become(template, printed.Packed, PrintsDay(template), new Dictionary<string, string>(), 1);
            Insert(line);
        }

        Fill(printed.Code, printed.Template, printed.Packed, printed.Entered, 1, line);
        if (Entries.FirstOrDefault(e => e.IsNumbers) is { } numbers && LabelNumbers.Read(numbers.Text) is { } set)
        {
            // Which of a set was lost only staff can say, and 1 of 1 would be wrong.
            Quantity = set.Count.ToString(CultureInfo.InvariantCulture);
            numbers.MustChoose = true;
            numbers.Text = set.First == set.Last ? set.First.ToString(CultureInfo.InvariantCulture) : string.Empty;
            StatusMessage = set.First == set.Last
                ? $"{row.Name}, {set.First} of {set.Count}, as printed {row.When}: check the label{(HasRun ? "; it is ticked with the others" : ", then press Print")}"
                : $"{row.Name}, a set of {set.Count} printed {row.When}: enter which to print again in {numbers.Label}, such as 7 or 7-12";
            return true;
        }

        StatusMessage = $"{row.Name}, as printed {row.When}: check the label and the quantity{(HasRun ? "; it is ticked with the others" : ", then press Print")}";
        return true;
    }

    private bool _filling;

    /// <summary>Puts a label on the screen, to be looked at as any other is.</summary>
    /// <param name="line">The run's label it is, which what is changed on the screen is then written to; null for one not in the run.</param>
    private void Fill(string code, string design, DateOnly packed, string entered, int quantity, RunLine? line = null)
    {
        _shown = null;
        _filling = true;
        try
        {
            ProductRow row = Find(code)!;
            if (!VisibleProducts.Contains(row))
            {
                SearchText = string.Empty; // A row the search leaves out cannot be the one chosen.
            }

            DateOnly? batch = _batchDay;
            SelectedProduct = row;
            SelectedTemplate = _session.Config!.FindTemplate(design);
            SelectedPackDay = PackDays.FirstOrDefault(d => d.Date == packed) ?? PackDays.Single(d => d.IsToday);
            _batchDay = line is null ? _batchDay : batch; // The day of one label in the run is not the next product's.
            Quantity = quantity.ToString(CultureInfo.InvariantCulture);
            _untyped = true;
            IReadOnlyDictionary<string, string> answers = CounterQuestions.Read(entered, Entries.Select(e => e.Question));
            ClearEntries();
            foreach (CounterEntry entry in Entries)
            {
                entry.Text = answers.GetValueOrDefault(entry.Question.Label, string.Empty);
                entry.MustChoose = entry.IsNumbers && line is { MustChoose: true };
            }
        }
        finally
        {
            _filling = false;
        }

        _shown = line;
        _ = RefreshPreviewAsync();
    }
}
