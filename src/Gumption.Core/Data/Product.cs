using System.Globalization;
using Gumption.Configuration;
using Gumption.Fields;

namespace Gumption.Data;

/// <summary>One product at one site, as the label sees it: a bag of named fields.</summary>
public sealed class Product
{
    internal Product(
        string code,
        Dictionary<string, string> fields,
        Dictionary<string, string> sources,
        List<string> notes,
        IReadOnlyList<string>? holds = null,
        IReadOnlyDictionary<string, string>? before = null,
        IReadOnlyList<RuleChange>? changes = null,
        string? ingredientsGoIn = null,
        IReadOnlyList<string>? alsoShow = null)
    {
        Code = code;
        Fields = fields;
        Sources = sources;
        Notes = notes;
        Holds = holds ?? [];
        Before = before ?? new Dictionary<string, string>();
        Changes = changes ?? [];
        IngredientsGoIn = ingredientsGoIn ?? "give them in the product list or the item values";
        Also = ShownFields.Of(this, alsoShow ?? []);
    }

    /// <summary>The item number: the till system's code for the product.</summary>
    public string Code { get; }

    public string Name => Get("name");

    /// <summary>How much of it there is, such as <c>14 oz</c>; empty when that is not known.</summary>
    public string Size => ProductSize.Of(this);

    /// <summary>What else its station has every list show of it, such as <c>Red, Acme</c> (D75); empty when that is nothing.</summary>
    public string Also { get; }

    /// <summary>All that tells it from another of its name on the screen: its size, and what else is shown.</summary>
    public string Detail => Size.Length > 0 && Also.Length > 0 ? $"{Size}, {Also}" : Size + Also;

    /// <summary>What to call it where another of its name may be meant: its name, and its detail if the name does not say it (D74).</summary>
    public string NameInFull => ProductSize.After(Name, Detail);

    public string Price => Get("price");

    /// <summary>The product's own template code, mapped per station to a design. A default only.</summary>
    public string TemplateCode => Get("template");

    public IReadOnlyDictionary<string, string> Fields { get; private set; }

    /// <summary>For mapped fields: which column supplied the value, e.g. <c>facts.ingredients</c>.</summary>
    public IReadOnlyDictionary<string, string> Sources { get; }

    /// <summary>Data problems found while assembling this product, for the preflight report.</summary>
    public IReadOnlyList<string> Notes { get; }

    /// <summary>
    /// Reasons this product must not print at all, whatever the design, e.g. its facts
    /// come from an offline copy older than the site allows. Empty for a product that may print.
    /// </summary>
    public IReadOnlyList<string> Holds { get; private set; }

    /// <summary>
    /// Which of its statements and facts somebody has approved; null at a station that does not
    /// ask. It refuses a label that prints one nobody has (<see cref="Gumption.Fields.Approval"/>).
    /// </summary>
    public ProductApprovals? Approvals { get; internal init; }

    /// <summary>Why this product has no row of the facts table; null where it has one, or its station has no such table.</summary>
    public string? NoFacts { get; internal init; }

    /// <summary>What Larder's file says of it, at a station that reads one (D84): what a label says is then worked out for each label. Null at any other.</summary>
    public LarderItem? Larder { get; internal set; }

    /// <summary>What Larder's file has this label say: of a product as <see cref="Gumption.Fields.LarderLabel"/> makes it for one, and null of any other.</summary>
    public Gumption.Fields.LarderLabel? OfLarder { get; private set; }

    /// <summary>Where this product's ingredients would be recorded, for what refuses a label that lacks them (<see cref="Gumption.Fields.IngredientList"/>).</summary>
    public string IngredientsGoIn { get; }

    /// <summary>Each field the station's rules or item values changed, and its value as the list gave it (D17).</summary>
    public IReadOnlyDictionary<string, string> Before { get; }

    /// <summary>Each value the station's rules changed, in the order they ran (D17).</summary>
    public IReadOnlyList<RuleChange> Changes { get; }

    public string Get(string field) => Fields.TryGetValue(field, out string? v) ? v : string.Empty;

