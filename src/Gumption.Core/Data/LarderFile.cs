using System.Globalization;
using System.Text.Json;

namespace Gumption.Data;

/// <summary>
/// A site's finished labels as Larder sends them (D84): one JSON file for each store, in the
/// format <c>larder.snapshot/1</c>, which <c>third_party/larder-snapshot</c> describes. It has
/// which product each item number is, each product's recipes, and the words a label of each
/// prints, part by part, as somebody approved them.
/// </summary>
/// <remarks>
/// <para>
/// A file that is not whole, is in another format or is for another store is not read at all,
/// and a station goes on printing from the last one that was (<see cref="OfflineFactsSource"/>).
/// A product in it that is not as the format says stops that product and no other, so that one
/// mistake never keeps a stop on another product from the counter.
/// </para>
/// <para>
/// A member it does not know is passed over, and a state it does not know is not ready, as the
/// format asks.
/// </para>
/// </remarks>
public sealed class LarderFile
{
    /// <summary>The one format this version reads.</summary>
    public const string Format = "larder.snapshot/1";

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        AllowDuplicateProperties = false, // Two answers to one question, of which a reader would take the last without a word.
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    private readonly Dictionary<string, LarderEntry[]> _items;
    private readonly Dictionary<string, (LarderProduct? Product, string? Problem)> _products;

    private LarderFile(JsonElement content, DateTimeOffset madeAt, LarderSite site, Dictionary<string, LarderEntry[]> items, Dictionary<string, (LarderProduct?, string?)> products)
    {
        Content = content;
        MadeAt = madeAt;
        Site = site;
        _items = items;
        _products = products;
    }

    /// <summary>The file as it was read, whole, which a station keeps as its copy.</summary>
    public JsonElement Content { get; }

    /// <summary>When Larder read the facts in it, which is new each time the file is made: what its age counts from (D86).</summary>
    public DateTimeOffset MadeAt { get; }

    /// <summary>What the file calls <see cref="MadeAt"/>.</summary>
    internal const string MadeAtName = "madeAt";

    /// <summary>The store it is for.</summary>
    public LarderSite Site { get; }

    /// <summary>How many item numbers it has.</summary>
    public int ItemCount => _items.Count;

    /// <summary>What to report of the file although it was read: the products in it that could not be.</summary>
    public IReadOnlyList<string> Problems => [.. _products.Where(p => p.Value.Problem is not null).Select(p => $"{p.Key} is not as the format has it, and prints no label: {p.Value.Problem}")];

    /// <summary>Whether a facts file is Larder's, which its name says, as a workbook's does.</summary>
    public static bool IsNamed(string? path) =>
        path is not null && Path.GetExtension(path.Trim()).Equals(".json", StringComparison.OrdinalIgnoreCase);

    /// <summary>What the file has for an item number, by the day each holds from, the first first; none where it does not list it.</summary>
    public IReadOnlyList<LarderEntry> Entries(string item) => _items.GetValueOrDefault(item, []);

    /// <summary>A product by its id, and why it cannot be read where it cannot.</summary>
    public LarderProduct? Product(string id, out string? problem)
    {
        (LarderProduct? product, problem) = _products.TryGetValue(id, out (LarderProduct?, string?) found) ? found : (null, "it is not in the file");
        return product;
    }

