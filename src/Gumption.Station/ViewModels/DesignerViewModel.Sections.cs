using System.Collections.ObjectModel;
using System.Globalization;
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

    /// <summary>All that is read of its products: the list, which rows of it, the item values, and which column gives what.</summary>
    List,

    /// <summary>What is done to what is read: the weight rule, the other rules, and their examples.</summary>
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
/// <paramref name="Part"/> is the part of the section it is put right in; Station has none.
/// </summary>
public sealed record StationProblem(StationSection Section, string Text, bool Blocks, bool Refused = false, StationPart? Part = null)
{
    /// <summary>How it is shown: as what stops the station, or as worth a look.</summary>
    public NoticeKind Kind => Blocks ? NoticeKind.Problem : NoticeKind.Caution;

    /// <summary>What a list shows, and so what UI Automation, and a screen reader, names it.</summary>
    public override string ToString() => $"{Section}: {Text}";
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

    /// <summary>Each part of the sections, by the name of its <see cref="StationPart"/>, for the view to bind to.</summary>
    public IReadOnlyDictionary<string, PartEntry> Part { get; } = Enum.GetValues<StationPart>().ToDictionary(p => p.ToString(), p => new PartEntry(p));

    /// <summary>The station whose parts were last opened to what needs a look.</summary>
    private string? _fittedTo;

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
        }
    }

    /// <summary>Raised when a section is opened from a button, rather than from the strip, so the view can show it from its top, where its problems are.</summary>
    public event EventHandler<StationSection>? SectionOpened;

    /// <summary>The section shown, by name, for the view's visibility bindings.</summary>
    public StationSection Section => SelectedSection?.Section ?? StationSection.Station;

    /// <summary>Every problem of the station shown, the blocking first, each in its section.</summary>
    public ObservableCollection<StationProblem> Problems { get; } = [];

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

    /// <summary>Show a section: by its name, its entry, or a part of it or a problem in one, which is then opened.</summary>
    [RelayCommand]
    public void OpenSection(object? which)
    {
        StationSection? section = which switch
        {
            StationSection s => s,
            SectionEntry e => e.Section,
            StationPart part => PartEntry.SectionOf(part),
            StationProblem p => p.Section,
            string name when Enum.TryParse(name, out StationSection s) => s,
            string name when Enum.TryParse(name, out StationPart part) => PartEntry.SectionOf(part),
            _ => null,
        };
        if (section is { } open)
        {
            SelectedSection = Sections[(int)open];
            SectionOpened?.Invoke(this, open);
        }

        StationPart? shown = which switch
        {
            StationPart part => part,
            StationProblem p => p.Part,
            string name when !Enum.TryParse(name, out StationSection _) && Enum.TryParse(name, out StationPart part) => part,

            // A section opened from the bar or from Station opens on what is wrong in it.
            _ when section is { } s => Problems.FirstOrDefault(p => p.Section == s && p.Blocks)?.Part,
            _ => null,
        };
        if (shown is { } it)
        {
            Entry(it).Show();
        }
    }

    private PartEntry Entry(StationPart part) => Part[part.ToString()];

    /// <summary>Show what <paramref name="fix"/> is for, once this has started: the part of its station, or its design.</summary>
    public void OpenAt(LoadFix fix)
    {
        if (fix.Screen == FixScreen.Design)
        {
            SelectedTemplate = Templates.FirstOrDefault(t => t.Id == fix.Id) ?? SelectedTemplate;
            return;
        }

        SelectedStation = Stations.FirstOrDefault(s => s.Id == fix.Id) ?? SelectedStation;
        OpenSection(fix.Part is { } part ? part : fix.Section);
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
        if (Config is null || SelectedStation is not { } s)
        {
            BlockingCount = 0;
            BarSections.Clear();
            foreach (StationEntry entry in Sections.Concat<StationEntry>(Part.Values))
            {
                (entry.Note, entry.NoteKind, entry.Changed, entry.Summary) = (string.Empty, NoticeKind.None, false, string.Empty);
            }

            foreach (PartEntry part in Part.Values)
            {
                part.Problems.Clear();
            }

            return;
        }

        List<StationProblem> problems = ProblemsOf(s);

        // What the list could not read, on this computer: said, but not a fault of the station's,
        // since its list may be on the station's own computer. One still being read is not that yet.
        if (s.Products.HasList && ListUnread && ListSummary.Length > 0 && ListSummary != ReadingList)
        {
            problems.Add(new StationProblem(StationSection.List, ListSummary, Blocks: false, Part: StationPart.ProductList));
        }

        foreach (StationProblem problem in problems.OrderByDescending(p => p.Blocks).ThenBy(p => p.Section))
        {
            Problems.Add(problem);
        }

        BlockingCount = Problems.Count(p => p.Blocks);
        _statuses[s] = StatusOf(s, BlockingCount);

        (_changedSections, _changedParts) = ChangedIn(s);
        ShowParts(s);
        if (_fittedTo != s.Id)
        {
            _fittedTo = s.Id;
            foreach (PartEntry entry in Part.Values)
            {
                entry.Fit();
            }
        }

        ShowSectionNotes(s);
        foreach (StationProfile other in Stations.Where(st => !_statuses.ContainsKey(st)))
        {
            _statuses[other] = StatusOf(other, ProblemsOf(other).Count(p => p.Blocks));
        }

        StationStatuses = Stations.ToDictionary<StationProfile, StationProfile, string>(st => st, st => _statuses[st], ReferenceEqualityComparer.Instance);
    }

    /// <summary>What each section holds and how it stands, and which of them the bar names; after its parts, which it goes by.</summary>
    private void ShowSectionNotes(StationProfile s)
    {
        BarSections.Clear();
        string[] names = [.. s.Products.Rules.Select((r, i) => r.NameAt(i) + ": ")];
        (int held, int check) = Reviewed(s, names);
        foreach (SectionEntry entry in Sections)
        {
            int blocking = Problems.Count(p => p.Section == entry.Section && p.Blocks);
            int notes = Problems.Count(p => p.Section == entry.Section && !p.Blocks);
            if (notes == 0)
            {
                // The item values say for themselves what they lack, and may be folded: said here too, where nothing else is.
                notes = Part.Values.Count(p => p.Section == entry.Section && p.HasToDo);
            }

            (entry.Note, entry.NoteKind) = (entry.Section, blocking, notes) switch
            {
                (_, > 0, _) => (Counted.Of(blocking, "problem"), NoticeKind.Problem),
                (StationSection.Review, _, _) when held > 0 => ($"{held} held", NoticeKind.Caution),
                (StationSection.Review, _, _) when check > 0 => ($"{check} to check", NoticeKind.Caution),
                (_, _, > 0) => ($"{notes} to check", NoticeKind.Caution),
                _ => (string.Empty, NoticeKind.None),
            };
            entry.Changed = _changedSections.Contains(entry.Section);
            entry.Summary = SummaryOf(entry.Section, s, held, check);
            if (blocking > 0)
            {
                BarSections.Add(entry);
            }
        }
    }

    private HashSet<StationSection> _changedSections = [];

    /// <summary>The parts of the station shown that differ from what was saved.</summary>
    private HashSet<StationPart> _changedParts = [];

    /// <summary>What each part holds and how it stands.</summary>
    private void ShowParts(StationProfile s)
    {
        foreach (PartEntry entry in Part.Values)
        {
            StationProblem[] own = [.. Problems.Where(p => p.Part == entry.Part)];
            if (!entry.Problems.SequenceEqual(own))
            {
                entry.Problems.Clear();
                foreach (StationProblem problem in own)
                {
                    entry.Problems.Add(problem);
                }
            }

            int blocking = own.Count(p => p.Blocks);
            (entry.Note, entry.NoteKind) = (blocking, own.Length) switch
            {
                ( > 0, _) => (Counted.Of(blocking, "problem"), NoticeKind.Problem),

                // Only a warning to the configuration, since the file may be on the station's own computer, but nothing here prints without it.
                _ when entry.Part == StationPart.ItemValues && ItemValuesKind == NoticeKind.Problem => ("every product held", NoticeKind.Problem),
                (_, > 0) => ($"{own.Length} to check", NoticeKind.Caution),
                _ when entry.Part == StationPart.AlsoShown && AlikeNote.Length > 0 => ("to check", NoticeKind.Caution),
                _ when entry.Part is StationPart.ItemValues or StationPart.Facts => (entry.Part == StationPart.Facts ? FactsKind : ItemValuesKind) switch
                {
                    NoticeKind.Waiting => ("to finish", NoticeKind.Waiting),
                    NoticeKind.Caution => ("to check", NoticeKind.Caution),
                    _ => (string.Empty, NoticeKind.None),
                },
                _ => (string.Empty, NoticeKind.None),
            };
            entry.Changed = _changedParts.Contains(entry.Part);
            entry.Summary = SummaryOf(entry.Part, s);
        }
    }

    /// <summary>A station's problems, each in its section: the configuration's check, then what the setup asks, but this computer's printer.</summary>
    private List<StationProblem> ProblemsOf(StationProfile s)
    {
        var problems = new List<StationProblem>();
        IReadOnlyList<SetupGap> gaps = [.. StationSetup.Gaps(Config!, s).Where(g => g.Step == SetupStep.Products)];
        string at = StationStore.Where(Config!, s);
        // A file on another computer is not looked for here, where the window would wait for
        // it: the list and the facts say for themselves what came of reading them (D46).
        foreach (ConfigIssue issue in ConfigLoader.ValidateStation(Config!, s, path => ProductSources.IsElsewhere(path) || File.Exists(path)))
        {
            string where = issue.Where.StartsWith(at, StringComparison.Ordinal) ? issue.Where[at.Length..].TrimStart('.') : issue.Where;
            bool error = issue.Severity == IssueSeverity.Error;

            // Said by the setup's own words below: a regulated value left empty, and no list or no column for the item number.
            if (!error && (where == "values" || (where == "products.path" && !s.Products.HasList) ||
                (where == "products.columns" && issue.Message.Contains("\"itemNumber\"", StringComparison.Ordinal) && gaps.Count > 0)))
            {
                continue;
            }

            StationPart? part = PartOf(where, s);
            StationSection section = part is { } p ? PartEntry.SectionOf(p) : StationSection.Station;
            string shown = where.StartsWith("products.", StringComparison.Ordinal) && part is not (StationPart.ProductList or StationPart.Columns) ? where["products.".Length..] : where;
            problems.Add(new StationProblem(section, $"{shown}: {issue.Message}", error, Refused: error, part));
        }

        foreach (SetupGap gap in gaps)
        {
            problems.Add(new StationProblem(StationSection.List, gap.Message, Blocks: true, Part: s.Products.HasList ? StationPart.Columns : StationPart.ProductList));
        }

        // One empty value is one problem, however many designs print it.
        foreach (var empty in StationSetup.EmptyRegulatedValues(Config!, s).GroupBy(e => e.Key, StringComparer.Ordinal))
        {
            string[] designs = [.. empty.Select(e => $"\"{e.Template.Name}\"").Distinct(StringComparer.Ordinal)];
            string text = designs.Length == 1
                ? $"\"{s.Name}\" has no {empty.Key}, which the design {designs[0]} prints in its regulated line \"{empty.First().Zone.Id}\"."
                : $"\"{s.Name}\" has no {empty.Key}, which the designs {string.Join(", ", designs[..^1])} and {designs[^1]} print in a regulated line.";
            problems.Add(new StationProblem(StationSection.Labels, text, Blocks: true, Part: StationPart.Statements));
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

    /// <summary>
    /// The part a path in a station's file is edited in; null for what only Station has, or
    /// nothing on Stations edits. A rule is Weight's where it is <paramref name="s"/>'s weight rule.
    /// </summary>
    internal static StationPart? PartOf(string where, StationProfile? s = null)
    {
        string first = where.Split('.', '[')[0];
        if (first == "products")
        {
            string within = where.Length > "products.".Length ? where["products.".Length..] : string.Empty;
            return within.Split('.', '[')[0] switch
            {
                "include" or "includeAny" or "exclude" => StationPart.RowsRead,
                "facts" => StationPart.Facts,
                "itemValues" or "itemValuesSheet" => StationPart.ItemValues,
                "itemValuesColumns" or "columns" or "approved" => StationPart.Columns,
                "alsoShow" => StationPart.AlsoShown,
                "offline" => StationPart.Ages,
                "rules" => IsWeightRule(within, s) ? StationPart.Weight : StationPart.Rules,
                "cases" => StationPart.Examples,
                _ => StationPart.ProductList,
            };
        }

        return first switch
        {
            "values" => StationPart.Statements,
            "dateLabelLaws" => StationPart.DateLaws,
            "packDaysBack" or "packDaysAhead" => StationPart.PackDates,
            "template" or "templateCodes" => StationPart.Designs,
            _ => null,
        };
    }

    /// <summary>Whether a path such as <c>rules[1].units</c> is in the rule that reads the weight.</summary>
    private static bool IsWeightRule(string path, StationProfile? s)
    {
        int open = path.IndexOf('[', StringComparison.Ordinal);
        int close = path.IndexOf(']', StringComparison.Ordinal);
        return open >= 0 && close > open
            && int.TryParse(path[(open + 1)..close], NumberStyles.None, CultureInfo.InvariantCulture, out int index)
            && s?.Products.Rules.ElementAtOrDefault(index) is { } rule
            && ReferenceEquals(rule, s.Products.Rules.FirstOrDefault(r => r.Step == RuleStep.Quantity));
    }

    /// <summary>The sections, and their parts, that differ from what was saved: all of them for a station never saved.</summary>
    private (HashSet<StationSection> Sections, HashSet<StationPart> Parts) ChangedIn(StationProfile s)
    {
        if (!_saved.TryGetValue(s, out string? saved))
        {
            return ([StationSection.Station, StationSection.List, StationSection.Rules, StationSection.Labels], []);
        }

        return Differences(saved, Written(s));
    }

    /// <summary>The sections, and their parts, in which one station's file differs from another's.</summary>
    private static (HashSet<StationSection> Sections, HashSet<StationPart> Parts) Differences(string saved, string now)
    {
        if (now == saved)
        {
            return ([], []);
        }

        JsonObject before = JsonNode.Parse(saved)?.AsObject() ?? [];
        JsonObject after = JsonNode.Parse(now)?.AsObject() ?? [];
        var paths = new HashSet<string>(Differ(before, after).Where(k => k != "products"), StringComparer.Ordinal);
        JsonObject b = before["products"]?.AsObject() ?? [];
        JsonObject a = after["products"]?.AsObject() ?? [];
        paths.UnionWith(Differ(b, a).Where(k => k != "rules").Select(k => $"products.{k}"));

        // One list in the file, two parts here: the rule that reads the weight, and the rest.
        var parts = new HashSet<StationPart>(paths.Select(p => PartOf(p)).OfType<StationPart>());
        (int place, string weight, string others) = RulesOf(b);
        (int placeNow, string weightNow, string othersNow) = RulesOf(a);
        if (weight != weightNow)
        {
            parts.Add(StationPart.Weight);
        }

        // The order is the rules' own: moving the one that reads the weight changes it.
        if (others != othersNow || (place != placeNow && place >= 0 && placeNow >= 0))
        {
            parts.Add(StationPart.Rules);
        }

        var sections = new HashSet<StationSection>(parts.Select(PartEntry.SectionOf));
        if (paths.Any(p => PartOf(p) is null))
        {
            sections.Add(StationSection.Station);
        }

        return (sections, parts);
    }

    private static IEnumerable<string> Differ(JsonObject before, JsonObject after) =>
        before.Select(kv => kv.Key).Union(after.Select(kv => kv.Key)).Where(k => !JsonNode.DeepEquals(before[k], after[k]));

    /// <summary>The rule that reads the weight, with its place among the rules (-1 for none), and the others in their order.</summary>
    private static (int Place, string Weight, string Others) RulesOf(JsonObject products)
    {
        JsonNode?[] rules = [.. products["rules"]?.AsArray() ?? []];
        int place = Array.FindIndex(rules, r => string.Equals((string?)r?["step"], nameof(RuleStep.Quantity), StringComparison.OrdinalIgnoreCase));
        return (place, place < 0 ? string.Empty : rules[place]!.ToJsonString(), string.Join('\n', rules.Where((_, i) => i != place).Select(r => r?.ToJsonString())));
    }

    /// <summary>What a section holds, in a line, for Station's list of the parts.</summary>
    private string SummaryOf(StationSection section, StationProfile s, int held, int check) => section switch
    {
        StationSection.List => ListLine(s),
        StationSection.Rules => s.Products.Rules.Count == 0 ? "None: each value as the list and the item values give it." : $"{Counted.Of(s.Products.Rules.Count, "rule")}.",
        StationSection.Review => _listRead.Count == 0
            ? "No products read yet."
            : held + check == 0 ? $"{Counted.Of(_listRead.Count, "product")}, none held." : $"{held} held and {check} to check, of {_listRead.Count} products.",
        StationSection.Labels => LabelsLine(s),
        _ => string.Empty,
    };

    /// <summary>What a part holds, in a line, for the line it is folded to.</summary>
    private string SummaryOf(StationPart part, StationProfile s) => part switch
    {
        StationPart.ProductList => $"{Source(s)}.",
        StationPart.RowsRead => RowsRead,
        StationPart.Facts => FactsLine(),
        StationPart.ItemValues => ItemValuesLine(s),
        StationPart.Columns => ColumnsLine(s),
        StationPart.AlsoShown => AlsoShownLine(s),
        StationPart.Ages => AgesLine(s.Products.Offline),
        StationPart.Weight => WeightRule is { } rule
            ? $"Read from the end of {rule.From}, in {string.Join(" or ", rule.Units.DefaultIfEmpty("no unit yet"))}."
            : "A weight column.",
        StationPart.Rules => s.Products.Rules.Count == 0
            ? "None."
            : $"{Counted.Of(s.Products.Rules.Count, "rule")}: {string.Join(", ", s.Products.Rules.Take(4).Select((r, i) => r.NameAt(i)))}{(s.Products.Rules.Count > 4 ? " and more" : string.Empty)}.",
        StationPart.Examples => s.Products.Cases.Count == 0 ? "None." : $"{Counted.Of(s.Products.Cases.Count, "example")}.",
        StationPart.Statements => s.Values.Values.FirstOrDefault(v => v.Length > 0) ?? "Nothing yet.",
        StationPart.DateLaws => s.DateLabelLaws switch
        {
            null => "Not chosen yet.",
            { Count: 0 } => "None of these states.",
            { } named => $"{string.Join(", ", named.Select(id => DateLaws.FirstOrDefault(l => l.Id == id)?.Name ?? id))}.",
        },
        StationPart.PackDates => (s.PackDaysBack, s.PackDaysAhead) switch
        {
            (0, 0) => "Today only.",
            (int back, 0) => $"Today, or up to {Counted.Of(back, "day")} back.",
            (0, int ahead) => $"Today, or up to {Counted.Of(ahead, "day")} ahead.",
            (int back, int ahead) => $"Today, up to {Counted.Of(back, "day")} back, or up to {Counted.Of(ahead, "day")} ahead.",
        },
        _ => LabelsLine(s),
    };

    private string Source(StationProfile s) => !s.Products.HasList
        ? "No product list yet"
        : $"{(s.Products.Kind == ProductSourceKind.Odbc ? "A database" : s.Products.Path)}: {(ListSummary == ReadingList ? "being read" : ListUnread ? "not read here" : $"{Counted.Of(_listRead.Count, "product")} read")}";

    private string ListLine(StationProfile s)
    {
        int filters = s.Products.Include.Count + s.Products.IncludeAny.Count + s.Products.Exclude.Count;
        return string.Join(", ", new[] { Source(s), filters > 0 ? Counted.Of(filters, "filter") : string.Empty, HasFacts ? "product facts" : string.Empty, HasItemValues ? "item values" : string.Empty }.Where(p => p.Length > 0)) + ".";
    }

    private string ItemValuesLine(StationProfile s)
    {
        if (string.IsNullOrWhiteSpace(s.Products.ItemValues) || _itemValues is not { } table)
        {
            return "None.";
        }

        string gives = (table.Hold is not null, ItemValuesKind) switch
        {
            (true, NoticeKind.Waiting) => "what to read of it is to be chosen",
            (true, _) => "not read",
            _ => $"values for {Counted.Of(table.Count, "item")}",
        };
        return $"{s.Products.ItemValues}: {gives}{(_missing > 0 ? $", and {Counted.Of(_missing, "product")} not in it" : string.Empty)}.";
    }

    private string ColumnsLine(StationProfile s)
    {
        int list = s.Products.Columns.Count(c => !string.IsNullOrWhiteSpace(c.Value));
        int values = s.Products.ItemValuesColumns.Count(c => !string.IsNullOrWhiteSpace(c.Value));
        string chosen = list == 0 ? "Each field from the list's column of its own name" : $"{Counted.Of(list, "column")} of the list chosen, the rest by their own names";
        return values == 0 ? $"{chosen}." : $"{chosen}; {values} of the item values.";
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
