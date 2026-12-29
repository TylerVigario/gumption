using System.Collections.ObjectModel;
using System.Globalization;
using Gumption.Fields;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Gumption.Station.ViewModels;

/// <summary>A question the design asks at the counter, and what has been entered for it (D26).</summary>
public sealed partial class CounterEntry(CounterQuestion question, Action changed) : ObservableObject
{
    public CounterQuestion Question { get; } = question;

    /// <summary>What it is called over its field, and by a screen reader.</summary>
    public string Label { get; } = question.Required ? question.Label : $"{question.Label} (optional)";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMissing))]
    public partial string Text { get; set; } = string.Empty;

    /// <summary>Whether it is a weighed package's net weight (D30), which is for one label only.</summary>
    public bool IsWeight => Question == WeighedPackage.Question;

    /// <summary>Whether it is which labels of a numbered set to print (D41), which is for one print only.</summary>
    public bool IsNumbers => Question == LabelNumbers.Question;

    /// <summary>Whether it is waited for although a first print may leave it empty: a set printed again, of which only staff know what was lost (D41).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMissing))]
    public partial bool MustChoose { get; set; }

    /// <summary>Whether the label waits for it.</summary>
    public bool IsMissing => MustChoose && Text.Trim().Length == 0 || IsWeight ? !WeighedPackage.TryRead(Text, out _) : Question.Required && Text.Trim().Length == 0;

    public override string ToString() => Label;

    partial void OnTextChanged(string value) => changed();
}

/// <summary>
/// What the design asks staff to enter, such as a lot code (D26). An answer is for the
/// product it was entered for: it stays from print to print, and goes when another product
/// is picked, someone has the list read again or the day turns.
/// </summary>
public sealed partial class MainViewModel
{
    private bool _clearingEntries;
    private CounterEntry? _typingInto;

    public ObservableCollection<CounterEntry> Entries { get; } = [];

    /// <summary>How many questions there are, which the preview makes room for.</summary>
    [ObservableProperty]
    public partial int EntryCount { get; set; }

    /// <summary>The most of the label on screen that prints at once: one of a package weighed as it is packed, whose weight is its own.</summary>
    private int MostAtOnce => Entries.Any(e => e.IsWeight) ? 1 : MaxQuantity;

    /// <summary>
    /// The number pad types a weighed package's weight, since its quantity is always one. A
    /// digit goes in at the right, as on a register: 1, 5, 3 is 0.01, 0.15, 1.53, so there is
    /// no point to leave out. False for any other label, whose quantity the pad types.
    /// </summary>
    private bool KeyWeight(Func<int, int> change)
    {
        if (Entries.FirstOrDefault(e => e.IsWeight) is not { } weight)
        {
            return false;
        }

        int hundredths = change(WeighedPackage.TryRead(weight.Text, out decimal pounds) ? (int)(pounds * 100) : 0);
        if (hundredths < 100_000)
        {
            weight.Text = hundredths == 0 ? string.Empty : (hundredths / 100m).ToString("0.00", CultureInfo.InvariantCulture);
        }

        return true;
    }

    /// <summary>The field the on-screen keyboard types into: a question's, or the search when null.</summary>
    public void TypeInto(CounterEntry? entry) => _typingInto = entry;

    /// <summary>What was entered, as the label prints it.</summary>
    private Dictionary<string, string> Answers() =>
        Entries.ToDictionary(e => e.Question.Label, e => e.Text.Trim(), StringComparer.OrdinalIgnoreCase);

    private void EntryChanged()
    {
        if (!_clearingEntries)
        {
            _ = RefreshPreviewAsync();
        }
    }

    /// <summary>Forgets what was entered. True if there was anything.</summary>
    private bool ClearEntries()
    {
        bool any = Entries.Any(e => e.Text.Length > 0);
        _clearingEntries = true;
        foreach (CounterEntry entry in Entries)
        {
            entry.Text = string.Empty;
            entry.MustChoose = false;
        }

        _clearingEntries = false;
        return any;
    }

    /// <summary>Forgets the weight of the package just labelled, so the next cannot print with it. True if there was one.</summary>
    private bool ClearWeight()
    {
        if (Entries.FirstOrDefault(e => e.IsWeight) is not { } weight)
        {
            return false;
        }

        weight.Text = string.Empty;
        return true;
    }

    /// <summary>The labels of the set on screen that Print would print; null for a design that does not number them.</summary>
    private IReadOnlyList<LabelNumber>? Numbers() =>
        Entries.Any(e => e.IsNumbers) ? LabelNumbers.Chosen(Answers(), Math.Max(1, ParsedQuantity), out _) : null;

    /// <summary>
    /// After some of a set were printed again, puts the screen back to one label: left as it
    /// was, the next Print would print those again, or with them forgotten the whole set.
    /// </summary>
    private void ClearNumbers()
    {
        if (Entries.FirstOrDefault(e => e.IsNumbers && e.Text.Length > 0) is { } numbers)
        {
            Quantity = "1";
            numbers.MustChoose = false;
            numbers.Text = string.Empty;
        }
    }

    /// <summary>A numbered label shows how many there are.</summary>
    partial void OnQuantityChanged(string value)
    {
        if (!_clearingEntries && Entries.Any(e => e.IsNumbers))
        {
            _ = RefreshPreviewAsync();
        }
        else
        {
            KeepShown();
        }

        if (_shown is { Quantity: > 0 } line)
        {
            StatusMessage = $"Ticked {line.What}";
        }
    }

    /// <summary>Asks what the label on screen needs, keeping the answer to a question asked already: another design may ask the same.</summary>
    private void ShowQuestions()
    {
        IReadOnlyList<CounterQuestion> questions = SelectedProduct is { } row && SelectedTemplate is { } template && _session.Ready
            ? CounterQuestions.For(template, new FieldContext(row.Product, _session.Station!, template, PackDate))
            : [];
        if (questions.SequenceEqual(Entries.Select(e => e.Question)))
        {
            return;
        }

        Dictionary<string, string> kept = Answers();
        bool mustChoose = Entries.Any(e => e.MustChoose);
        Entries.Clear();
        _typingInto = null;
        _clearingEntries = true;
        foreach (CounterQuestion question in questions)
        {
            Entries.Add(new CounterEntry(question, EntryChanged)
            {
                Text = kept.GetValueOrDefault(question.Label, string.Empty),
                MustChoose = mustChoose && question == LabelNumbers.Question,
            });
        }

        _clearingEntries = false;
        EntryCount = Entries.Count;
        if (ParsedQuantity > MostAtOnce)
        {
            Quantity = "1";
        }
    }
}
