using System.Text.RegularExpressions;
using Gumption.Configuration;
using Gumption.Fields;

namespace Gumption.Data;

/// <summary>
/// Whether somebody approved what a station reads of a product, by the row it was read from:
/// the product list's, the facts table's or the item values' (D81). An approval is of the row
/// it is in, so each row answers for its own words and for no other's.
/// </summary>
public sealed class ProductApprovals
{
    /// <summary>The field that says whether a row is approved. A station that maps it asks for approval.</summary>
    public const string Field = "approval";

    /// <summary>The field that says why a row is not, or what it waits for.</summary>
    public const string NoteField = "approvalNote";

    /// <summary>
    /// The fields that are statements wherever they are read from. The panel a design draws is
    /// one too, by whatever name the design reads it.
    /// </summary>
    public static readonly IReadOnlySet<string> Statements =
        new HashSet<string>(["ingredients", "allergens", "warnings", IngredientList.NotNeededField], StringComparer.OrdinalIgnoreCase);

    private const string FactsPrefix = "facts.";

    private readonly Reader _reader;
    private readonly IReadOnlyDictionary<string, string> _fields;
    private readonly IReadOnlyDictionary<string, string>? _given;
    private readonly Dictionary<string, Rows> _rows;
    private readonly Dictionary<string, Rows> _turnsOn;
    private readonly string? _list;
    private readonly string? _facts;
    private readonly string? _values;

    private ProductApprovals(
        Reader reader,
        IReadOnlyDictionary<string, string> fields,
        IReadOnlyDictionary<string, string>? given,
        Dictionary<string, Rows> rows,
        Dictionary<string, Rows> turnsOn,
        (string? List, string? Facts, string? Values) why)
    {
        _reader = reader;
        _fields = fields;
        _given = given;
        _rows = rows;
        _turnsOn = turnsOn;
        (_list, _facts, _values) = why;
    }

    /// <summary>The rows a product's words may be read from. The item values' stand apart, since what they give replaces the rest.</summary>
    [Flags]
    private enum Rows
    {
        None = 0,
        List = 1,
        Facts = 2,
    }

    /// <summary>
    /// Why nobody has approved <paramref name="field"/> as this product has it; null where
    /// somebody has, or where it is not for approving, such as the register's price.
    /// </summary>
    /// <param name="statement">It is a statement whatever its name, as the panel a design draws is.</param>
    public string? Why(string field, bool statement = false)
    {
        Rows turnsOn = _turnsOn.GetValueOrDefault(field);
        if (!statement && !IsStatement(field))
        {
            return WrongWith(turnsOn | (_reader.IsTaken(field) ? Rows.Facts : Rows.None));
        }

        if (_given?.ContainsKey(field) == true)
        {
            return _values;
        }

        Rows rows = RowsOf(field, _rows, _fields);
        if (_fields.TryGetValue(field, out string? words) && words.Trim().Length > 0)
        {
            return WrongWith(turnsOn | rows);
        }

        // Blank. That there is nothing to say is for approving too, by any one of the rows that
        // could have said it. That no ingredient list is needed is not: blank claims nothing.
        if (WrongWith(turnsOn) is { } turned)
        {
            return turned;
        }

        bool approved = Name(field).Equals(IngredientList.NotNeededField, StringComparison.OrdinalIgnoreCase)
            || (rows.HasFlag(Rows.Facts) && _facts is null)
            || (rows.HasFlag(Rows.List) && _list is null)
            || (_given is not null && _values is null && _reader.ValuesGive(field));
        return approved ? null : WrongWith(rows);
    }

    /// <summary>Whether a station asks for approval: it says which column of its list, its facts or its item values gives it.</summary>
    public static bool AreAsked(ProductSourceSpec spec) => Columns(spec.Columns, Field).Length > 0 || Columns(spec.ItemValuesColumns, Field).Length > 0;