    /// <summary>Reads a file's bytes. Throws <see cref="InvalidDataException"/>, saying why, for one that is not a whole file in the format.</summary>
    public static LarderFile Read(byte[] utf8)
    {
        try
        {
            ReadOnlyMemory<byte> text = utf8.AsSpan().StartsWith("\uFEFF"u8) ? utf8.AsMemory(3) : utf8;
            using JsonDocument document = JsonDocument.Parse(text, new JsonDocumentOptions { AllowDuplicateProperties = false });
            return Of(document.RootElement.Clone());
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"it is not whole, or not JSON: {ex.Message}", ex);
        }
    }

    /// <summary>Reads what <see cref="Content"/> gave.</summary>
    public static LarderFile Of(JsonElement content)
    {
        string? format = content.ValueKind == JsonValueKind.Object && content.TryGetProperty("format", out JsonElement named) && named.ValueKind == JsonValueKind.String
            ? named.GetString()
            : null;
        if (format != Format)
        {
            throw new InvalidDataException(format is null
                ? $"it does not say that it is in the format {Format}"
                : $"it is in the format \"{format}\", and this version of Gumption reads {Format}");
        }

        Root root;
        try
        {
            root = content.Deserialize<Root>(Json)!;
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"it is not as the format {Format} has it: {ex.Message}", ex);
        }

        if (root.Site.Id.Trim().Length == 0 || root.Items.Any(i => i is null || i.Item.Trim().Length == 0))
        {
            throw new InvalidDataException("it does not say which store it is for, or has an item with no number");
        }

        var items = new Dictionary<string, LarderEntry[]>(StringComparer.OrdinalIgnoreCase);
        foreach (IGrouping<string, LarderEntry> item in root.Items.GroupBy(i => i.Item, StringComparer.OrdinalIgnoreCase))
        {
            LarderEntry[] entries = [.. item.OrderBy(i => i.From ?? DateOnly.MinValue)];
            if (entries.Zip(entries.Skip(1)).Any(pair => pair.First.From == pair.Second.From))
            {
                throw new InvalidDataException($"it says twice from one day what item {item.Key} is");
            }

            items.Add(item.Key, entries);
        }

        var products = new Dictionary<string, (LarderProduct?, string?)>(StringComparer.Ordinal);
        foreach (JsonElement product in root.Products)
        {
            if (product.ValueKind != JsonValueKind.Object || !product.TryGetProperty("product", out JsonElement id) || id.ValueKind != JsonValueKind.String || id.GetString() is not { Length: > 0 } name)
            {
                throw new InvalidDataException("it has a product with no id");
            }

            products[name] = products.ContainsKey(name) ? (null, "the file has it twice") : ReadProduct(product);
        }

        return new LarderFile(content, root.MadeAt, root.Site, items, products);
    }

    private static (LarderProduct?, string?) ReadProduct(JsonElement json)
    {
        try
        {
            LarderProduct product = json.Deserialize<LarderProduct>(Json)!;
            return product.Problem() is { } problem ? (null, problem) : (product, null);
        }
        catch (JsonException ex)
        {
            return (null, ex.Message);
        }
    }

    private sealed record Root(string Format, DateTimeOffset MadeAt, LarderSite Site, LarderEntry[] Items, JsonElement[] Products);
}

/// <summary>The store a file is for.</summary>
/// <param name="Id">What a station names it by.</param>
public sealed record LarderSite(string Id, string Name);

/// <summary>What an item number is from a day on.</summary>
/// <param name="Product">The product's id; null for an item that is no product here, such as a gift card.</param>
/// <param name="From">The first day it holds; null for always.</param>
/// <param name="Version">The one version to print, whatever the day; null for the day's own.</param>
/// <param name="Contents">What one package of it holds; null for an item that is no product here.</param>
/// <param name="Package">How big one package of it is; null where nobody has measured it.</param>
public sealed record LarderEntry(string Item, string? Product, DateOnly? From = null, int? Version = null, LarderContents? Contents = null, LarderPackage? Package = null);

/// <summary>How big one package of an item is, in square inches, as exact figures in text; null for what nobody has measured (D87).</summary>
/// <param name="LabelingSquareInches">How much of it can carry labeling (21 CFR 101.9(j)(13)).</param>
/// <param name="FrontSquareInches">Its front, the principal display panel (21 CFR 101.1).</param>
public sealed record LarderPackage(string? LabelingSquareInches = null, string? FrontSquareInches = null);

public sealed record LarderProduct(string Product, LarderStop[] Stops, LarderVersion[] Versions)
{
    /// <summary>What is not as the format has it, beyond what its shape says; null for nothing.</summary>
    internal string? Problem() =>
        Stops.Contains(null!) || Versions.Contains(null!) ? "it has an empty stop or version"
        : Versions.Length == 0 ? "it has no version"
        : Versions.Zip(Versions.Skip(1)).Any(pair => pair.First.Version >= pair.Second.Version) ? "its versions are not the oldest first"
        : Versions.Select(v => v.Problem() is { } problem ? $"version {v.Version}: {problem}" : null).FirstOrDefault(p => p is not null);
}

