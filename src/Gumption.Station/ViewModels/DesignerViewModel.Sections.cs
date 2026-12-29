using System.Collections.ObjectModel;
using System.Text.Json.Nodes;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Gumption.Configuration;
using Gumption.Data;

namespace Gumption.Station.ViewModels;

/// <summary>A part of a station on Stations (D18), in the order its data goes from the list to the label.</summary>
public enum StationSection
{
    /// <summary>Its name, and how each other part stands.</summary>
    Station,

    /// <summary>Where its products come from, which column holds what, and the list as it reads.</summary>
    List,

    /// <summary>The filters on the list's rows, the weight rule and the item values.</summary>
    Rules,

    /// <summary>Its products as the rules read them: held, to check, and all.</summary>
    Review,

    /// <summary>What its labels print: the packer line, its design, and the design for each kind of product.</summary>
    Labels,
}

/// <summary>
/// Something to put right in a station, and the section it is in. One that blocks is an
/// error the configuration would refuse to load (<paramref name="Refused"/>), which Save
/// refuses too, or something the station cannot print without, as its guided setup asks
/// (D15), which Save keeps; one that does not block is said, and left to the reader.
/// </summary>
public sealed record StationProblem(StationSection Section, string Text, bool Blocks, bool Refused = false)
{
    /// <summary>How it is shown: as what stops the station, or as worth a look.</summary>
    public NoticeKind Kind => Blocks ? NoticeKind.Problem : NoticeKind.Caution;

    /// <summary>What a list shows, and so what UI Automation, and a screen reader, names it.</summary>
    public override string ToString() => $"{Section}: {Text}";
}

/// <summary>A section of the station shown, as the strip above its page offers it: its name, its problems, and whether it has changed.</summary>
public sealed partial class SectionEntry(StationSection section) : ObservableObject
{
    public StationSection Section { get; } = section;

    public string Name { get; } = section.ToString();

    /// <summary>Its problems, or what it holds back, in words: "2 problems", "3 held"; empty when there is nothing to say.</summary>
    [ObservableProperty]
    public partial string Note { get; set; } = string.Empty;

    [ObservableProperty]
    public partial NoticeKind NoteKind { get; set; }

    /// <summary>Whether it holds changes not yet saved.</summary>
    [ObservableProperty]
    public partial bool Changed { get; set; }

    /// <summary>What it holds, in a line, as Station's list of the parts shows it.</summary>
    [ObservableProperty]
    public partial string Summary { get; set; } = string.Empty;

    /// <summary>Its note and its changes, as one line: "2 problems, changed".</summary>
    public string Status => string.Join(", ", new[] { Note, Changed ? "changed" : string.Empty }.Where(s => s.Length > 0));

    /// <summary>
    /// What UI Automation, and a screen reader, names it: the name, then its status, such as
    /// "Rules, 2 problems, changed". A property, so a binding hears it change, as it does not
    /// a binding to the entry itself.
    /// </summary>
    public string Spoken => Status.Length == 0 ? Name : $"{Name}, {Status}";

    partial void OnNoteChanged(string value) => Restate();

    partial void OnChangedChanged(bool value) => Restate();

    private void Restate()
    {
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(Spoken));
    }

    public override string ToString() => Spoken;
}

/// <summary>
/// Stations in five sections (D18): one chosen from the strip above the station's page,
/// each a page of its own, so the page is never twelve screens of a finger's scrolling.
/// Every section says its problems and its unsaved changes in words, worked out from the
/// station's whole draft, so one not shown is not one unseen. One Save saves them all.
/// </summary>
public sealed partial class DesignerViewModel
{
    /// <summary>
    /// Narrower than this, the station list and the station's page do not fit side by side
    /// with five sections a finger's width above the page: the list becomes a page of its own.
    /// The station list takes 230, the page's margins 40, and five sections about 100 each.
    /// </summary>
    public const double NarrowBelow = 760;

