using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Gumption.Station.ViewModels;

/// <summary>A part of a station that a section of Stations holds, folded to a line until it is opened (D72).</summary>
public enum StationPart
{
    /// <summary>Where its products come from: a file or a database.</summary>
    ProductList,

    /// <summary>Which of the list's rows it reads.</summary>
    RowsRead,

    /// <summary>The table of product facts, and how the list's products find theirs (D82).</summary>
    Facts,

    /// <summary>The file of values given item by item (D17), such as a shop's own list (D70).</summary>
    ItemValues,

    /// <summary>Which column of the list, and of the item values, gives each field.</summary>
    Columns,

    /// <summary>What else the station's list shows of each product (D75).</summary>
    AlsoShown,

    /// <summary>How often the list and the facts are read again, and how old either may be (D86).</summary>
    Ages,

    /// <summary>Where each product's weight or count comes from.</summary>
    Weight,

    /// <summary>The rules, in the order they run.</summary>
    Rules,

    /// <summary>The examples the rules must agree with.</summary>
    Examples,

    /// <summary>The values its labels print, such as the packer line.</summary>
    Statements,

    /// <summary>Which states' words beside a date its labels keep (D24).</summary>
    DateLaws,

    /// <summary>The days staff may date a label other than today (D25).</summary>
    PackDates,

    /// <summary>The design each product prints with.</summary>
    Designs,
}

/// <summary>What a section of a station, or a part of one, says of itself where it is not shown: its name, what it holds, its problems, and whether it has changed.</summary>
public abstract partial class StationEntry(string name) : ObservableObject
{
    public string Name { get; } = name;

    /// <summary>Its problems, or what it holds back, in words: "2 problems", "3 held"; empty when there is nothing to say.</summary>
    [ObservableProperty]
    public partial string Note { get; set; } = string.Empty;

    [ObservableProperty]
    public partial NoticeKind NoteKind { get; set; }

    /// <summary>Whether it holds changes not yet saved.</summary>
    [ObservableProperty]
    public partial bool Changed { get; set; }

    /// <summary>What it holds, in a line.</summary>
    [ObservableProperty]
    public partial string Summary { get; set; } = string.Empty;

    /// <summary>Its note and its changes, as one line: "2 problems, changed".</summary>
    public string Status => string.Join(", ", new[] { Note, Changed ? "changed" : string.Empty }.Where(s => s.Length > 0));

    /// <summary>
    /// What UI Automation, and a screen reader, names it: the name, then its status, such as
    /// "Rules, 2 problems, changed". A property, so a binding hears it change, as it does not
    /// a binding to the entry itself.
    /// </summary>
    public virtual string Spoken => Status.Length == 0 ? Name : $"{Name}, {Status}";

    partial void OnNoteChanged(string value) => Restate();

    partial void OnChangedChanged(bool value) => Restate();

    partial void OnSummaryChanged(string value) => Restate();

    private void Restate()
    {
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(Spoken));
    }

    public override string ToString() => Spoken;
}

/// <summary>A section of the station shown, as the strip above its page offers it.</summary>
public sealed class SectionEntry(StationSection section) : StationEntry(section.ToString())
{
    public StationSection Section { get; } = section;
}

/// <summary>
/// A part of the station shown (D72): a line that says what is set in it and whether it needs
/// a look, and opens in place to set it. Open or closed is a person's to say, and stays as the
/// stations change, so one part of each can be compared; one with something to do in it opens
/// itself when its station is shown.
/// </summary>
public sealed partial class PartEntry(StationPart part) : StationEntry(NameOf(part))
{
    private bool _fitting;
    private bool _wanted;

    public StationPart Part { get; } = part;

    public StationSection Section { get; } = SectionOf(part);

    /// <summary>Its problems, said at its top when it is open.</summary>
    public ObservableCollection<StationProblem> Problems { get; } = [];

    [ObservableProperty]
    public partial bool IsOpen { get; set; }

    /// <summary>Raised when it is opened from elsewhere, such as from a problem, so the view can show it.</summary>
    public event EventHandler? Shown;

    /// <summary>Its name, then what it holds and its status, since a screen reader has only this of a part that is folded.</summary>
    public override string Spoken => string.Join(", ", new[] { Name, Summary.TrimEnd('.'), Status }.Where(s => s.Length > 0));

    partial void OnIsOpenChanged(bool value) => _wanted = _fitting ? _wanted : value;

    /// <summary>
    /// Whether something is to be done in it: a problem, a choice not made. Products the item
    /// values lack are said in its line, and are not: a list may never have them all.
    /// </summary>
    internal bool HasToDo => Problems.Count > 0 || NoteKind is NoticeKind.Problem or NoticeKind.Waiting;

    /// <summary>As a station is first shown: open if a person opened it, or if there is something to do in it.</summary>
    internal void Fit()
    {
        _fitting = true;
        IsOpen = _wanted || HasToDo;
        _fitting = false;
    }

    internal void Show()
    {
        IsOpen = true;
        Shown?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The section a part is in: List for all that is read, Rules for what is done to it, Labels for what is printed.</summary>
    public static StationSection SectionOf(StationPart part) => part switch
    {
        StationPart.ProductList or StationPart.RowsRead or StationPart.Facts or StationPart.ItemValues or StationPart.Columns or StationPart.AlsoShown or StationPart.Ages => StationSection.List,
        StationPart.Weight or StationPart.Rules or StationPart.Examples => StationSection.Rules,
        _ => StationSection.Labels,
    };

    internal static string NameOf(StationPart part) => part switch
    {
        StationPart.ProductList => "Product list",
        StationPart.RowsRead => "Rows read",
        StationPart.Facts => "Product facts",
        StationPart.ItemValues => "Item values",
        StationPart.Columns => "Which column gives what",
        StationPart.AlsoShown => "What else the list shows",
        StationPart.Ages => "How old the list and the facts may be",
        StationPart.Weight => "Weight or count",
        StationPart.Rules => "Rules, in the order they run",
        StationPart.Examples => "Examples the rules must agree with",
        StationPart.Statements => "What the labels say",
        StationPart.DateLaws => "Date-label laws",
        StationPart.PackDates => "Pack dates staff may choose",
        _ => "Which design each product gets",
    };
}

/// <summary>
/// A field the designs read, with the product list's column it comes from beside the item
/// values' (D72): the item values' is what prints where it gives something. Either is null
/// where there is nothing to choose there.
/// </summary>
public sealed record FieldRow(string Field, StationColumn? List, StationColumn? Values)
{
    public bool HasValues => Values is not null;

    /// <summary>What the list's choice is read as, alone: by the field, and by which of the two it is where there are two.</summary>
    public string ListName => Values is null ? Field : $"{Field}, from the product list";

    public string ValuesName => $"{Field}, from the item values";

    public override string ToString() => string.Join("; ", new[] { List?.ToString() ?? Field, Values is { Column.Length: > 0 } v ? $"item values: {v.Column}" : string.Empty }.Where(s => s.Length > 0));
}