/// <summary>What may not be sold now, whatever is ready.</summary>
/// <param name="Reason">Why, in a sentence for staff.</param>
/// <param name="Since">How long it has been so, for staff to read: it stops what it covers for as long as it is in the file.</param>
/// <param name="Versions">The versions it covers, or all.</param>
public sealed record LarderStop(string Reason, DateOnly Since, JsonElement Versions, string ShelfTags)
{
    public string Said => string.Create(CultureInfo.InvariantCulture, $"stopped since {Since:yyyy-MM-dd}: {Reason}");

    /// <summary>Whether it covers a version. A way of naming them that is not known covers every one.</summary>
    public bool Covers(int version) =>
        Versions.ValueKind != JsonValueKind.Array
        || Versions.EnumerateArray().Any(v => v.ValueKind != JsonValueKind.Number || !v.TryGetInt32(out int n) || n == version);

    public bool StopsTags => ShelfTags != "allowed";
}

/// <summary>One recipe of a product that may be on hand.</summary>
/// <param name="Name">What the food is called, for staff.</param>
/// <param name="From">Its first day. Left out, it always held; null, nobody knows the day.</param>
/// <param name="Differs">How it differs from the one before.</param>
/// <param name="Marks">How its stock can be told apart, where the maker says.</param>
public sealed record LarderVersion(
    int Version, string Change, string Name, LarderFront Front, LarderStatements Statements, LarderPanel[] Panels, JsonElement From = default, string? Differs = null, LarderMark[]? Marks = null)
{
    /// <summary>Its first day, where one is given.</summary>
    public DateOnly? FirstDay => From.ValueKind == JsonValueKind.String && DateOnly.TryParseExact(From.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly day) ? day : null;

    internal string? Problem() =>
        From.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null) && FirstDay is null ? "its first day is not a day"
        : Marks?.Contains(null!) == true ? "it has an empty mark"
        : Front.Problem() is { } front ? $"front: {front}"
        : Statements.Problem() is { } statements ? $"statements: {statements}"
        : Panels.Contains(null!) ? "it has an empty panel"
        : Panels.Select(p => p.Problem()).FirstOrDefault(p => p is not null) is { } panel ? $"panels: {panel}"
        : Panels.Where((p, i) => Panels.Take(i).Any(before => before.Contents.Equals(p.Contents))).FirstOrDefault() is { } twice ? $"it has two panels for a package of {twice.Contents}"
        : null;

    /// <summary>The panel for a package that holds this; null where there is none.</summary>
    public LarderPanel? PanelFor(LarderContents contents) => Panels.FirstOrDefault(p => p.Contents.Equals(contents));
}

/// <param name="Kind">What the stock is told by, such as <c>best_by</c> or <c>lot</c>.</param>
public sealed record LarderMark(string Kind, string Detail);

public sealed record LarderReason(string Code, string Says);

/// <summary>A part of a label that somebody approves by itself.</summary>
public abstract record LarderPart(string State, LarderReason[]? Reasons)
{
    public bool IsReady => State == "ready";

    /// <summary>Why it may not print, every reason; empty for one that may.</summary>
    public IReadOnlyList<string> WhyNot =>
        IsReady ? []
        : Reasons is { Length: > 0 } reasons ? [.. reasons.Select(r => r.Says)]
        : [$"Larder has it as \"{State}\", and does not say why."];

    /// <summary>What is missing from a part that is ready; null for nothing.</summary>
    protected abstract string? Missing();

    internal virtual string? Problem() => Reasons?.Contains(null!) == true ? "it has an empty reason" : IsReady ? Missing() : null;
}

/// <summary>The food's name, and the claims the label may make.</summary>
public sealed record LarderFront(string State, LarderIdentity? Identity = null, LarderClaim[]? Claims = null, LarderReason[]? Reasons = null) : LarderPart(State, Reasons)
{
    protected override string? Missing() =>
        Identity is null || Claims is null || Claims.Contains(null!) ? "it is ready, and has no name or no claims"
        : LarderPrinted.Problem([new(Identity.Words), .. Identity.Beside, .. Claims.SelectMany(c => c.Beside.Prepend(new(c.Words)))]);
}