    public ObservableCollection<SectionEntry> Sections { get; } = [.. Enum.GetValues<StationSection>().Select(s => new SectionEntry(s))];

    /// <summary>The sections but Station, as Station lists them: what each holds, and how it stands.</summary>
    public IEnumerable<SectionEntry> Parts => Sections.Skip(1);

    /// <summary>The section shown. It stays as the stations change, so the same part of each can be compared.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Section), nameof(ShowsBar))]
    public partial SectionEntry? SelectedSection { get; set; }

    partial void OnSelectedSectionChanged(SectionEntry? value)
    {
        // A list's selection is never left empty: a tap on the selected section keeps it.
        if (value is null)
        {
            SelectedSection = Sections[0];
            return;
        }

        ShowSectionProblems();
    }

    /// <summary>Raised when a section is opened from a button, rather than from the strip, so the view can show it from its top, where its problems are.</summary>
    public event EventHandler<StationSection>? SectionOpened;

    /// <summary>The section shown, by name, for the view's visibility bindings.</summary>
    public StationSection Section => SelectedSection?.Section ?? StationSection.Station;

    /// <summary>Every problem of the station shown, the blocking first, each in its section.</summary>
    public ObservableCollection<StationProblem> Problems { get; } = [];

    /// <summary>The problems of the section shown, listed at the top of its page.</summary>
    public ObservableCollection<StationProblem> SectionProblems { get; } = [];

    /// <summary>The sections with a blocking problem, which the bar under the strip opens.</summary>
    public ObservableCollection<SectionEntry> BarSections { get; } = [];

    [ObservableProperty]
    public partial int BlockingCount { get; set; }

    /// <summary>The bar's heading: "There is a problem", or how many.</summary>
    public string BarHeading => BlockingCount == 1 ? "There is a problem" : $"There are {BlockingCount} problems";

    /// <summary>Whether the bar shows: a blocking problem, on any section but Station, which lists them all.</summary>
    public bool ShowsBar => BlockingCount > 0 && Section != StationSection.Station;

    /// <summary>
    /// Each station's status for the station list, worked out as the shown station's is. Only
    /// the station shown changes on an edit, so the others are worked out once, and again on
    /// a load or a save.
    /// </summary>
    [ObservableProperty]
    public partial IReadOnlyDictionary<StationProfile, string> StationStatuses { get; set; } = new Dictionary<StationProfile, string>(ReferenceEqualityComparer.Instance);

    private readonly Dictionary<StationProfile, string> _statuses = new(ReferenceEqualityComparer.Instance);

    /// <summary>Forgets every station's status, for a load or a save, which change them all.</summary>
    private void ForgetStatuses() => _statuses.Clear();

    /// <summary>Whether the window is too narrow for the station list beside the page (<see cref="NarrowBelow"/>).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsStationList), nameof(ShowsStationPage))]
    public partial bool IsNarrow { get; set; }

    /// <summary>On a narrow window, whether the station list is the page shown rather than a station.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsStationList), nameof(ShowsStationPage))]
    public partial bool StationListOpen { get; set; }

    public bool ShowsStationList => !IsNarrow || StationListOpen;

    public bool ShowsStationPage => !IsNarrow || !StationListOpen;

    /// <summary>The layout for a window <paramref name="width"/> wide.</summary>
    public void FitTo(double width) => IsNarrow = width < NarrowBelow;

    [RelayCommand]
    private void OpenStationList() => StationListOpen = true;

    /// <summary>Show a section: by its name, its entry, or a problem in it.</summary>
    [RelayCommand]
    public void OpenSection(object? which)
    {
        StationSection? section = which switch
        {
            StationSection s => s,
            SectionEntry e => e.Section,
            StationProblem p => p.Section,
            string name when Enum.TryParse(name, out StationSection s) => s,
            _ => null,
        };
        if (section is { } open)
        {
            SelectedSection = Sections[(int)open];
            SectionOpened?.Invoke(this, open);
        }
    }

