using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Gumption.Configuration;

namespace Gumption.Station.ViewModels;

/// <summary>A field of an example: its name and its value, as the list gives it or as the rules must give it.</summary>
public sealed partial class ExampleField : ObservableObject
{
    private readonly Action _changed;

    public ExampleField(string field, string value, Action changed)
    {
        Field = field;
        Value = value;
        _changed = changed;
    }

    [ObservableProperty]
    public partial string Field { get; set; }

    partial void OnFieldChanged(string value) => _changed?.Invoke();

    [ObservableProperty]
    public partial string Value { get; set; }

    partial void OnValueChanged(string value) => _changed?.Invoke();

    /// <summary>What UI Automation, and a screen reader, names the row.</summary>
    public override string ToString() => $"{(Field.Length == 0 ? "(no field)" : Field)} \"{Value}\"";
}

/// <summary>
/// One of a station's examples on Stations (D17): a product's fields as the list gives them,
/// and what the rules must give it, or that they hold it; whether the rules agree, and where
/// not, each field they give otherwise; and, opened, its fields, each written to the example
/// as it is set. Where the rules disagree, what they give may be taken in its place, once
/// someone has read the difference and found the rules right.
/// </summary>
public sealed partial class ExampleCard : ObservableObject
{
    /// <summary>What the rules must do with the example, to choose: the segmented choice's words.</summary>
    public static IReadOnlyList<string> Outcomes { get; } = ["Give these values", "Hold the product"];

    private readonly DesignerViewModel _owner;

    internal ExampleCard(DesignerViewModel owner, RuleCase example, int index)
    {
        _owner = owner;
        Example = example;
        Index = index;
        foreach ((string field, string value) in example.Given)
        {
            Given.Add(new ExampleField(field, value, WriteGiven));
        }

        foreach ((string field, string value) in example.Expect)
        {
            Expect.Add(new ExampleField(field, value, WriteExpect));
        }
    }

    public RuleCase Example { get; }

    /// <summary>Where the example is in the station's examples, from 0, as the configuration's check counts: <c>cases[0]</c>.</summary>
    public int Index { get; }

    /// <summary>The example's heading, counted from 1.</summary>
    public string Title => $"Example {Index + 1}";

    /// <summary>The fields the list gives, in a line.</summary>
    public string GivenLine => Example.Given.Count == 0
        ? "No fields given yet."
        : $"Given {Line(Example.Given)}.";

    /// <summary>What the rules must do with them, in a line.</summary>
    public string ExpectLine => Example.Refused
        ? "The rules hold the product."
        : Example.Expect.Count == 0
            ? "It says nothing the rules must give yet."
            : $"The rules give {Line(Example.Expect)}.";

    public ObservableCollection<ExampleField> Given { get; } = [];

    public ObservableCollection<ExampleField> Expect { get; } = [];

    /// <summary>Whether the rules agree with it, as the station loads it.</summary>
    [ObservableProperty]
    public partial bool Agrees { get; set; }

    /// <summary>The rules agree, or how they do not: each field they give otherwise, a line each.</summary>
    [ObservableProperty]
    public partial string Verdict { get; set; } = string.Empty;

    /// <summary>How the verdict is shown.</summary>
    [ObservableProperty]
    public partial NoticeKind VerdictKind { get; set; }

    /// <summary>The rules can run and disagree, so what they give may be taken in the example's place.</summary>
    [ObservableProperty]
    public partial bool CanTake { get; set; }

    /// <summary>Its fields are shown, to set.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OpenWords), nameof(OpenName))]
    public partial bool IsOpen { get; set; }

    /// <summary>The words of the button that opens it, and closes it again.</summary>
    public string OpenWords => IsOpen ? "Done" : "Edit";

    /// <summary>What the buttons on the card are named by, since a page of cards has several of each.</summary>
    public string OpenName => $"{OpenWords} {Title.ToLowerInvariant()}";

    public string TakeName => $"Take what the rules give for {Title.ToLowerInvariant()}";

    public string RemoveName => $"Remove {Title.ToLowerInvariant()}";

    /// <summary>What the rules must do: give the values below, or hold the product.</summary>
    public string Outcome
    {
        get => Example.Refused ? Outcomes[1] : Outcomes[0];
        set
        {
            if (value is not null)
            {
                Edit(e => e.Refused = value == Outcomes[1]);
            }
        }
    }

    /// <summary>The rules must give values, which are listed to set; a product they hold has none.</summary>
    public bool GivesValues => !Example.Refused;

    [RelayCommand]
    private void Open() => _owner.OpenExample(this, !IsOpen);

    [RelayCommand]
    private void Remove() => _owner.RemoveExample(this);

    [RelayCommand]
    private void Take() => _owner.TakeExample(this);

    [RelayCommand]
    private void AddGiven() => Given.Add(new ExampleField(string.Empty, string.Empty, WriteGiven));

    [RelayCommand]
    private void AddExpect() => Expect.Add(new ExampleField(string.Empty, string.Empty, WriteExpect));

    /// <summary>A field taken out of what is given, or of what the rules must give: both lists' rows have the one button.</summary>
    [RelayCommand]
    private void RemoveField(ExampleField? field)
    {
        if (field is not null && Given.Remove(field))
        {
            WriteGiven();
        }
        else if (field is not null && Expect.Remove(field))
        {
            WriteExpect();
        }
    }

    /// <summary>What UI Automation, and a screen reader, names the card.</summary>
    public override string ToString() => $"{Title}: {GivenLine}";

    /// <summary>
    /// What the rules make of it, said again: null when the rules cannot run as they stand,
    /// as the configuration's check runs the examples only once the rules are right; empty
    /// when they agree; or each way they do not.
    /// </summary>
    internal void Show(IReadOnlyList<string>? differences)
    {
        Agrees = differences is { Count: 0 };
        VerdictKind = differences switch { null => NoticeKind.Waiting, { Count: 0 } => NoticeKind.Good, _ => NoticeKind.Caution };
        CanTake = differences is { Count: > 0 };
        Verdict = differences switch
        {
            null => "Checked once the problems with the rules above are put right.",
            { Count: 0 } => "The rules agree.",
            _ => "The rules disagree: " + string.Join("; ", differences) + ".",
        };
        OnPropertyChanged(nameof(GivenLine));
        OnPropertyChanged(nameof(ExpectLine));
        OnPropertyChanged(nameof(Outcome));
        OnPropertyChanged(nameof(GivesValues));
    }

    private static string Line(IReadOnlyDictionary<string, string> fields) =>
        string.Join(", ", fields.Select(kv => $"{kv.Key} \"{kv.Value}\""));

    /// <summary>The fields the list gives, those named with a value: a field left out is read as empty.</summary>
    private void WriteGiven() => Edit(e =>
    {
        e.Given.Clear();
        foreach (ExampleField field in Given.Where(f => f.Field.Trim().Length > 0 && f.Value.Length > 0))
        {
            e.Given[field.Field.Trim()] = field.Value;
        }
    });

    /// <summary>The fields the rules must give, those named: one left empty says they give it none.</summary>
    private void WriteExpect() => Edit(e =>
    {
        e.Expect.Clear();
        foreach (ExampleField field in Expect.Where(f => f.Field.Trim().Length > 0))
        {
            e.Expect[field.Field.Trim()] = field.Value;
        }
    });

    private void Edit(Action<RuleCase> change) => _owner.EditExample(this, change);
}
