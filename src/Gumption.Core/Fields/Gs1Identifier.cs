using System.Collections.Frozen;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Gumption.Fields;

/// <summary>
/// One of GS1's application identifiers: the number in parentheses that says what the
/// characters after it are, such as 01 for an item number and 10 for a lot (D35).
/// </summary>
/// <remarks>
/// Read from GS1's own list, <c>third_party/gs1-syntax-dictionary</c>, and not typed in here,
/// so all of them can be used and a later list replaces this one whole. Of the checks it names,
/// check digits and dates are made; one Gumption does not make, such as a country's code, is
/// left to whoever writes the design.
/// </remarks>
public sealed partial class Gs1Identifier
{
    private static readonly Lazy<FrozenDictionary<string, Gs1Identifier>> List = new(Read);

    private readonly Part[] _parts;

    private Gs1Identifier(string code, string title, bool predefined, Part[] parts, string[] requires, string[] excludes)
    {
        Code = code;
        Title = title;
        Predefined = predefined;
        _parts = parts;
        Requires = requires;
        Excludes = excludes;
    }

    /// <summary>The identifier itself: <c>01</c>, <c>3202</c>.</summary>
    public string Code { get; }

    /// <summary>GS1's short name for it: <c>BATCH/LOT</c>.</summary>
    public string Title { get; }

    /// <summary>Whether its length is known from its first digits, so that nothing marks its end.</summary>
    public bool Predefined { get; }

    /// <summary>
    /// What an item must also carry for this to mean anything: each entry is one rule, its
    /// alternatives after commas and identifiers needed together joined by <c>+</c>, where an
    /// <c>n</c> is any digit: <c>01,02</c>, <c>01+30,01+31nn</c>.
    /// </summary>
    public IReadOnlyList<string> Requires { get; }

    /// <summary>What an item must not carry beside this, written as in <see cref="Requires"/>.</summary>
    public IReadOnlyList<string> Excludes { get; }

    /// <summary>Every identifier in GS1's list.</summary>
    public static IEnumerable<Gs1Identifier> All => List.Value.Values;

    /// <summary>How the identifier is said to a person: <c>(10) BATCH/LOT</c>.</summary>
    public override string ToString() => $"({Code}) {Title}".TrimEnd();

    public static Gs1Identifier? Find(string code) => List.Value.GetValueOrDefault(code);

    /// <summary>
    /// The decimal places its number has, which the last digit of the identifier says: 2 for
    /// <c>3202</c>, a net weight in pounds and hundredths. Null for one that is no such number.
    /// </summary>
    private int? Places => Code.Length == 4 && Code[0] == '3' ? Code[3] - '0' : null;

    private int Least => _parts.Where(p => !p.Optional).Sum(p => p.Least);

    private int Most => _parts.Sum(p => p.Most);

    /// <summary>
    /// <paramref name="value"/> as the barcode holds it: an item number of 8, 12 or 13 digits
    /// filled out to 14 with zeros, a weight or an amount without its point, and anything else
    /// as it is.
    /// </summary>
    /// <exception cref="FieldFormatException">GS1's list does not allow it, which it says.</exception>
    public string Write(string value)
    {
        string written = value;
        if (Code is "01" or "02" or "03" && value.Length is 8 or 12 or 13 && value.All(char.IsAsciiDigit))
        {
            written = CheckDigitProblem(value) is { } wrong ? throw Refused(value, wrong) : value.PadLeft(14, '0');
        }
        else if (Places is { } places)
        {
            written = Number(value, places);
        }

        int at = 0;
        foreach (Part part in _parts)
        {
            int take = Math.Min(written.Length - at, part.Most);
            if (take == 0 && part.Optional)
            {
                break;
            }

            string piece = written.Substring(at, take);
            if (piece.FirstOrDefault(c => !part.Holds(c)) is var bad and not '\0')
            {
                throw Refused(value, bad == ' ' ? "has a space in it, which a GS1 barcode cannot hold" : $"has '{bad}' in it, and {part.What} go there");
            }

            if (take < part.Least)
            {
                throw Refused(value, Length(written));
            }

            if (part.Checks.Select(check => Problem(check, piece)).FirstOrDefault(p => p is not null) is { } problem)
            {
                throw Refused(value, problem);
            }

            at += take;
        }

        return at == written.Length ? written : throw Refused(value, Length(written));
    }