    /// <summary>Show what <paramref name="fix"/> is for, once this has started: its station's part, or its design.</summary>
    public void OpenAt(LoadFix fix)
    {
        if (fix.Screen == FixScreen.Design)
        {
            SelectedTemplate = Templates.FirstOrDefault(t => t.Id == fix.Id) ?? SelectedTemplate;
            return;
        }

        SelectedStation = Stations.FirstOrDefault(s => s.Id == fix.Id) ?? SelectedStation;
        OpenSection(fix.Section);
    }

    [RelayCommand]
    private void NextSection() => SelectedSection = Sections[((int)Section + 1) % Sections.Count];

    [RelayCommand]
    private void PreviousSection() => SelectedSection = Sections[((int)Section + Sections.Count - 1) % Sections.Count];

    partial void OnBlockingCountChanged(int value)
    {
        OnPropertyChanged(nameof(BarHeading));
        OnPropertyChanged(nameof(ShowsBar));
    }

    /// <summary>
    /// Works out every section's problems, changes and summary from the station's whole
    /// draft: from the configuration's own check and the setup's, so what a section says
    /// is what the preflight and the station say.
    /// </summary>
    private void ShowSections()
    {
        OnPropertyChanged(nameof(ShowsBar));
        Problems.Clear();
        BarSections.Clear();
        if (Config is null || SelectedStation is not { } s)
        {
            BlockingCount = 0;
            ShowSectionProblems();
            foreach (SectionEntry entry in Sections)
            {
                (entry.Note, entry.NoteKind, entry.Changed, entry.Summary) = (string.Empty, NoticeKind.None, false, string.Empty);
            }

            return;
        }

        List<StationProblem> problems = ProblemsOf(s);

        // What the list could not read, on this computer: said, but not a fault of the station's,
        // since its list may be on the station's own computer.
        if (s.Products.HasList && ListUnread && ListSummary.Length > 0)
        {
            problems.Add(new StationProblem(StationSection.List, ListSummary, Blocks: false));
        }

        foreach (StationProblem problem in problems.OrderByDescending(p => p.Blocks).ThenBy(p => p.Section))
        {
            Problems.Add(problem);
        }

        ShowSectionProblems();
        BlockingCount = Problems.Count(p => p.Blocks);
        _statuses[s] = StatusOf(s, BlockingCount);

        HashSet<StationSection> changed = ChangedSections(s);
        string[] names = [.. s.Products.Rules.Select((r, i) => r.NameAt(i) + ": ")];
        int held = _listRead.Count(p => p.Holds.Count > 0);
        int check = _listRead.Count(p => p.Holds.Count == 0 && ToCheck(p, names) is not null);
        foreach (SectionEntry entry in Sections)
        {
            int blocking = Problems.Count(p => p.Section == entry.Section && p.Blocks);
            int notes = Problems.Count(p => p.Section == entry.Section && !p.Blocks);
            (entry.Note, entry.NoteKind) = (entry.Section, blocking, notes) switch
            {
                (_, > 0, _) => (Counted.Of(blocking, "problem"), NoticeKind.Problem),
                (StationSection.Review, _, _) when held > 0 => ($"{held} held", NoticeKind.Caution),
                (StationSection.Review, _, _) when check > 0 => ($"{check} to check", NoticeKind.Caution),
                (_, _, > 0) => ($"{notes} to check", NoticeKind.Caution),
                _ => (string.Empty, NoticeKind.None),
            };
            entry.Changed = changed.Contains(entry.Section);
            entry.Summary = SummaryOf(entry.Section, s, held, check);
            if (blocking > 0)
            {
                BarSections.Add(entry);
            }
        }

        foreach (StationProfile other in Stations.Where(st => !_statuses.ContainsKey(st)))
        {
            _statuses[other] = StatusOf(other, ProblemsOf(other).Count(p => p.Blocks));
        }

        StationStatuses = Stations.ToDictionary<StationProfile, StationProfile, string>(st => st, st => _statuses[st], ReferenceEqualityComparer.Instance);
    }

