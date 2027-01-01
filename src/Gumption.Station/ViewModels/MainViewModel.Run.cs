using System.Collections.ObjectModel;
using System.Globalization;
using Gumption.Configuration;
using Gumption.Fields;
using Gumption.Printing;
using Gumption.Rendering;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Gumption.Station.ViewModels;

/// <summary>One label in a run (D28): a ticked product, on a design, dated and answered as the screen had it.</summary>
/// <param name="name">What to call it, with its size (D74).</param>
public sealed partial class RunLine(string code, string name) : ObservableObject
{
    private bool _showDay;
    private string _missing = string.Empty;

    public string Code { get; } = code;

    public string Name { get; } = name;

    public string Design { get; private set; } = string.Empty;

    /// <summary>The label size it prints on, by name.</summary>
    public string Roll { get; private set; } = string.Empty;

    public DateOnly Packed { get; private set; }

    public IReadOnlyDictionary<string, string> Answers { get; private set; } = new Dictionary<string, string>();

    public string Entered => CounterQuestions.Written(Answers);

    /// <summary>The order's row it came from (D42), to mark once printed; null for one ticked here.</summary>
    public OrderRow? From { get; init; }

    public int Quantity { get; private set; }

    /// <summary>Whether it waits for which of a numbered set to print again (D41): without them it would print the whole set.</summary>
    public bool MustChoose { get; private set; }

    /// <summary>Why it did not print, when it was tried.</summary>
    [ObservableProperty]
    public partial string? Problem { get; set; }

    /// <summary>How many labels it prints: its quantity, or those chosen of a numbered set of that many (D41).</summary>
    public int Labels => LabelNumbers.Chosen(Answers, Quantity, out string? problem) is { } chosen && problem is null ? chosen.Count : Quantity;

    public string What => $"{Labels} x {Name}";

    public string Details => string.Join("; ", new[]
    {
        _showDay ? $"Packed {Packed.ToString("ddd, MMM d, yyyy", CultureInfo.InvariantCulture)}" : string.Empty,
        Entered,
        _missing, // What it is still asked for: a saved run's or an order's label often is (D40, D42).
        From is null ? string.Empty : $"Order {From.Order.Name}",
    }.Where(d => d.Length > 0));

    /// <summary>Makes it the label described.</summary>
    /// <param name="showDay">Whether the design prints the day.</param>
    /// <param name="missing">What it is still asked for, in words.</param>
    internal RunLine Become(TemplateSpec template, DateOnly packed, bool showDay, IReadOnlyDictionary<string, string> answers, int quantity, string missing = "", bool mustChoose = false)
    {
        Design = template.Id;
        Roll = template.Stock.Name ?? template.Stock.Id;
        Packed = packed;
        _showDay = showDay;
        Answers = answers;
        Quantity = quantity;
        _missing = missing;
        MustChoose = mustChoose;
        OnPropertyChanged(string.Empty); // All of them.
        return this;
    }

    /// <summary>What a screen reader, or UI automation, calls the row.</summary>
    public override string ToString() => string.Join(". ", new[] { What, Roll, Details, Problem ?? string.Empty }.Where(t => t.Length > 0));
}

/// <summary>
/// Printing several products in one run (D28, D52). Each is ticked in the product list; the
/// run is what is ticked. While a ticked product's label is on the screen, what is changed
/// there is changed in the run, and the run prints from its own window, one roll at a time.
/// </summary>
public sealed partial class MainViewModel
{
    private string? _runStation;

    /// <summary>The run's label the screen shows, which what is changed there is written to; null for a product not ticked.</summary>
    private RunLine? _shown;

    /// <summary>The run's labels, those for one roll together, in the order ticked.</summary>
    public ObservableCollection<RunLine> Run { get; } = [];

    /// <summary>
    /// Whether anything is ticked. The screen then offers the run to review, and does not
    /// print: Print could mean the label on screen or those ticked.
    /// </summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PrintCommand))]
    public partial bool HasRun { get; set; }

    /// <summary>What is ticked, under Review: "3 products, 36 labels".</summary>
    [ObservableProperty]
    public partial string RunSummary { get; set; } = string.Empty;