    /// <summary>
    /// What a row's approval must match, as a station runs it: the whole of it, whatever its
    /// case. Matched anywhere in it, as a filter is, "approved" would take "not approved".
    /// </summary>
    internal static string Whole(string approved) => $@"(?is)\A(?:{approved})\z";

    /// <summary>The first thing wrong with any of these rows, or null where all are approved.</summary>
    private string? WrongWith(Rows rows) => (rows.HasFlag(Rows.Facts) ? _facts : null) ?? (rows.HasFlag(Rows.List) ? _list : null);

    private static Rows RowsOf(string field, Dictionary<string, Rows> known, IReadOnlyDictionary<string, string> list) =>
        known.TryGetValue(field, out Rows rows) ? rows : IsFact(field) ? Rows.Facts : list.ContainsKey(field) ? Rows.List : Rows.None;

    private static bool IsFact(string column) => column.StartsWith(FactsPrefix, StringComparison.OrdinalIgnoreCase);

    private static string Name(string field) => IsFact(field) ? field[FactsPrefix.Length..] : field;

    private static bool IsStatement(string field) => Statements.Contains(Name(field));

    private static string[] Columns(Dictionary<string, string> map, string field) =>
        map.TryGetValue(field, out string? chain) ? Split(chain) : [];

    private static string[] Split(string chain) => chain.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    /// <summary>A station's way of asking, worked out once for each read of its products.</summary>
    internal sealed class Reader
    {
        private readonly ProductSourceSpec _spec;
        private readonly ItemValueTable? _values;
        private readonly Regex _approved;
        private readonly HashSet<string> _taken;