    private void ShowSectionProblems()
    {
        SectionProblems.Clear();
        foreach (StationProblem problem in Problems.Where(p => p.Section == Section && Section != StationSection.Station))
        {
            SectionProblems.Add(problem);
        }
    }

    /// <summary>A station's problems, each in its section: the configuration's check, then what the setup asks, but this computer's printer.</summary>
    private List<StationProblem> ProblemsOf(StationProfile s)
    {
        var problems = new List<StationProblem>();
        IReadOnlyList<SetupGap> gaps = [.. StationSetup.Gaps(Config!, s).Where(g => g.Step == SetupStep.Products)];
        string at = StationStore.Where(Config!, s);
        foreach (ConfigIssue issue in ConfigLoader.ValidateStation(Config!, s))
        {
            string where = issue.Where.StartsWith(at, StringComparison.Ordinal) ? issue.Where[at.Length..].TrimStart('.') : issue.Where;
            bool error = issue.Severity == IssueSeverity.Error;

            // Said by the setup's own words below: a regulated value left empty, and no list or no column for the item number.
            if (!error && (where == "values" || (where == "products.path" && !s.Products.HasList) ||
                (where == "products.columns" && issue.Message.Contains("\"itemNumber\"", StringComparison.Ordinal) && gaps.Count > 0)))
            {
                continue;
            }

            StationSection section = SectionOf(where);
            string shown = where.StartsWith("products.", StringComparison.Ordinal) && section == StationSection.Rules ? where["products.".Length..] : where;
            problems.Add(new StationProblem(section, $"{shown}: {issue.Message}", error, Refused: error));
        }

        foreach (SetupGap gap in gaps)
        {
            problems.Add(new StationProblem(StationSection.List, gap.Message, Blocks: true));
        }

        // One empty value is one problem, however many designs print it.
        foreach (var empty in StationSetup.EmptyRegulatedValues(Config!, s).GroupBy(e => e.Key, StringComparer.Ordinal))
        {
            string[] designs = [.. empty.Select(e => $"\"{e.Template.Name}\"").Distinct(StringComparer.Ordinal)];
            string text = designs.Length == 1
                ? $"\"{s.Name}\" has no {empty.Key}, which the design {designs[0]} prints in its regulated line \"{empty.First().Zone.Id}\"."
                : $"\"{s.Name}\" has no {empty.Key}, which the designs {string.Join(", ", designs[..^1])} and {designs[^1]} print in a regulated line.";
            problems.Add(new StationProblem(StationSection.Labels, text, Blocks: true));
        }

        return problems;
    }

    /// <summary>
    /// The first changed station with an error the configuration would refuse to load, said
    /// with its section; null when there is none. Save refuses it: saved, the station could
    /// not load it, and a shared site would not publish it (D8). A station that only lacks
    /// what its setup asks, such as its list or its packer line, is saved, and said.
    /// </summary>
    private string? UnloadableStation()
    {
        foreach (StationProfile s in Stations.Where(st => _dirty.Contains(st) || !_saved.ContainsKey(st)))
        {
            if (ProblemsOf(s).FirstOrDefault(p => p.Refused) is { } error)
            {
                return $"\"{s.Name}\" has an error the station could not load with, on {error.Section}: {error.Text}";
            }
        }

        return null;
    }

    /// <summary>The section a path in a station's file is edited in.</summary>
    internal static StationSection SectionOf(string where)
    {
        string first = where.Split('.', '[')[0];
        if (first == "products")
        {
            string part = where.Length > "products.".Length ? where["products.".Length..].Split('.', '[')[0] : string.Empty;
            return part is "include" or "includeAny" or "exclude" or "rules" or "cases" or "itemValues" or "itemValuesSheet" ? StationSection.Rules : StationSection.List;
        }

        return first is "template" or "templateCodes" or "values" or "dateLabelLaws" or "packDaysBack" or "packDaysAhead" ? StationSection.Labels : StationSection.Station;
    }

