using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Gumption.Configuration;
using Gumption.Data;

namespace Gumption.Station.ViewModels;

/// <summary>A step a rule can be added as on Stations, and the words of the button that adds it.</summary>
public sealed record RuleAdd(RuleStep Step, string Words)
{
    public override string ToString() => Words;
}

/// <summary>A row of a lookup rule's table: a value, and what it stands for.</summary>
public sealed partial class LookupEntry : ObservableObject
{
    private readonly Action _changed;

    public LookupEntry(string value, string standsFor, Action changed)
    {
        Value = value;
        StandsFor = standsFor;
        _changed = changed;
    }

    [ObservableProperty]
    public partial string Value { get; set; }

    partial void OnValueChanged(string value) => _changed?.Invoke();

    [ObservableProperty]
    public partial string StandsFor { get; set; }

    partial void OnStandsForChanged(string value) => _changed?.Invoke();

    /// <summary>What UI Automation, and a screen reader, names the row.</summary>
    public override string ToString() => $"{(Value.Length == 0 ? "(empty)" : Value)} stands for {(StandsFor.Length == 0 ? "(empty)" : StandsFor)}";
}

/// <summary>
/// One of a station's rules on Stations (D17): what it does, in a line; its problems; what it
/// did to the list as read; and, opened, the fields its step has, each written to the rule
/// as it is set. The weight rule is set above it, under where the weight comes from, and a
/// second weight rule in the station's file; both are listed here, in their place, since
/// the rules run in order and what a rule reads may be what one before it wrote.
/// </summary>
public sealed partial class RuleCard : ObservableObject
{
    /// <summary>What a rule does when it cannot give its value, to choose: the segmented choice's words.</summary>
    public static IReadOnlyList<string> Failures { get; } = ["Hold the product", "Keep what was there"];

    /// <summary>The steps a rule can be added as on Stations, with the words of the button that adds each.</summary>
    public static IReadOnlyList<RuleAdd> Adds { get; } =
    [
        new(RuleStep.Extract, "Take fields out of a field"),
        new(RuleStep.Replace, "Replace text in a field"),
        new(RuleStep.Trim, "Trim the spaces off a field"),
        new(RuleStep.Lookup, "Look up a value in a table"),
    ];

    private readonly DesignerViewModel _owner;

    internal RuleCard(DesignerViewModel owner, ItemRule rule, int index, int count, bool isWeightRule)
    {
        _owner = owner;
        Rule = rule;
        Index = index;
        IsWeightRule = isWeightRule;
        CanMoveUp = index > 0;
        CanMoveDown = index < count - 1;
        foreach ((string value, string standsFor) in rule.Table)
        {
            Table.Add(new LookupEntry(value, standsFor, WriteTable));
        }
    }

    public ItemRule Rule { get; }

    /// <summary>Where the rule is in the station's rules, from 0.</summary>
    public int Index { get; }

    /// <summary>What a refusal calls the rule: its tag, or <c>rules[n]</c>.</summary>
    public string Name => Rule.NameAt(Index);

    public bool IsWeightRule { get; }

    /// <summary>Its fields are set here: every step but reading a weight, which the weight rule above sets.</summary>
    public bool Editable => Rule.Step != RuleStep.Quantity;

    public bool CanMoveUp { get; }

    public bool CanMoveDown { get; }

    /// <summary>Where a rule that is not edited here is edited.</summary>
    public string? EditedElsewhere => Rule.Step != RuleStep.Quantity
        ? null
        : IsWeightRule
            ? "Set above, under where each product's weight or count comes from."
            : "A second weight rule, written in the station's file: moved or removed here, and edited there.";