    /// <summary>The product as one label has it: with Larder's words in place of its own, and what stops them.</summary>
    internal Product With(Gumption.Fields.LarderLabel label, IReadOnlyDictionary<string, string> fields, IReadOnlyList<string> holds)
    {
        var copy = (Product)MemberwiseClone();
        copy.OfLarder = label;
        copy.Fields = fields;
        copy.Holds = [.. Holds, .. holds];
        return copy;
    }

    /// <summary>The product with one of its recipes taken, for checking each of several.</summary>
    internal Product OfRecipe(int version)
    {
        var copy = (Product)MemberwiseClone();
        copy.Larder = Larder! with { Recipe = version };
        return copy;
    }

    /// <summary>A product from field values alone -- for previews and tests, not for printing real stock.</summary>
    public static Product FromFields(string code, IReadOnlyDictionary<string, string> fields)
    {
        var copy = new Dictionary<string, string>(fields, StringComparer.OrdinalIgnoreCase) { ["itemNumber"] = code };
        return new Product(code, copy, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase), []);
    }

    public override string ToString() => $"{Code} {NameInFull}";
}

/// <param name="Products">The station's products.</param>
/// <param name="Problems">What went wrong while loading, for the preflight report.</param>
/// <param name="Facts">The facts as read, from their source or from the offline copy. Null when there is no facts source.</param>
/// <param name="Items">The items as read, from their source or from the offline copy.</param>
public sealed record ProductLoadResult(IReadOnlyList<Product> Products, IReadOnlyList<string> Problems, FactsLoad? Facts = null, ItemsLoad? Items = null)
{
    /// <summary>When the facts came from the offline copy: when it was last confirmed current. Null when the facts source was read, or there is none.</summary>
    public DateTimeOffset? FactsCopyConfirmed => Facts?.CopyConfirmed;
}

/// <summary>
/// Builds a station's products from an item source and, optionally, a facts source.
/// It depends on neither kind of source's insides: a CSV file, a register's database
/// and a facts service are all adapters behind <see cref="IItemSource"/> and
/// <see cref="IFactsSource"/>.
/// </summary>
public static class ProductLoader
{
    /// <summary>Grams per avoirdupois ounce, exactly (NIST).</summary>
    public const double GramsPerOunce = 28.349523125;

    /// <summary>The station's products, from the sources its configuration names.</summary>
    public static ProductLoadResult Load(LabelConfig config, StationProfile station) =>
        Load(station.Products, ProductSources.Items(config, station.Products), ProductSources.Facts(config, station.Products), ProductSources.ItemValues(config, station.Products));

    /// <summary>
    /// The products from these sources, with <paramref name="spec"/>'s column map and
    /// filters. The spec's own paths, and how its facts are read, are the sources' business
    /// and not read here; whether they are approved is asked here, so that facts read from an
    /// offline copy made before the station asked are asked about too.
    /// </summary>
    public static ProductLoadResult Load(ProductSourceSpec spec, IItemSource itemSource, IFactsSource? factsSource, ItemValueTable? values = null) =>
        Load(spec, ItemsLoad.Read(itemSource.Load()), factsSource, values);