    /// <summary>The sections whose part of the station differs from what was saved: all of them for a station never saved.</summary>
    private HashSet<StationSection> ChangedSections(StationProfile s)
    {
        if (!_saved.TryGetValue(s, out string? saved))
        {
            return [StationSection.Station, StationSection.List, StationSection.Rules, StationSection.Labels];
        }

        string now = Written(s);
        if (now == saved)
        {
            return [];
        }

        JsonObject before = JsonNode.Parse(saved)?.AsObject() ?? [];
        JsonObject after = JsonNode.Parse(now)?.AsObject() ?? [];
        var changed = new HashSet<StationSection>();
        foreach (string key in before.Select(kv => kv.Key).Union(after.Select(kv => kv.Key)))
        {
            if (key == "products")
            {
                JsonObject b = before[key]?.AsObject() ?? [];
                JsonObject a = after[key]?.AsObject() ?? [];
                foreach (string part in b.Select(kv => kv.Key).Union(a.Select(kv => kv.Key)).Where(p => !JsonNode.DeepEquals(b[p], a[p])))
                {
                    changed.Add(SectionOf($"products.{part}"));
                }
            }
            else if (!JsonNode.DeepEquals(before[key], after[key]))
            {
                changed.Add(SectionOf(key));
            }
        }

        return changed;
    }

    /// <summary>What a section holds, in a line, for Station's list of the parts.</summary>
    private string SummaryOf(StationSection section, StationProfile s, int held, int check) => section switch
    {
        StationSection.List => !s.Products.HasList
            ? "No product list yet."
            : $"{(s.Products.Kind == ProductSourceKind.Odbc ? "A database" : s.Products.Path)}: {(ListUnread ? "not read here" : $"{_listRead.Count} products read")}.",
        StationSection.Rules => RulesLine(s),
        StationSection.Review => _listRead.Count == 0
            ? "No products read yet."
            : held + check == 0 ? $"{_listRead.Count} products, none held." : $"{held} held and {check} to check, of {_listRead.Count} products.",
        StationSection.Labels => LabelsLine(s),
        _ => string.Empty,
    };

    private static string RulesLine(StationProfile s)
    {
        var parts = new List<string>();
        int filters = s.Products.Include.Count + s.Products.IncludeAny.Count + s.Products.Exclude.Count;
        if (filters > 0)
        {
            parts.Add(Counted.Of(filters, "filter"));
        }

        if (s.Products.Rules.Count > 0)
        {
            parts.Add(Counted.Of(s.Products.Rules.Count, "rule"));
        }

        if (!string.IsNullOrWhiteSpace(s.Products.ItemValues))
        {
            parts.Add("item values");
        }

        return parts.Count == 0 ? "Every row read as the list gives it." : $"{string.Join(", ", parts)}.";
    }

    private string LabelsLine(StationProfile s)
    {
        string design = Config!.FindTemplate(s.Template)?.Name ?? s.Template;
        int kinds = s.TemplateCodes.Count;
        return kinds == 0 ? $"{design}." : $"{design}, and {Counted.Of(kinds, "kind")} of product with a design of {(kinds == 1 ? "its" : "their")} own.";
    }

    /// <summary>A station's status for the station list: its blocking problems and whether it has unsaved changes.</summary>
    private string StatusOf(StationProfile s, int blocking)
    {
        string problems = blocking == 0 ? string.Empty : Counted.Of(blocking, "problem");
        string changed = _dirty.Contains(s) || !_saved.ContainsKey(s) ? "changed" : string.Empty;
        return string.Join(", ", new[] { problems, changed }.Where(x => x.Length > 0));
    }
}