    /// <summary>
    /// What stands in for a value nobody has given yet, as on the Design screen: as much of
    /// <paramref name="value"/> as may be there, or noughts, which no one takes for a real one.
    /// </summary>
    public string StandIn(string value)
    {
        string written = string.Empty;
        foreach (Part part in _parts.Where(p => !p.Optional))
        {
            string kept = part.IsNumber ? string.Empty : string.Concat(value.Where(part.Holds).Take(part.Most));
            written += kept.PadRight(part.Least, '0');
        }

        return written;
    }

    /// <summary>
    /// Whether <paramref name="pattern"/>, from <see cref="Requires"/> or <see cref="Excludes"/>,
    /// is met by identifiers a label has.
    /// </summary>
    public static bool Matches(string pattern, IReadOnlyCollection<string> codes) => pattern.Split(',')
        .Any(group => group.Split('+').All(one => codes.Any(code => code.Length == one.Length && !code.Where((c, i) => one[i] != 'n' && one[i] != c).Any())));

    /// <summary>
    /// A weight or an amount, in digits. A number with a point is written to the places the
    /// identifier says, and one that has more is refused, not rounded. A number of the whole
    /// length and no point is in those digits already, as a list may keep a weight: it could
    /// be nothing else, since a number that long would not fit.
    /// </summary>
    private string Number(string value, int places)
    {
        Part last = _parts[^1];
        string before = _parts.Length > 1 && value.Length > _parts[0].Most ? value[.._parts[0].Most] : string.Empty;
        string number = value[before.Length..];
        if (last.Least == last.Most && number.Length == last.Most && number.All(char.IsAsciiDigit))
        {
            return value;
        }

        if (!decimal.TryParse(number, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal amount))
        {
            throw Refused(value, "is not a number");
        }

        if (decimal.Round(amount, places) != amount)
        {
            throw Refused(value, places == 0
                ? $"has decimals, and ({Code}) holds none: its last digit says how many"
                : $"has more decimals than the {places} that ({Code}) holds: its last digit says how many");
        }

        string digits = decimal.Truncate(amount * (decimal)Math.Pow(10, places)).ToString("0", CultureInfo.InvariantCulture);
        return before + (last.Least == last.Most ? digits.PadLeft(last.Most, '0') : digits);
    }

    private FieldFormatException Refused(string value, string why) => new($"{this}: \"{value}\" {why}");

    private string Length(string written) =>
        $"is {Counted.Of(written.Length, "character")}, and ({Code}) takes {(Least == Most ? $"{Most}" : Least <= 1 ? $"no more than {Most}" : $"{Least} to {Most}")}";

    private static string? Problem(string check, string piece) => check switch
    {
        "csum" => CheckDigitProblem(piece),
        "yymmd0" => IsDate(piece, orMonth: true) ? null : "is not a date as GS1 writes one: year, month and day, two digits each, as {packDate:yyMMdd} is",
        "yymmdd" => IsDate(piece, orMonth: false) ? null : "is not a date as GS1 writes one: year, month and day, two digits each, as {packDate:yyMMdd} is",
        _ => null,
    };

    private static string? CheckDigitProblem(string digits) => BarcodePrice.Gs1CheckDigit(digits[..^1]) is var should && should != digits[^1]
        ? $"ends in {digits[^1]}, and its other digits make its check digit {should}: a digit is wrong, or it has no check digit"
        : null;