    /// <summary>What Print, in the run's window, would print.</summary>
    [ObservableProperty]
    public partial string RunPrintText { get; set; } = string.Empty;

    /// <summary>What the run's window says over its list.</summary>
    [ObservableProperty]
    public partial string RunNote { get; set; } = string.Empty;

    /// <summary>The run's labels for the roll the first of them needs: what one press of Print prints.</summary>
    public IReadOnlyList<RunLine> RunRoll => [.. Run.Where(l => l.Roll == Run[0].Roll)];

    /// <summary>What to ask before everything is unticked.</summary>
    public string ClearQuestion => $"Untick everything? {RunSummary} will not print.";

    /// <summary>Ticks <paramref name="row"/> and shows its label, as the screen has it if it is there already.</summary>
    public void Tick(ProductRow row)
    {
        if (!_session.Ready || IsBusy || IsLoading || row.IsTicked)
        {
            return;
        }

        bool sameDay = CheckDay();
        SelectedProduct = row;
        if (SelectedTemplate is not { } template)
        {
            return;
        }

        RunLine line = Written(new RunLine(row.Code, row.NameInFull), row, template);
        Insert(line);
        _shown = line;
        ShowRun();
        if (sameDay)
        {
            StatusMessage = line.Quantity == 1 ? $"Ticked {row.NameInFull}. Enter how many" : $"Ticked {line.What}";
        }

        RefreshPreview();
    }

    /// <summary>What to ask before <paramref name="row"/> is unticked, where that loses more than a tap puts back; null where it does not.</summary>
    public string? UntickQuestion(ProductRow row)
    {
        RunLine[] lines = [.. Run.Where(l => l.Code == row.Code)];
        return lines.Length > 1 ? $"Untick {row.NameInFull}? The run has {lines.Length} different labels of it, and none of them will print."
            : lines.FirstOrDefault()?.From is { } from ? $"Untick {row.NameInFull}? It is from the order {from.Order.Name}, which will keep it waiting."
            : null;
    }

    /// <summary>Takes a product's labels out of the run. One on the screen stays there, to look at or print alone.</summary>
    public void Untick(ProductRow row)
    {
        if (IsBusy)
        {
            return;
        }

        foreach (RunLine line in Run.Where(l => l.Code == row.Code).ToArray())
        {
            Run.Remove(line);
            _shown = _shown == line ? null : _shown;
        }

        ShowRun();
        StatusMessage = $"Unticked {row.NameInFull}";
    }

    /// <summary>Unticks everything.</summary>
    public void ClearRun()
    {
        foreach (RunLine line in Run.ToArray())
        {
            TakeOut(line);
        }

        ShowRun();
        StatusMessage = "Nothing is ticked";
    }

    /// <summary>A run is one station's: another's products, designs and printer are not what was looked at.</summary>
    private void KeepRun()
    {
        if (_runStation != _session.Station!.Id)
        {
            Run.Clear();
        }

        ShowRun();
    }

    /// <summary>Beside the others for its roll, so a roll is put in once.</summary>
    private void Insert(RunLine line)
    {
        _runStation = _session.Station!.Id;
        RunLine? beside = Run.LastOrDefault(l => l.Roll == line.Roll);
        Run.Insert(beside is null ? Run.Count : Run.IndexOf(beside) + 1, line);
    }

    /// <summary>Takes a label out of the run, and off the screen if it is there, where it would look as if it were still to print.</summary>
    private void TakeOut(RunLine line)
    {
        Run.Remove(line);
        if (_shown == line)
        {
            _shown = null;
            SelectedProduct = null;
        }
    }

    public void RemoveFromRun(RunLine line)
    {
        TakeOut(line);
        ShowRun();
    }

    /// <summary>Puts a label of the run on the screen, where what is changed is changed in the run. False, saying why, when it can no longer be made.</summary>
    public bool ChangeInRun(RunLine line)
    {
        CheckDay();
        if (!ShowLine(line))
        {
            return false;
        }

        StatusMessage = $"{line.Name}: what you change here is changed in the run";
        return true;
    }