/// <param name="Beside">What must be right beside it, with nothing in between.</param>
public sealed record LarderIdentity(string Words, LarderPrinted[] Beside);

/// <param name="Beside">What must be right beside it, with nothing in between.</param>
public sealed record LarderClaim(string Words, LarderPrinted[] Beside);

/// <summary>The ingredients, the allergens, and whatever else the label has to say.</summary>
public sealed record LarderStatements(
    string State,
    LarderStatement[]? Statements = null,
    string[]? NotNeeded = null,
    LarderCleared[]? Cleared = null,
    LarderDisclosure[]? Disclosures = null,
    LarderReason[]? Reasons = null) : LarderPart(State, Reasons)
{
    /// <summary>Every statement the label has to print, in order: its own, then each disclosure it needs, whose kind is the rules that ask for it.</summary>
    public IReadOnlyList<LarderStatement> ToPrint =>
    [
        .. Statements ?? [],
        .. (Disclosures ?? []).Where(d => d is { Needed: "yes", Statement: not null }).Select(d => new LarderStatement(d.Rules.Set, d.Statement!)),
    ];

    /// <summary>Whether the food needs no list of ingredients, which is not the same as not having one yet.</summary>
    public bool NeedsNoIngredients => NotNeeded?.Contains("ingredients") == true;

    /// <summary>The rules nobody has said whether the food needs to keep.</summary>
    public IReadOnlyList<string> Unanswered => [.. (Disclosures ?? []).Where(d => d.Needed is not ("yes" or "no")).Select(d => d.Rules.Set)];

    protected override string? Missing() =>
        Statements is null || Cleared is null || Disclosures is null || Statements.Contains(null!) || Cleared.Contains(null!) || Disclosures.Contains(null!)
            ? "they are ready, and some of them are missing"
        : Disclosures.FirstOrDefault(d => d is { Needed: "yes", Statement: null }) is { } wordless ? $"{wordless.Rules.Set} is needed, and has no words"
        : !NeedsNoIngredients && !Statements.Any(s => s.Kind == LarderStatement.Ingredients) ? "they have no ingredients, and do not say that none are needed"
        : LarderPrinted.Problem([.. ToPrint.Select(s => s.Statement)]);
}

/// <param name="Kind">What it is, such as <c>storage</c>. One this version does not know prints like any other.</param>
public sealed record LarderStatement(string Kind, LarderPrinted Statement)
{
    public const string Ingredients = "ingredients";
    public const string Contains = "contains";
    public const string Advisory = "advisory";

    /// <summary>Where to ask for the nutrition information, on a small package that goes without its panel: Gumption's own name for it, since Larder has it with the panel.</summary>
    public const string NutritionContact = "nutrition_contact";
}

/// <param name="Words">Words of the ingredients that look like an allergen and are not one.</param>
public sealed record LarderCleared(string Allergen, string Words);

/// <param name="Needed"><c>yes</c>, <c>no</c>, or <c>unknown</c>: nobody has said.</param>
public sealed record LarderDisclosure(LarderRules Rules, string Needed, LarderPrinted? Statement = null);

public sealed record LarderRules(string Set);

/// <summary>Words as they print, and how the law has them printed.</summary>
/// <param name="Bold">The words it begins with that must be bold.</param>
/// <param name="Boxed">Whether it must be set off in a box.</param>
/// <param name="Place">Where it must be; null for where any required statement may be.</param>
public sealed record LarderPrinted(string Words, string? Bold = null, bool Boxed = false, string? Place = null)
{
    public const string Front = "front";
    public const string BesideIngredients = "beside_ingredients";
    public const string FrontOrBesideCompany = "front_or_beside_company";

    internal static string? Problem(IReadOnlyCollection<LarderPrinted?> printed) =>
        printed.Any(p => p is null || string.IsNullOrWhiteSpace(p.Words)) ? "it has a statement with no words"
        : printed.FirstOrDefault(p => p!.Bold is { } bold && !p.Words.StartsWith(bold, StringComparison.Ordinal)) is { } other ? $"\"{other.Words}\" does not begin with its bold words"
        : null;
}
