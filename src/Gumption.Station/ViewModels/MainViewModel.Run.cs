using System.Collections.ObjectModel;
using System.Globalization;
using Gumption.Configuration;
using Gumption.Fields;
using Gumption.Printing;
using Gumption.Rendering;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Gumption.Station.ViewModels;

/// <summary>One product's labels in a run (D28): what was on the screen when it was added.</summary>
public sealed partial class RunLine(string code, string name, string design, string roll, DateOnly packed, bool showDay, IReadOnlyDictionary<string, string> answers, string missing = "") : ObservableObject
{
    public string Code { get; } = code;

    public string Name { get; } = name;

    public string Design { get; } = design;

    /// <summary>The label size it prints on, by name.</summary>
    public string Roll { get; } = roll;

    public DateOnly Packed { get; } = packed;

    public IReadOnlyDictionary<string, string> Answers { get; } = answers;

    public string Entered { get; } = CounterQuestions.Written(answers);

    /// <summary>The order's row it came from (D42), to mark once printed; null for one added here.</summary>
    public OrderRow? From { get; init; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(What))]
    public partial int Quantity { get; set; }

    /// <summary>Why it did not print, when it was tried.</summary>
    [ObservableProperty]
    public partial string? Problem { get; set; }

    /// <summary>How many labels it prints: its quantity, or those chosen of a numbered set of that many (D41).</summary>
    public int Labels => LabelNumbers.Chosen(Answers, Quantity, out string? problem) is { } chosen && problem is null ? chosen.Count : Quantity;

    public string What => $"{Labels} x {Name}";

    public string Details => string.Join("; ", new[]
    {
        showDay ? $"Packed {Packed.ToString("ddd, MMM d, yyyy", CultureInfo.InvariantCulture)}" : string.Empty,
        Entered,
        missing, // What a saved run's or an order's label is still asked for (D40, D42).
        From is null ? string.Empty : $"Order {From.Order.Name}",
    }.Where(d => d.Length > 0));

    /// <summary>What a screen reader, or UI automation, calls the row.</summary>
    public override string ToString() => string.Join(". ", new[] { What, Roll, Details, Problem ?? string.Empty }.Where(t => t.Length > 0));
}

/// <summary>
/// Printing several products in one run (D28). Each is chosen and looked at on the station
/// screen, where Print becomes Add to run; the run then prints together, one roll at a time.
/// </summary>
public sealed partial class MainViewModel
{
    private string? _runStation;

    /// <summary>The run's labels, those for one roll together, in the order added.</summary>
    public ObservableCollection<RunLine> Run { get; } = [];

    /// <summary>Whether a run is being made: the screen adds to it rather than prints.</summary>
    [ObservableProperty]
    public partial bool IsMakingRun { get; set; }

    /// <summary>What the header's button says of the run.</summary>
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

    public void StartRun()
    {
        if (!IsMakingRun && _session.Ready)
        {
            _runStation = _session.Station!.Id;
            IsMakingRun = true;
            ShowRun();
            StatusMessage = "Printing several products: choose each and its quantity, and press Add to run";
        }
    }

    public void EndRun()
    {
        Run.Clear();
        RunName = string.Empty;
        _changing = null;
        IsMakingRun = false;
        ShowRun();
    }

    /// <summary>A run is one station's: another's products, designs and printer are not what was looked at.</summary>
    private void KeepRun()
    {
        if (IsMakingRun && _runStation != _session.Station!.Id)
        {
            EndRun();
        }
    }