    /// <summary>
    /// Another label of a product in the run, with nothing entered for it, on the screen: for
    /// a second lot, day, weighed package or numbered set, none of which is more of the first.
    /// </summary>
    public bool AddAnother(RunLine line)
    {
        CheckDay();
        if (!_session.Ready || WhyNot(line.Code, line.Design, Today) is not null)
        {
            line.Problem = _session.Ready ? WhyNot(line.Code, line.Design, Today) : "Nothing is loaded";
            return false;
        }

        RunLine another = LineOf(Find(line.Code)!, _session.Config!.FindTemplate(line.Design)!, Today, 1, new Dictionary<string, string>());
        Run.Insert(Run.IndexOf(line) + 1, another);
        ShowRun();
        ShowLine(another);
        StatusMessage = $"Another label of {line.Name}: enter how many, and what is different about it";
        return true;
    }

    /// <summary>Puts a label of the run on the screen as it is, and ties the two together. False, saying why on it, when it can no longer be made.</summary>
    private bool ShowLine(RunLine line)
    {
        if ((_session.Ready ? WhyNot(line.Code, line.Design, line.Packed) : "Nothing is loaded") is { } why)
        {
            line.Problem = why;
            return false;
        }

        Fill(line.Code, line.Design, line.Packed, line.Entered, line.Quantity, line);
        return true;
    }

    /// <summary>Writes what the screen has into the run's label that it shows, if it shows one.</summary>
    private void KeepShown()
    {
        if (_shown is not { } line || SelectedProduct is not { } row || row.Code != line.Code || SelectedTemplate is not { } template)
        {
            return;
        }

        string roll = line.Roll;
        Written(line, row, template);
        if (line.Roll != roll)
        {
            Run.Remove(line);
            Insert(line);
        }

        ShowRun();
    }

    /// <summary><paramref name="line"/>, made the label on the screen.</summary>
    private RunLine Written(RunLine line, ProductRow row, TemplateSpec template)
    {
        Dictionary<string, string> answers = Answers();
        return line.Become(template, DateOnly.FromDateTime(PackDate), PrintsDay(template), answers, ParsedQuantity,
            NotEntered(row, template, DateOnly.FromDateTime(PackDate), answers), Entries.Any(e => e.MustChoose && e.IsMissing));
    }

    /// <summary>What a label is asked for and has not been given, in words.</summary>
    private string NotEntered(ProductRow row, TemplateSpec template, DateOnly packed, IReadOnlyDictionary<string, string> answers) =>
        string.Join("; ", Asked(row, template, packed)
            .Where(q => string.IsNullOrEmpty(answers.GetValueOrDefault(q.Label)))
            .Select(q => $"{q.Label} not {(q == RecipeQuestion.Question ? "chosen" : "entered")}{(q.Required ? string.Empty : " (optional)")}"));

    /// <summary>What a label is asked for, but for which of a numbered set to print: left empty, that is all of them.</summary>
    private IEnumerable<CounterQuestion> Asked(ProductRow row, TemplateSpec template, DateOnly packed) =>
        CounterQuestions.For(template, new FieldContext(row.Product, _session.Station!, template, packed.ToDateTime(TimeOnly.MinValue))).Where(q => q != LabelNumbers.Question);