    [ObservableProperty]
    public partial string Summary { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Problems { get; set; } = string.Empty;

    /// <summary>How its problems are shown: one that stops the station makes them all what to put right.</summary>
    [ObservableProperty]
    public partial NoticeKind ProblemsKind { get; set; }

    /// <summary>What the rule did to the list as read: how many products it changed, such as which, and how many it held.</summary>
    [ObservableProperty]
    public partial string Preview { get; set; } = string.Empty;

    /// <summary>Its fields are shown, to set.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OpenWords), nameof(OpenName))]
    public partial bool IsOpen { get; set; }

    /// <summary>The words of the button that opens it, and closes it again.</summary>
    public string OpenWords => IsOpen ? "Done" : "Edit";

    /// <summary>What the buttons on the card are named by, since a page of cards has several of each.</summary>
    public string OpenName => $"{OpenWords} {Name}";

    public string MoveUpName => $"Move {Name} up";

    public string MoveDownName => $"Move {Name} down";

    public string RemoveName => $"Remove {Name}";

    /// <summary>The rule's tag: what its refusals and notes call it. Empty for <c>rules[n]</c>.</summary>
    public string RuleName
    {
        get => Rule.Tag ?? string.Empty;
        set => Edit(r => r.Tag = value.Trim().Length == 0 ? null : value.Trim());
    }

    /// <summary>The field it reads.</summary>
    public string From
    {
        get => Rule.From;
        set => Edit(r => r.From = value.Trim());
    }

    /// <summary>The field it writes; empty for the one it reads, where its step allows.</summary>
    public string Into
    {
        get => Rule.Into ?? string.Empty;
        set => Edit(r => r.Into = value.Trim().Length == 0 ? null : value.Trim());
    }

    /// <summary>Its regular expression, as typed: a pattern that cannot run is written, and its problem said.</summary>
    public string Pattern
    {
        get => Rule.Pattern ?? string.Empty;
        set => Edit(r => r.Pattern = value.Length == 0 ? null : value);
    }

    /// <summary>What replaces each match; <c>$1</c> or <c>${name}</c> name a group.</summary>
    public string With
    {
        get => Rule.With ?? string.Empty;
        set => Edit(r => r.With = value.Length == 0 ? null : value);
    }

    public bool HasPattern => Rule.Step is RuleStep.Extract or RuleStep.Replace;

    public bool HasWith => Rule.Step == RuleStep.Replace;

    public bool HasInto => Rule.Step is RuleStep.Replace or RuleStep.Trim or RuleStep.Lookup;

    public bool HasTable => Rule.Step == RuleStep.Lookup;

    /// <summary>
    /// Whether it can fail: an extract whose pattern does not match, or a lookup of a value not
    /// in its table. A replace or a trim always gives its value, so what it does on failing is
    /// not asked.
    /// </summary>
    public bool CanFail => Rule.Step is RuleStep.Extract or RuleStep.Lookup;

    /// <summary>What the field it writes is, as the step has it.</summary>
    public string IntoHelp => Rule.Step == RuleStep.Lookup
        ? "The field the value it stands for is written to; required."
        : "Left empty, the field it reads is changed in place.";

    public string PatternHelp => Rule.Step == RuleStep.Extract
        ? "A regular expression with a named group for each field it gives, such as (?<size>\\d+oz)$."
        : "A regular expression; each match is replaced.";

    /// <summary>The fields an extract rule's pattern gives, as its groups name them.</summary>
    public string Gives => Rule.Step != RuleStep.Extract
        ? string.Empty
        : ItemRuleSet.NewFields(Rule).ToList() is { Count: > 0 } fields
            ? $"It gives {string.Join(", ", fields)}."
            : "It gives no field until its pattern names a group, as (?<size>...).";

    public ObservableCollection<LookupEntry> Table { get; } = [];

    /// <summary>Which products it is for: none, or one filter.</summary>
    public ObservableCollection<RowFilter> Where { get; } = [];

    /// <summary>Which products it is for: every product, or those a filter matches.</summary>
    public string Scope
    {
        get => Where.Count > 0 ? DesignerViewModel.WeightScopes[1] : DesignerViewModel.WeightScopes[0];
        set
        {
            if (value == DesignerViewModel.WeightScopes[1] && Where.Count == 0)
            {
                _owner.AddRuleWhere(this);
            }
            else if (value == DesignerViewModel.WeightScopes[0])
            {
                foreach (RowFilter filter in Where.ToList())
                {
                    _owner.RemoveFilterCommand.Execute(filter);
                }
            }

            OnPropertyChanged();
        }
    }

    public static IReadOnlyList<string> Scopes => DesignerViewModel.WeightScopes;

    /// <summary>What it does when it cannot give its value.</summary>
    public string Failure
    {
        get => Rule.OnFailure == RuleFailure.Keep ? Failures[1] : Failures[0];
        set
        {
            if (value is not null)
            {
                Edit(r => r.OnFailure = value == Failures[1] ? RuleFailure.Keep : RuleFailure.Refuse);
            }
        }
    }

    /// <summary>A statement the law requires that it writes, which it cannot keep when it fails.</summary>
    public string? Regulated => ItemRuleSet.Writes(Rule).FirstOrDefault(ItemRule.Regulated.Contains);

    public string FailureNote => Regulated is { } writes
        ? $"It writes {writes}, a statement the law requires: a product whose {writes} it cannot give is held, never printed with a guess."
        : "Held, the product prints no label until its value is given; kept, it prints with what was there, and is listed to check on Review.";

    [RelayCommand]
    private void Open() => _owner.OpenRule(this, !IsOpen);

    [RelayCommand]
    private void MoveUp() => _owner.MoveRule(this, -1);

    [RelayCommand]
    private void MoveDown() => _owner.MoveRule(this, 1);

    [RelayCommand]
    private void Remove() => _owner.RemoveRule(this);

    [RelayCommand]
    private void AddEntry() => Table.Add(new LookupEntry(string.Empty, string.Empty, WriteTable));

    [RelayCommand]
    private void RemoveEntry(LookupEntry? entry)
    {
        if (entry is not null && Table.Remove(entry))
        {
            WriteTable();
        }
    }

    /// <summary>What UI Automation, and a screen reader, names the card.</summary>
    public override string ToString() => Summary;

    /// <summary>The table as set, its empty rows left out; a value given twice keeps the last.</summary>
    private void WriteTable() => Edit(r =>
    {
        r.Table.Clear();
        foreach (LookupEntry entry in Table.Where(e => e.Value.Trim().Length > 0))
        {
            r.Table[entry.Value.Trim()] = entry.StandsFor;
        }
    });

    private void Edit(Action<ItemRule> change)
    {
        _owner.EditRule(this, change);
        OnPropertyChanged(string.Empty);
    }

    /// <summary>Said again after any change to the station: its line, its problems and what it did to the list.</summary>
    internal void Show(string summary, string problems, NoticeKind kind, string preview)
    {
        Summary = summary;
        (Problems, ProblemsKind) = (problems, kind);
        Preview = preview;
        OnPropertyChanged(nameof(Gives));
        OnPropertyChanged(nameof(FailureNote));
        OnPropertyChanged(nameof(Regulated));
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(OpenName));
        OnPropertyChanged(nameof(MoveUpName));
        OnPropertyChanged(nameof(MoveDownName));
        OnPropertyChanged(nameof(RemoveName));
    }
}