        private Reader(ProductSourceSpec spec, ItemValueTable? values)
        {
            _spec = spec;
            _values = values;
            _approved = SitePattern.Create(Whole(spec.Approved));
            _taken = new(spec.Columns.Where(c => Split(c.Value).Any(IsFact)).Select(c => c.Key), StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>The reader for a station that asks, or null.</summary>
        public static Reader? For(ProductSourceSpec spec, ItemValueTable? values) => AreAsked(spec) ? new Reader(spec, values) : null;

        /// <summary>Whether the station takes a field from the facts table, whatever another column or the item values may give in its place.</summary>
        public bool IsTaken(string field) => IsFact(field) || _taken.Contains(field);

        public bool ValuesGive(string field) => _values?.Gives(field) == true;

        /// <param name="raw">The product as its rows give it, before the columns are mapped.</param>
        /// <param name="mapped">The column that supplied each mapped field that has a value.</param>
        /// <param name="fields">The product as it prints.</param>
        public ProductApprovals Of(
            string code,
            IReadOnlyDictionary<string, string> raw,
            FactsMatch? facts,
            IReadOnlyDictionary<string, string> mapped,
            RuleOutcome outcome,
            IReadOnlyDictionary<string, string> fields)
        {
            var rows = new Dictionary<string, Rows>(StringComparer.OrdinalIgnoreCase);
            var turnsOn = new Dictionary<string, Rows>(StringComparer.OrdinalIgnoreCase);
            var blank = new HashSet<string>(_spec.Columns.Keys.Where(f => !mapped.ContainsKey(f)), StringComparer.OrdinalIgnoreCase);
            foreach ((string field, string chain) in _spec.Columns)
            {
                string[] from = mapped.TryGetValue(field, out string? used) ? [used] : Split(chain);
                rows[field] = from.Aggregate(Rows.None, (r, column) => r | (IsFact(column) ? Rows.Facts : Rows.List));
            }

            foreach (ItemRule rule in _spec.Rules)
            {
                foreach (string field in ItemRuleSet.Writes(rule))
                {
                    // One it only tidies is still of the row it was read from.
                    bool tidies = field.Equals(rule.From, StringComparison.OrdinalIgnoreCase);

                    // What it writes turns on each fact and statement it reads, whether or not it wrote.
                    turnsOn[field] = (tidies ? rule.Where.Keys : rule.Where.Keys.Append(rule.From))
                        .Aggregate(turnsOn.GetValueOrDefault(field), (r, read) => r | Asked(read));

                    // And the words it wrote are of the row it read them from, and of those they changed: another
                    // rule's among them, since which of two wrote last is not known.
                    if (!tidies && outcome.Written.ContainsKey(field))
                    {
                        rows[field] = (blank.Remove(field) ? Rows.None : RowsOf(field, rows, raw)) | RowsOf(rule.From, rows, raw);
                    }
                }
            }

            IReadOnlyDictionary<string, string>? given = _values?.For(code);
            return new ProductApprovals(this, fields, given, rows, turnsOn, (
                Why("its row in the product list is", OfList(Field), OfList(NoteField), raw, raw.ContainsKey),
                WhyFacts(facts),
                given is null ? null : WhyValues(given)));

            // The rows a field is asked about. A blank one could be of several, and the facts' comes first.
            Rows Asked(string field)
            {
                Rows asked = turnsOn.GetValueOrDefault(field);
                if (!IsStatement(field))
                {
                    return asked | (IsTaken(field) ? Rows.Facts : Rows.None);
                }

                Rows words = RowsOf(field, rows, raw);
                return asked | (words.HasFlag(Rows.Facts) ? Rows.Facts : words);
            }
        }

        private string[] OfList(string field) => [.. Columns(_spec.Columns, field).Where(c => !IsFact(c))];

        private string[] OfFacts(string field) => [.. Columns(_spec.Columns, field).Where(IsFact).Select(Name)];

        private string? WhyFacts(FactsMatch? facts) =>
            facts?.Product is { } product
                ? Why("its facts are", OfFacts(Field), OfFacts(NoteField), facts.Columns, facts.Columns.ContainsKey, product)
                : $"it has no facts to approve{(facts?.Notes is [.., var gap] ? $" ({gap})" : string.Empty)}";

        // Their fields are read already, each by its own name, so only what the file calls the approval is wanted.
        private string? WhyValues(IReadOnlyDictionary<string, string> given) =>
            Why("its row in the item values is", _spec.ItemValuesColumns.Count > 0 ? Columns(_spec.ItemValuesColumns, Field) : [Field],
                given.GetValueOrDefault(Field) ?? string.Empty, given.GetValueOrDefault(NoteField), ValuesGive(Field));

        private string? Why(string row, string[] columns, string[] notes, IReadOnlyDictionary<string, string> values, Func<string, bool> has, string? product = null)
        {
            string Value(string[] from) => from.Select(c => values.GetValueOrDefault(c)?.Trim()).FirstOrDefault(v => !string.IsNullOrEmpty(v)) ?? string.Empty;

            return Why(row, columns, Value(columns), Value(notes), columns.Any(has), product);
        }

        /// <summary>Why a row is not approved, or null where it is.</summary>
        /// <param name="columns">What its approval is read from, and <paramref name="has"/> whether the file has any of them.</param>
        private string? Why(string row, string[] columns, string said, string? note, bool has, string? product = null)
        {
            bool unread = said.Contains(TextEncodings.Unreadable);
            if (said.Length > 0 && !unread && SitePattern.IsMatch(_approved, said, "the approved setting"))
            {
                return null;
            }

            string named = string.Join(" or ", columns.Select(c => $"\"{c}\""));
            string why = columns.Length == 0 ? "no column there is mapped to approval"
                : unread ? $"{named} cannot be read"
                : said.Length > 0 ? $"{named} is \"{said}\""
                : has ? $"{named} is blank"
                : $"there is no column {named}";
            string more = string.Join(": ", new[] { product, note }.Where(t => !string.IsNullOrEmpty(t)));
            return $"{row} not approved: {why}{(more.Length > 0 ? $" ({more})" : string.Empty)}";
        }
    }
}