    /// <summary>
    /// Prints <paramref name="lines"/> of the run. Every one is checked before the first
    /// prints, so a run is not left half done for something that could be known; one the
    /// printer refuses stops it there. What was sent leaves the run, and what was not stays,
    /// so printing again carries on and repeats nothing.
    /// </summary>
    public async Task PrintRunAsync(IReadOnlyList<RunLine> lines)
    {
        if (IsBusy || lines.Count == 0)
        {
            return;
        }

        if (_session.Ready && _session.HoldNow(_session.Clock.GetUtcNow()) is not null)
        {
            await LoadAsync(refresh: false);
        }

        if (!_session.Ready || IsLoading)
        {
            RunNote = "NOTHING PRINTED: the station is not ready to print. Go back to see why.";
            return;
        }

        CheckDay();
        DateOnly today = Today;
        StationProfile station = _session.Station!;
        LabelRenderer renderer = _session.Renderer!;
        IsBusy = true;
        try
        {
            RunNote = "Checking the labels...";
            var jobs = new List<(RunLine Line, ProductRow Row, TemplateSpec Template, DateTime Packed)>();
            foreach (RunLine line in lines)
            {
                line.Problem = WhyNot(line.Code, line.Design, line.Packed)
                    ?? (line.Quantity < 1 ? "How many to print is not entered" : null)
                    ?? (line.MustChoose ? "Which of the set to print again is not entered" : null);
                if (line.Problem is not null)
                {
                    continue;
                }

                ProductRow row = Find(line.Code)!;
                TemplateSpec template = _session.Config!.FindTemplate(line.Design)!;
                DateTime packed = (PrintsDay(template) ? line.Packed : today).ToDateTime(TimeOnly.MinValue);
                line.Problem = await Task.Run(() => WhyNotPrint(renderer, station, template, row.Product, packed, today, line.Answers, line.Quantity));
                jobs.Add((line, row, template, packed));
            }

            int stopped = lines.Count(l => l.Problem is not null);
            if (stopped > 0)
            {
                RunNote = $"NOTHING PRINTED: {Counted.Of(stopped, "product")} cannot print, as marked. Change or remove {(stopped == 1 ? "it" : "them")}, then print.";
                return;
            }

            int labels = 0;
            string marks = string.Empty;
            for (int i = 0; i < jobs.Count; i++)
            {
                (RunLine line, ProductRow row, TemplateSpec template, DateTime packed) = jobs[i];
                RunNote = $"Printing {i + 1} of {jobs.Count}: {line.What}...";
                PrintOutcome outcome = await SendAsync(row.Product, template, packed, today, line.Answers, line.Quantity, tried: true);
                if (!outcome.Ok)
                {
                    line.Problem = $"Not printed: {outcome.Message}";
                    RunNote = $"STOPPED at {line.Name}. {i} of {Counted.Of(jobs.Count, "product")} went to the printer; the rest are still ticked, and Print carries on from here.{marks}";
                    StatusMessage = $"The run stopped at {line.Name}: {outcome.Message}";
                    return;
                }

                labels += line.Labels;
                TakeOut(line);
                marks = await MarkPrintedAsync(line) is { } unmarked ? $" {unmarked}" : marks;
            }

            string sent = $"{Counted.Of(labels, "label")} of {Counted.Of(jobs.Count, "product")} sent to the printer.{marks}";
            if (Run.Count == 0)
            {
                StatusMessage = $"Run finished: {sent}";
                RunNote = $"{sent} The run is finished.";
            }
            else
            {
                RunNote = Run[0].Roll == lines[0].Roll ? sent : $"{sent} Now put in the {Run[0].Roll} roll.";
                StatusMessage = $"Run: {sent}";
            }
        }
        finally
        {
            _printSaid = StatusMessage;
            IsBusy = false;
            SayRun();
            _ = CheckOrdersAsync();
        }
    }

    private void ShowRun()
    {
        SayRun();
        int rolls = Run.Select(l => l.Roll).Distinct().Count();
        RunNote = Run.Count == 0 ? "Nothing is ticked. Go back, and tick each product to print."
            : rolls > 1 ? $"These need {rolls} sizes of label. Print prints those on the first, {Run[0].Roll}, then asks for the next."
            : $"All print on {Run[0].Roll}, in this order.";
    }

    private void SayRun()
    {
        HasRun = Run.Count > 0;
        if (!HasRun)
        {
            RunName = string.Empty;
        }

        RunSummary = $"{Counted.Of(Run.Select(l => l.Code).Distinct().Count(), "product")}, {Counted.Of(Run.Sum(l => l.Labels), "label")}";
        RunPrintText = Run.Count == 0 ? "Print" : $"Print {Counted.Of(RunRoll.Sum(l => l.Labels), "label")} on {Run[0].Roll}";
        Dictionary<string, int> ticked = Run.GroupBy(l => l.Code, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Sum(l => l.Labels), StringComparer.OrdinalIgnoreCase);
        foreach (ProductRow row in _all)
        {
            row.ToPrint = ticked.TryGetValue(row.Code, out int labels) ? labels : null;
        }

        ShowMarks();
    }
}