    [RelayCommand(CanExecute = nameof(CanPrint))]
    private void AddToRun()
    {
        if (SelectedProduct is not { } row || SelectedTemplate is not { } template || !_session.Ready)
        {
            return;
        }

        if (!CheckDay())
        {
            StatusMessage = $"NOT ADDED: {char.ToLowerInvariant(StatusMessage[0])}{StatusMessage[1..]}. Check the label, and press Add to run again";
            return;
        }

        int quantity = ParsedQuantity;
        var line = new RunLine(row.Code, row.Name, template.Id, template.Stock.Name ?? template.Stock.Id, DateOnly.FromDateTime(PackDate), PrintsDay(template), Answers())
        {
            Quantity = quantity,
            From = _changing is { } changing && changing.Code == row.Code ? changing.From : null,
        };

        // Two packages may weigh the same, and each is still a label of its own. Two sets of 12
        // are not one of 24.
        RunLine? same = MostAtOnce == 1 || LabelNumbers.Print(template) || line.From is not null ? null : Run.FirstOrDefault(l => l.Code == line.Code && l.Design == line.Design && l.Packed == line.Packed && l.Entered == line.Entered);
        if (same is not null && same.Quantity + quantity > MaxQuantity)
        {
            StatusMessage = $"NOT ADDED: the run has {same.What} already, and {MaxQuantity} is the most of one label";
            return;
        }

        if (same is not null)
        {
            same.Quantity += quantity;
            same.Problem = null;
        }
        else
        {
            Insert(line);
            if (line.From is not null)
            {
                _changing = null;
            }
        }

        // Ready for the next, and plain that this one was taken.
        SearchText = string.Empty;
        SelectedProduct = null;
        ShowRun();
        StatusMessage = same is null ? $"Added to the run: {line.What}" : $"Added to the run, which now has {same.What}";
    }

    /// <summary>Beside the others for its roll, so a roll is put in once.</summary>
    private void Insert(RunLine line)
    {
        RunLine? beside = Run.LastOrDefault(l => l.Roll == line.Roll);
        Run.Insert(beside is null ? Run.Count : Run.IndexOf(beside) + 1, line);
    }

    public void RemoveFromRun(RunLine line)
    {
        Run.Remove(line);
        ShowRun();
    }

    /// <summary>Takes a label out of the run and puts it back on the screen, to be changed and added again. False, saying why, when it can no longer be.</summary>
    public bool ChangeInRun(RunLine line)
    {
        CheckDay();
        if (!_session.Ready || WhyNot(line.Code, line.Design, line.Packed) is not null)
        {
            line.Problem = _session.Ready ? WhyNot(line.Code, line.Design, line.Packed) : "Nothing is loaded";
            return false;
        }

        RemoveFromRun(line);
        _changing = line.From is { } from ? (line.Code, from) : null;
        Fill(line.Code, line.Design, line.Packed, line.Entered, line.Quantity);
        StatusMessage = $"{line.Name} is out of the run: change it, then press Add to run";
        return true;
    }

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
                line.Problem = WhyNot(line.Code, line.Design, line.Packed);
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
                    RunNote = $"STOPPED at {line.Name}. {i} of {Counted.Of(jobs.Count, "product")} went to the printer; the rest are still in the run, and Print carries on from here.{marks}";
                    StatusMessage = $"The run stopped at {line.Name}: {outcome.Message}";
                    return;
                }

                labels += line.Labels;
                Run.Remove(line);
                marks = await MarkPrintedAsync(line) is { } unmarked ? $" {unmarked}" : marks;
            }

            string sent = $"{Counted.Of(labels, "label")} of {Counted.Of(jobs.Count, "product")} sent to the printer.{marks}";
            if (Run.Count == 0)
            {
                EndRun();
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
            IsBusy = false;
            SayRun();
            _ = CheckOrdersAsync();
        }
    }

    private void ShowRun()
    {
        SayRun();
        int rolls = Run.Select(l => l.Roll).Distinct().Count();
        RunNote = Run.Count == 0 ? "The run is empty. Go back, choose a product and its quantity, and press Add to run."
            : rolls > 1 ? $"These need {rolls} sizes of label. Print prints those on the first, {Run[0].Roll}, then asks for the next."
            : $"All print on {Run[0].Roll}, in this order.";
    }

    private void SayRun()
    {
        RunSummary = $"Run: {Counted.Of(Run.Count, "product")}";
        RunPrintText = Run.Count == 0 ? "Print" : $"Print {Counted.Of(RunRoll.Sum(l => l.Labels), "label")} on {Run[0].Roll}";
    }
}