    /// <summary>Six digits, year first; a day of 00 is the whole month, where GS1 allows it.</summary>
    private static bool IsDate(string digits, bool orMonth)
    {
        int[] parts = [.. digits.Chunk(2).Select(two => int.Parse(two, CultureInfo.InvariantCulture))];
        return parts[1] is >= 1 and <= 12 && parts[2] >= (orMonth ? 0 : 1) && parts[2] <= DateTime.DaysInMonth(2000 + parts[0], parts[1]);
    }

    private static FrozenDictionary<string, Gs1Identifier> Read()
    {
        using Stream stream = typeof(Gs1Identifier).Assembly.GetManifestResourceStream("Gumption.gs1-syntax-dictionary.txt")!;
        using var reader = new StreamReader(stream);
        var found = new List<Gs1Identifier>();
        while (reader.ReadLine() is { } line)
        {
            if (Entry().Match(line) is not { Success: true } entry)
            {
                continue;
            }

            string[] words = entry.Groups["rest"].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            Part[] parts = [.. words.Select(w => PartOf().Match(w)).Where(m => m.Success).Select(Part.From)];
            string[] Rules(string key) => [.. words.Where(w => w.StartsWith(key, StringComparison.Ordinal)).Select(w => w[key.Length..])];
            string first = entry.Groups["first"].Value;
            int last = int.Parse(entry.Groups["last"] is { Success: true } to ? to.Value : first, CultureInfo.InvariantCulture);
            for (int code = int.Parse(first, CultureInfo.InvariantCulture); code <= last; code++)
            {
                found.Add(new Gs1Identifier(
                    code.ToString(CultureInfo.InvariantCulture).PadLeft(first.Length, '0'),
                    entry.Groups["title"].Value.Trim(),
                    entry.Groups["flags"].Value.Contains('*'),
                    parts,
                    Rules("req="),
                    Rules("ex=")));
            }
        }

        return found.ToFrozenDictionary(i => i.Code, StringComparer.Ordinal);
    }

    [GeneratedRegex(@"^(?<first>\d{2,4})(-(?<last>\d{2,4}))?\s+(?<flags>[^\sNXYZ\[]*)\s+(?<rest>[^#]+?)(#(?<title>.*))?$")]
    private static partial Regex Entry();

    [GeneratedRegex(@"^(?<optional>\[)?(?<set>[NXYZ])(?<upTo>\.\.)?(?<length>\d+)\]?(?<checks>(,\w+)*)$")]
    private static partial Regex PartOf();

    /// <summary>A stretch of an identifier's characters, of one kind.</summary>
    private sealed record Part(char Set, int Least, int Most, bool Optional, string[] Checks)
    {
        // GS1 General Specifications 26.0, 7.11: character sets 82, 39 and 64.
        private const string Marks82 = "!\"%&'()*+,-./_:;<=>?";
        private const string Marks39 = "#-/";
        private const string Marks64 = "-_=";

        public bool IsNumber => Set == 'N';

        public string What => Set switch
        {
            'N' => "only digits",
            'Y' => $"only capital letters, digits and {Marks39}",
            'Z' => $"only letters, digits and {Marks64}",
            _ => $"only letters, digits and {Marks82}",
        };

        public static Part From(Match m)
        {
            int most = int.Parse(m.Groups["length"].Value, CultureInfo.InvariantCulture);
            return new Part(
                m.Groups["set"].Value[0], m.Groups["upTo"].Success ? 1 : most, most, m.Groups["optional"].Success,
                m.Groups["checks"].Value.Split(',', StringSplitOptions.RemoveEmptyEntries));
        }

        public bool Holds(char c) => Set switch
        {
            'N' => char.IsAsciiDigit(c),
            'Y' => char.IsAsciiDigit(c) || char.IsAsciiLetterUpper(c) || Marks39.Contains(c),
            'Z' => char.IsAsciiLetterOrDigit(c) || Marks64.Contains(c),
            _ => char.IsAsciiLetterOrDigit(c) || Marks82.Contains(c),
        };
    }
}