    /// <summary>The products from items already read, from their source or a station's offline copy (<see cref="OfflineItemSource"/>).</summary>
    /// <remarks>
    /// After the columns are mapped, the spec's rules run on each product's fields, then the
    /// item values give what they give (D17). A rule that could not give its value holds the
    /// product, unless the item values give that value; a weight the item values give that
    /// differs from one a rule found holds it too, until the two agree.
    /// </remarks>
    public static ProductLoadResult Load(ProductSourceSpec spec, ItemsLoad itemsLoad, IFactsSource? factsSource, ItemValueTable? values = null)
    {
        var problems = new List<string>(itemsLoad.Problems);
        ItemList items = itemsLoad.Items;
        problems.AddRange(ColumnFaults(items, spec));

        FactsLoad? load = factsSource?.Load();
        FactsCopy? facts = load?.Copy;
        if (load is not null)
        {
            problems.AddRange(load.Problems);
        }

        IReadOnlyList<string> holds = [.. new[] { itemsLoad.Hold, load?.Hold, values?.Hold }.OfType<string>()];

        string codeColumns = spec.Columns.TryGetValue("itemNumber", out string? c) ? c : "itemNumber";

        // Matched by exact header, unlike every other column: an item list can have
        // "Product" holding the product's *name* beside "product"
        // holding the facts key. A case-insensitive match confuses the two.
        int keyColumn = facts?.ItemKeyColumn is { } k ? items.ExactColumn(k) : -1;

        var products = new List<Product>(items.Rows.Count);
        string[] alsoShow = ShownFields.Always(spec);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var selection = new RowSelection(spec);
        ItemRuleSet rules = ItemRuleSet.Compile(spec.Rules);
        var approvals = ProductApprovals.Reader.For(spec, values);
        if (values is not null)
        {
            problems.AddRange(values.Problems);
            if (facts is { IsLarder: true } && Gumption.Fields.LarderLabel.Gives.Where(values.Gives).ToArray() is { Length: > 0 } twice)
            {
                problems.Add($"item values: {string.Join(", ", twice)} {(twice.Length == 1 ? "is" : "are")} not used at this station, whose labels say what Larder's file has");
            }
        }

        IReadOnlyDictionary<string, string> misnumbered = Misnumbered(items, codeColumns, values);
        var leftOut = new Dictionary<RowReading, int>();
        foreach (string[] row in items.Rows)
        {
            RowReading reading = selection.Of(items, row);
            if (reading != RowReading.Read)
            {
                leftOut[reading] = leftOut.GetValueOrDefault(reading) + 1;
                continue;
            }

            var raw = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string header in items.Header)
            {
                raw.TryAdd(header, items.Get(row, header).Trim());
            }

            string code = FirstNonEmpty(raw, codeColumns, out _);
            if (code.Length == 0)
            {
                problems.Add($"{items.Source}: a row has no item number and was skipped ({Describe(raw)})");
                continue;
            }

            if (code.Contains(TextEncodings.Unreadable))
            {
                problems.Add($"{items.Source}: a row's item number cannot be read, and the row was skipped ({Describe(raw)})");
                continue;
            }

            if (!seen.Add(code))
            {
                problems.Add($"{items.Source}: item number {code} appears more than once; only the first row is used");
                continue;
            }

            var notes = new List<string>();
            string? ingredientsGoIn = null;
            FactsMatch? match = null;
            LarderItem? larder = facts is { IsLarder: true } ? new LarderItem(facts.Larder, code) : null;
            if (facts is not null && larder is null)
            {
                string? keyed = keyColumn >= 0 ? (keyColumn < row.Length ? row[keyColumn].Trim() : string.Empty) : null;
                match = facts.Find(code, keyed);
                notes.AddRange(match.Notes);
                if (IngredientsAreFacts(spec))
                {
                    ingredientsGoIn = match.Product is { } linked
                        ? $"its facts, {linked}, have none, so give them there or in the item values"
                        : Unlinked(spec.Facts?.Site, keyColumn >= 0 ? facts.ItemKeyColumn : null);
                }

                if (match.Product is { } product)
                {
                    foreach ((string column, string value) in match.Columns)
                    {
                        raw[$"facts.{column}"] = value;
                    }

                    raw["facts.key"] = product;
                }
            }

            var fields = new Dictionary<string, string>(raw, StringComparer.OrdinalIgnoreCase);
            var sources = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach ((string field, string chain) in spec.Columns)
            {
                fields[field] = FirstNonEmpty(raw, chain, out string? used);
                if (used is not null)
                {
                    sources[field] = used;
                }
            }

            fields["itemNumber"] = code;
            Dictionary<string, string>? mapped = approvals is null ? null : new(sources, StringComparer.OrdinalIgnoreCase);
            RuleOutcome outcome = rules.Apply(fields, sources);
            notes.AddRange(outcome.Notes);
            List<string> own = Given(code, values, fields, sources, outcome);
            if (misnumbered.TryGetValue(code, out string? meant))
            {
                own.Add($"the item values have item {meant} and not {code}, the same number but for the zeros it begins with, so whether they are for this product is not known: write it there as the list does, in a cell formatted as Text if it is a workbook");
            }

            fields["itemNumber"] = code;
            AddComputed(fields);

            products.Add(new Product(code, fields, sources, notes, own.Count == 0 ? holds : [.. holds, .. own], outcome.Before, outcome.Changes, ingredientsGoIn, alsoShow)
            {
                Approvals = approvals?.Of(code, raw, match, mapped!, outcome, fields),
                NoFacts = larder is not null ? larder.NoProduct : match is { Product: null } ? match.Notes[^1] : null,
                Larder = larder,
            });
        }

