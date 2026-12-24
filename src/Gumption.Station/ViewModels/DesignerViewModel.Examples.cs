using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using Gumption.Configuration;
using Gumption.Data;

namespace Gumption.Station.ViewModels;

/// <summary>
/// Stations: the examples a station's rules must agree with (D17). Each is a card under the
/// rules, saying whether they agree and, where not, each field they give otherwise. One is
/// added empty, or kept from a product on Review as the rules read it there, which is how
/// it is checked before it is kept: what they give then is what they must give after.
/// </summary>
public sealed partial class DesignerViewModel
{
    /// <summary>The station's examples, in the order of its file, each a card.</summary>
    public ObservableCollection<ExampleCard> ExampleCards { get; } = [];

    /// <summary>The fields an example can say the rules give: those any rule writes, and those they read.</summary>
    public ObservableCollection<string> ExpectFields { get; } = [];

    /// <summary>The example shown open, by its place, kept as the cards are made again.</summary>
    private int? _openExample;

    /// <summary>Whether the station has examples to show.</summary>
    public bool HasExampleCards => ExampleCards.Count > 0;

    /// <summary>The station's examples, each a card, made again: when the station changes, and when one is added, taken or removed.</summary>
    private void ShowExampleEditors()
    {
        ExampleCards.Clear();
        ExpectFields.Clear();
        if (SelectedStation is not { } s)
        {
            OnPropertyChanged(nameof(HasExampleCards));
            return;
        }

        List<RuleCase> cases = s.Products.Cases;
        for (int i = 0; i < cases.Count; i++)
        {
            ExampleCards.Add(new ExampleCard(this, cases[i], i) { IsOpen = i == _openExample });
        }

        foreach (string field in s.Products.Rules.SelectMany(ItemRuleSet.Writes).Concat(RuleFields).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            ExpectFields.Add(field);
        }

        ShowExampleStatus();
    }

    /// <summary>Whether the rules agree with each example, and where not, how: said again whenever the rules or the examples change.</summary>
    private void ShowExampleStatus()
    {
        ItemRuleSet? set = RulesThatRun();
        foreach (ExampleCard card in ExampleCards)
        {
            card.Show(set is null ? null : ItemRuleCheck.Differences(set, card.Example));
        }

        OnPropertyChanged(nameof(HasExampleCards));
    }

    /// <summary>
    /// The station's rules, built to run, or null while one has a problem: the
    /// configuration's check runs the examples only once the rules are right, so an example
    /// is not called wrong for what a rule half set gives it.
    /// </summary>
    private ItemRuleSet? RulesThatRun()
    {
        if (SelectedStation is not { } s || Problems.Any(p => p.Section == StationSection.Rules && p.Text.StartsWith("rules[", StringComparison.Ordinal)))
        {
            return null;
        }

        try
        {
            return ItemRuleSet.Compile(s.Products.Rules);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// <summary>An example's fields changed on its card: the station's examples are checked again.</summary>
    internal void EditExample(ExampleCard card, Action<RuleCase> change) => EditRules(_ => change(card.Example));

    /// <summary>An example opened to set, the one open before closed; or closed.</summary>
    internal void OpenExample(ExampleCard card, bool open)
    {
        _openExample = open ? card.Index : null;
        foreach (ExampleCard other in ExampleCards)
        {
            other.IsOpen = open && ReferenceEquals(other, card);
        }
    }

    internal void RemoveExample(ExampleCard card)
    {
        EditRules(p => p.Cases.Remove(card.Example));
        _openExample = null;
        ShowExampleEditors();
    }

    /// <summary>
    /// What the rules give the example's fields now, taken in its place: for an example the
    /// rules were changed to read otherwise, by someone who has read the difference on its
    /// card and found the rules right. One at a time, never all at once.
    /// </summary>
    internal void TakeExample(ExampleCard card)
    {
        if (SelectedStation is not { } s || RulesThatRun() is not { } set)
        {
            return;
        }

        RuleCase now = ItemRuleCheck.Expected(set, s.Products.Rules, card.Example.Given);
        EditRules(_ =>
        {
            card.Example.Expect = now.Expect;
            card.Example.Refused = now.Refused;
        });
        _openExample = card.IsOpen ? card.Index : _openExample;
        ShowExampleEditors();
    }

    /// <summary>An example added at the end, with nothing in it yet, and opened to set.</summary>
    [RelayCommand]
    private void AddExample()
    {
        if (SelectedStation is not { } s)
        {
            return;
        }

        EditRules(p => p.Cases.Add(new RuleCase()));
        _openExample = s.Products.Cases.Count - 1;
        ShowExampleEditors();
    }

    /// <summary>
    /// A product on Review kept as an example: the fields the rules read, as the list gives
    /// them, and what the rules give them now, or that they hold it. What they give is on
    /// Review beside the button, so it is read before it is kept.
    /// </summary>
    [RelayCommand]
    private void KeepExample(string? code)
    {
        if (SelectedStation is not { } s || _listRead.FirstOrDefault(p => p.Code == code) is not { } product)
        {
            return;
        }

        if (RulesThatRun() is null || ItemRuleCheck.ExampleOf(s.Products.Rules, product) is not { } example)
        {
            Status = $"{code} is not kept as an example: put right the problems with the rules first, since an example keeps what they give.";
            return;
        }

        if (s.Products.Cases.Any(c => SameFields(c.Given, example.Given)))
        {
            Status = $"{code} is an example already.";
            return;
        }

        EditRules(p => p.Cases.Add(example));
        ShowExampleEditors();
        Status = $"{code} is kept as example {s.Products.Cases.Count}, under Rules: the rules must give it what they give it now.";
    }

    /// <summary>Whether a product on Review is an example already: one gives the rules the same fields.</summary>
    private bool IsExample(Product product, StationProfile s) =>
        s.Products.Cases.Count > 0 && ItemRuleCheck.GivenOf(s.Products.Rules, product) is var given && s.Products.Cases.Any(c => SameFields(c.Given, given));

    private static bool SameFields(IReadOnlyDictionary<string, string> a, IReadOnlyDictionary<string, string> b) =>
        a.Count == b.Count && a.All(kv => b.TryGetValue(kv.Key, out string? v) && v == kv.Value);
}