        foreach ((RowReading reading, string filter) in new[] { (RowReading.NotIncluded, "include"), (RowReading.MatchesNoneOfAny, "includeAny"), (RowReading.Excluded, "exclude") })
        {
            if (leftOut.TryGetValue(reading, out int rows))
            {
                problems.Add($"{items.Source}: {Counted.Of(rows, "row")} left out by the {filter} filter");
            }
        }

        foreach (string field in products.Count == 0 ? [] : alsoShow.Where(f => !products.Any(p => p.Fields.ContainsKey(f))))
        {
            problems.Add($"{items.Source}: there is no column \"{field}\", which the station's list is to show with each product");
        }

        if (LookAlikes(products) is { } alike)
        {
            problems.Add($"{items.Source}: {alike}");
        }

        return new ProductLoadResult(products, problems, load, itemsLoad);
    }

    /// <summary>
    /// The products a list on the screen shows just as it does another, which staff can tell
    /// apart by no more than an item number and a price (D74); null when there are none.
    /// </summary>
    private static string? LookAlikes(IEnumerable<Product> products)
    {
        const int mostNamed = 3, mostNumbers = 4;
        IReadOnlyList<Product[]> alike = Alike(products);
        if (alike.Count == 0)
        {
            return null;
        }

        IEnumerable<string> named = alike.Take(mostNamed).Select(g =>
            $"\"{g[0].NameInFull}\" ({string.Join(", ", g.Take(mostNumbers).Select(p => p.Code))}{(g.Length > mostNumbers ? $" and {g.Length - mostNumbers} more" : string.Empty)})");
        return $"{alike.Sum(g => g.Length)} products look the same in the list as another, so staff can tell them apart only by item number and price: {string.Join("; ", named)}" +
            (alike.Count > mostNamed ? $"; and {alike.Count - mostNamed} more names" : string.Empty) +
            ". Give each a name of its own, or its weight or count, or have the list show what tells them apart";
    }

    /// <summary>The products whose name, size and whatever else the list shows are another's, each set of them together.</summary>
    public static IReadOnlyList<Product[]> Alike(IEnumerable<Product> products) =>
        [.. products.Where(p => p.Name.Length > 0).GroupBy(p => p.NameInFull, StringComparer.OrdinalIgnoreCase).Select(g => g.ToArray()).Where(g => g.Length > 1)];

    /// <summary>
    /// The list's items the item values may have meant under another number: those they do
    /// not have, where they have the number with more or fewer zeros before it, and the
    /// list does not. A spreadsheet drops them as a number is typed (D50).
    /// </summary>
    private static Dictionary<string, string> Misnumbered(ItemList items, string codeColumns, ItemValueTable? values)
    {
        var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (values is null || values.Count == 0)
        {
            return found;
        }

        static string? Bare(string code) => code.All(char.IsAsciiDigit) ? code.TrimStart('0') : null;

        string[] columns = codeColumns.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var listed = items.Rows
            .Select(row => columns.Select(c => items.Get(row, c).Trim()).FirstOrDefault(v => v.Length > 0))
            .OfType<string>()
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, string> strays = values.Codes
            .Where(c => !listed.Contains(c) && Bare(c) is { Length: > 0 })
            .GroupBy(c => Bare(c)!)
            .ToDictionary(g => g.Key, g => g.First());
        foreach (string code in listed)
        {
            if (values.For(code) is null && Bare(code) is { } bare && strays.TryGetValue(bare, out string? meant))
            {
                found[code] = meant;
            }
        }

        return found;
    }

    /// <summary>Whether the station reads ingredients from its facts table: its map says so, or says nothing of them, so that only a design naming the facts column prints any.</summary>
    private static bool IngredientsAreFacts(ProductSourceSpec spec) =>
        !spec.Columns.TryGetValue("ingredients", out string? chain) || chain.Contains("facts.", StringComparison.OrdinalIgnoreCase);

    /// <summary>How a product with no facts gets its ingredients, at a station whose statements come from a facts table (D20).</summary>
    private static string Unlinked(string? site, string? itemKeyColumn) =>
        "it has no facts, so " +
        (itemKeyColumn is not null
            ? $"name its product in the item list's {itemKeyColumn} column"
            : $"give {site ?? "this store"}'s code a row in the keys file naming its product") +
        ", or give its ingredients in the item values";

    /// <summary>
    /// The item values for <paramref name="code"/>, given after the rules: each field they
    /// give replaces what was there, but for a statement the law requires that a rule found
    /// otherwise, which holds the product. What holds it: those disagreements, and each rule
    /// that could not give its value and whose fields the item values do not give: for a
    /// rule that reads a weight or a count, neither the weight nor the count.
    /// </summary>
    private static List<string> Given(string code, ItemValueTable? values, Dictionary<string, string> fields, Dictionary<string, string> sources, RuleOutcome outcome)
    {
        var holds = new List<string>();
        IReadOnlyDictionary<string, string>? given = values?.For(code);
        foreach ((string field, string value) in given ?? new Dictionary<string, string>())
        {
            if (value.Contains(TextEncodings.Unreadable) && ItemRule.Regulated.Contains(field))
            {
                holds.Add($"the item values' {field} for it cannot be read: correct it in {values!.Source}");
            }

            string current = fields.TryGetValue(field, out string? v) ? v : string.Empty;
            if (outcome.Written.TryGetValue(field, out string? rule) && ItemRule.Regulated.Contains(field) && !Same(current, value))
            {
                holds.Add($"the item values give {field} {value}, and rule {rule} found {current}: correct the one that is wrong, or take the item out of the rule's where");
                continue;
            }

            if (!outcome.Before.ContainsKey(field) && current != value)
            {
                outcome.Before[field] = current;
            }

            fields[field] = value;
            sources[field] = $"item values ({values!.Source})";
        }

        foreach (RuleMiss miss in outcome.Misses)
        {
            if (!miss.Fields.All(f => given?.ContainsKey(f) == true) && miss.Instead?.All(f => given?.ContainsKey(f) == true) != true)
            {
                holds.Add($"{miss.Rule}: {miss.Reason}");
            }
        }

        return holds;
    }

    /// <summary>Two values of a field the same: as numbers where both are numbers, so "7" and "7.0" agree.</summary>
    private static bool Same(string a, string b) =>
        decimal.TryParse(a, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal x) &&
        decimal.TryParse(b, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal y)
            ? x == y
            : string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The columns this station is set up to read that <paramref name="items"/> lacks, or
    /// has with no value that can be read: the
    /// item number's, each mapped field's, each a filter names, and
    /// each a rule reads that neither the map nor an earlier rule gives (D17). Each is
    /// reported rather than read as blanks, and makes the list not a whole one, so a station
    /// that has one prints from its copy (<see cref="OfflineItemSource"/>). A field mapped
    /// to several columns needs one of them. One that names a facts column is not checked
    /// here: the facts may supply it, and the facts source checks its own columns.
    /// </summary>
    public static IReadOnlyList<string> ColumnFaults(ItemList items, ProductSourceSpec spec)
    {
        var faults = new List<string>();
        if (items.Header.Count == 0)
        {
            return faults; // nothing was read: a fault of its own
        }

        void Need(string chain, string why)
        {
            string[] columns = chain.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (columns.Length == 0 || columns.Any(c => c.StartsWith("facts.", StringComparison.OrdinalIgnoreCase)))
            {
                return;
            }

            string named = string.Join(" or ", columns.Select(c => $"\"{c}\""));
            string[] there = [.. columns.Where(items.HasColumn)];
            if (there.Length == 0)
            {
                faults.Add($"{items.Source}: there is no column {named}, {why}");
            }
            else if (there.All(NothingReads))
            {
                faults.Add($"{items.Source}: nothing in column {named} can be read, {why}");
            }
        }

        // One cell that cannot be read is its product's concern; a column of them, as a
        // formula to a workbook that moved leaves, is a list without that column.
        bool NothingReads(string column)
        {
            bool unread = false;
            foreach (string[] row in items.Rows)
            {
                string value = items.Get(row, column);
                if (value.Length == 1 && value[0] == TextEncodings.Unreadable)
                {
                    unread = true;
                }
                else if (!string.IsNullOrWhiteSpace(value))
                {
                    return false;
                }
            }

            return unread;
        }

        Need(spec.Columns.TryGetValue("itemNumber", out string? code) ? code : "itemNumber", "which holds each row's item number");
        foreach ((string field, string chain) in spec.Columns.Where(kv => !string.Equals(kv.Key, "itemNumber", StringComparison.OrdinalIgnoreCase)))
        {
            Need(chain, $"which this station reads for {field}");
        }

        foreach (string column in spec.Include.Keys)
        {
            Need(column, "which the include filter names; no rows match it");
        }

        foreach (string column in spec.IncludeAny.Keys)
        {
            Need(column, "which the includeAny filter names");
        }

        foreach (string column in spec.Exclude.Keys)
        {
            Need(column, "which the exclude filter names");
        }

        // A rule reads a field the columns map, a column by its header, or what an earlier rule wrote.
        var known = new HashSet<string>(spec.Columns.Keys, StringComparer.OrdinalIgnoreCase) { "itemNumber" };
        for (int i = 0; i < spec.Rules.Count; i++)
        {
            ItemRule rule = spec.Rules[i];
            foreach (string field in rule.Where.Keys.Append(rule.From).Where(f => f.Length > 0 && !known.Contains(f)))
            {
                Need(field, $"which rule {rule.NameAt(i)} reads, and no column or earlier rule gives that field");
            }

            known.UnionWith(ItemRuleSet.Writes(rule));
        }

        return faults;
    }

    /// <summary>
    /// <c>fixedWeightGrams</c>: the metric equivalent of the ounces, for a design that
    /// prints one, e.g. "NET WT 7 OZ (198 g)". FDA's rule allows a metric statement (21 CFR
    /// 101.7(p)); the packaging law asks for one except on foods packaged at the retail
    /// store level (15 U.S.C. 1453(a)(2), (a)(6)). So printing it is the design's choice,
    /// for the packages it is used on.
    /// <b>Rounded down</b>, so it never overstates the contents; 7 oz is 198.45 g and
    /// prints as 198. Rounding down is this program's choice, not a rule found in 101.7.
    /// </summary>
    private static void AddComputed(Dictionary<string, string> fields)
    {
        if (fields.TryGetValue("fixedWeight", out string? oz) &&
            double.TryParse(oz, NumberStyles.Float, CultureInfo.InvariantCulture, out double ounces) &&
            ounces > 0)
        {
            fields["fixedWeightGrams"] = Math.Floor((ounces * GramsPerOunce) + 1e-9).ToString(CultureInfo.InvariantCulture);
        }
        else
        {
            fields["fixedWeightGrams"] = string.Empty;
        }
    }

    private static string FirstNonEmpty(Dictionary<string, string> raw, string chain, out string? used)
    {
        foreach (string source in chain.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (raw.TryGetValue(source, out string? v) && v.Length > 0)
            {
                used = source;
                return v;
            }
        }

        used = null;
        return string.Empty;
    }

    private static string Describe(Dictionary<string, string> raw) =>
        string.Join(", ", raw.Where(kv => kv.Value.Length > 0).Take(3).Select(kv => $"{kv.Key}={kv.Value}"));
}
