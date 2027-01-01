using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Gumption.Configuration;
using Gumption.Data;
using Gumption.Typography.Rules;

namespace Gumption.Fields;

/// <summary>
/// A label's "Contains" statement, held to what the law and FDA say of one (D36): what it
/// names, against the ingredients, as findings; and its type size, which the renderer keeps.
/// </summary>
/// <remarks>
/// It reads words, not recipes. An ingredient whose name gives no allergen away is not
/// known here, so nothing found is not a food without allergens. It is a finding and never
/// a refusal, since a food USDA regulates is not held to these rules and a list does not
/// say which those are.
/// </remarks>
public static partial class AllergenStatement
{
    public const string Field = "allergens";
    public const string IngredientsField = "ingredients";

    private static readonly AllergenRules Rules = AllergenRules.Us;

    private static readonly Allergen[] Single = [.. Rules.Allergens.Value.Select(a => new Allergen(a, null))];
    private static readonly Allergen[] Nuts = [.. Rules.TreeNuts.Value.Select(a => new Allergen(a, @"\s+(?:extract|flavou?r(?:ing)?)s?\b"))];
    private static readonly Allergen[] Seafood = [.. Rules.Seafood.Value.Select(a => new Allergen(a, null))];
    private static readonly Allergen[] All = [.. Single, .. Nuts, .. Seafood];
    private static readonly Regex Refined = Any(Rules.RefinedOil.Value);
    private static readonly Regex Unrefined = Any(Rules.UnrefinedOil.Value);
    private static readonly (string Name, Regex Words)[] NotMajor = [.. Rules.NotMajor.Value.Select(n => (n, Any([n])))];

    /// <summary>The ingredients without the words somebody looked into in Larder and found to be no allergen, such as a highly refined peanut oil (D84).</summary>
    private static string Uncleared(string ingredients, Product product) =>
        (product.OfLarder?.Recipe?.Statements.Cleared ?? []).Where(c => c.Words.Length > 0)
            .Aggregate(ingredients, (text, cleared) => text.Replace(cleared.Words, " ", StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether a text element is there to print a product's allergen statement, or with <see cref="IngredientsField"/> its ingredients, whether or not a product has any.</summary>
    internal static bool Names(ZoneSpec zone, string field) => zone.Type == ZoneType.Text && Named(zone.Text, field) is not null;

    /// <summary>Whether a text element prints the product's allergen statement, or with <see cref="IngredientsField"/> its ingredients.</summary>
    public static bool Prints(ZoneSpec zone, string field, Product product) =>
        zone.Type == ZoneType.Text && Named(zone.Text, field) is { } name && product.Get(name).Trim().Length > 0;

    /// <summary>Whether what a text element prints of the product's allergens is a "Contains" statement, whose type size the law sets.</summary>
    public static bool IsStatement(ZoneSpec zone, Product product) =>
        Prints(zone, Field, product) && Statement(Printed(zone, product)) is not null;

    /// <summary>
    /// What is wrong with how a label says its allergens, from the elements that print on it.
    /// Empty for a design that prints neither ingredients nor allergens, such as a shelf tag.
    /// </summary>
    public static IEnumerable<string> Findings(IReadOnlyCollection<ZoneSpec> printed, Product product)
    {
        ZoneSpec[] statements = [.. printed.Where(z => Prints(z, Field, product))];
        ZoneSpec? list = printed.FirstOrDefault(z => Prints(z, IngredientsField, product));
        if (statements.Length == 0 && list is null)
        {
            yield break;
        }

        if (statements.Length == 0 && Said(product.Get(Field)))
        {
            yield return "this design prints the ingredients and not {allergens}, which this product has";
        }

        string? statement = null;
        foreach (string text in statements.Select(z => Printed(z, product)))
        {
            (string Names, bool Capital)? said = Statement(text);
            if (said is { } names)
            {
                statement = $"{statement} {names.Names}";
            }

            // "Contains sulfites" is no statement of allergens, and begins as it should.
            if (said is { Capital: false } || (said is null && Said(Contains().Match(text) is { Success: true } first ? text[..first.Index] : text)))
            {
                yield return $"allergens: the statement does not begin with \"{Rules.FirstWord.Value}\" ({Rules.FirstWord.Cite})";
            }
        }

        string listed = Uncleared(product.Get(list is null ? IngredientsField : Named(list.Text, IngredientsField)!), product);
        string ingredients = Ingredients(listed);
        if (statement is null)
        {
            // The ingredient list may name them itself, and then no statement is needed.
            foreach (Allergen hidden in All.Where(a => !a.IsNamed(ingredients) && a.IsFrom(ingredients) is not null))
            {
                yield return $"ingredients: {hidden.IsFrom(ingredients)} is made from {hidden.Name}, and nothing on the label says {hidden.Name} (21 U.S.C. 343(w)(1))";
            }

            yield break;
        }

        // With no statement, a list that names the oil by what it is from has declared it (FDA's D.9).
        Oil[] oils = [.. Oils(listed)];
        List<Allergen> missing = [.. All.Where(a => !a.IsNamed(statement) && (a.IsNamed(ingredients) || a.IsFrom(ingredients) is not null || oils.Any(o => o.IsRefined == false && a.IsNamed(o.Text))))];
        (Allergen Allergen, string Oil)[] asked =
        [
            .. from a in Single.Concat(Nuts)
               where !a.IsNamed(statement) && !missing.Contains(a) && Rules.OilToAskOf.Value.Contains(a.Name)
               let oil = oils.FirstOrDefault(o => o.IsRefined is null && a.IsNamed(o.Text))
               where oil is not null
               select (a, oil.Text),
        ];
        string[] left = [.. NotMajor.Where(n => n.Words.IsMatch(statement)).Select(n => n.Name)];
        foreach ((string group, Allergen[] kinds) in Unnamed(statement, left.Length > 0))
        {
            string[] here = [.. missing.Where(kinds.Contains).Select(a => a.Name)];
            missing.RemoveAll(kinds.Contains);
            yield return $"allergens: it says \"{group}\" and not which: name each kind{(here.Length > 0 ? $", here {And(here)}" : "")} ({Rules.TypeNamed.Cite})";
        }

        if (missing.Count > 0)
        {
            yield return $"allergens: the ingredients have {And([.. missing.Select(a => a.Name)])}, and the \"Contains\" statement does not name {(missing.Count == 1 ? "it" : "them")}: it names every major allergen, or is left off ({Rules.AllNamed.Cite})";
        }

        foreach ((Allergen allergen, string oil) in asked)
        {
            yield return $"allergens: the ingredients have \"{oil}\", and the \"Contains\" statement does not name {allergen.Name}. Check with the supplier: unless that oil is highly refined, the statement must name {allergen.Name}; if it is, call it \"highly refined\" in the ingredients ({Rules.RefinedOil.Cite})";
        }

        if (left.Length > 0)
        {
            yield return $"allergens: FDA does not count {And(left)} as a major allergen, and asks that a \"Contains\" statement leave it to the ingredients ({Rules.NotMajor.Cite})";
        }
    }

    /// <summary>
    /// What a text says after "Contains", and whether that has its capital; null where it names
    /// no allergen after one, as in "contains sulfites".
    /// </summary>
    /// <remarks>
    /// It ends with its sentence or at a semicolon, so that what a store writes after it, such as
    /// "Peanuts are packed here too.", is never read as part of it, however that is worded. It
    /// goes on where there are only more names, as in "Contains: Milk. Soy.", and in a sentence
    /// that begins with "Contains".
    /// </remarks>
    private static (string Names, bool Capital)? Statement(string text)
    {
        string? names = null;
        bool capital = false;
        bool next = false; // Whether the sentence before this one was the statement's.
        foreach (string sentence in Sentences(text).Select(s => Free().Replace(WithoutAdvice(Plain(s)), " ")))
        {
            Match contains = Contains().Match(sentence);
            if (names is null ? contains.Success : contains.Success && !Letters().IsMatch(sentence[..contains.Index]))
            {
                capital = names is null ? contains.Value[0] == 'C' : capital;
                string[] parts = sentence[(contains.Index + contains.Length)..].Split(';');
                names = $"{names} {string.Join(';', parts.Where((p, i) => i == 0 || IsOnlyNames(p)))}";
                next = true;
            }
            else
            {
                next = next && IsOnlyNames(sentence);
                names = next ? $"{names} {sentence}" : names;
            }
        }

        return names is not null && Said(names) ? (names, capital) : null;
    }

    /// <summary>Whether a text has words, and none but allergens' names and what joins them.</summary>
    private static bool IsOnlyNames(string text)
    {
        string rest = All.Aggregate(FishOrShellfish().Replace(text, " "), (t, a) => a.Remove(t));
        rest = NotMajor.Aggregate(rest, (t, n) => n.Words.Replace(t, " "));
        return Letters().IsMatch(text) && !Letters().IsMatch(Filler().Replace(TreeNut().Replace(rest, " "), " "));
    }

    /// <summary>
    /// The sentences of a text, each with its full stop. A line ends one too, unless it breaks
    /// off in the middle; "Blue No. 1" and a full stop in parentheses do not, and a missing
    /// space after one, as in "Soy.May contain", does not hide it.
    /// </summary>
    private static IEnumerable<string> Sentences(string text)
    {
        int from = 0;
        foreach (Match end in SentenceEnd().Matches(text))
        {
            string sentence = text[from..(end.Index + end.Length)];
            if (sentence.Count(c => c is '(' or '[') <= sentence.Count(c => c is ')' or ']'))
            {
                yield return sentence;
                from = end.Index + end.Length;
            }
        }

        yield return text[from..];
    }

    /// <summary>The groups a statement names without a kind of any in it.</summary>
    private static IEnumerable<(string Group, Allergen[] Kinds)> Unnamed(string statement, bool otherNut)
    {
        Match nut = TreeNut().Match(statement);
        if (nut.Success && !otherNut && !Nuts.Any(n => n.IsNamed(statement)))
        {
            yield return (nut.Value, Nuts);
        }

        // There are too many species to know, so any word that is no allergen's is taken for one.
        Match[] groups = [.. FishOrShellfish().Matches(statement).Cast<Match>()];
        if (groups.Length > 0 && !Seafood.Any(s => s.IsNamed(statement)))
        {
            if (IsOnlyNames(statement))
            {
                foreach (string group in groups.Select(g => g.Value).Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    yield return (group, Seafood);
                }
            }
        }
    }

    /// <summary>Whether a text names an allergen, a group of them or a nut that was one; "None" does not.</summary>
    private static bool Said(string text)
    {
        string plain = Ingredients(text);
        return All.Any(a => a.IsNamed(plain)) || TreeNut().IsMatch(plain) || FishOrShellfish().IsMatch(plain) || NotMajor.Any(n => n.Words.IsMatch(plain));
    }

    /// <summary>Ingredients without what only sounds like an allergen: "oat milk", "wheat-free", an oil and what it is from, "may contain".</summary>
    private static string Ingredients(string text) => OilWords().Replace(WithOils(text), " "); // The oils are read apart: Oils.

    private static string WithOils(string text) => PlantMilk().Replace(Free().Replace(string.Join(' ', Sentences(text).Select(s => WithoutAdvice(Plain(s)))), " "), "$1");

    /// <summary>
    /// The oils a list names, each with what it says of how it is refined. A highly refined oil
    /// is no allergen (21 U.S.C. 321(qq)(2)(A)) and any other is, and a list seldom says which.
    /// </summary>
    private static IEnumerable<Oil> Oils(string ingredients)
    {
        string text = WithOils(ingredients);
        int from = 0;
        foreach (Match oil in OilWords().Matches(text))
        {
            // What describes it may stand before what is matched: "organic cold-pressed peanut oil".
            int start = Math.Max(from, text.LastIndexOfAny([',', ';', '.', ':', '(', ')', '[', ']'], Math.Max(oil.Index - 1, 0)) + 1);
            from = oil.Index + oil.Length;

            // "Refined, bleached, deodorized" has commas of its own.
            string before = text[..oil.Index];
            string described = text[Math.Min(start, oil.Index)..from];
            bool refined = Refined.IsMatch(described) || Refined.Matches(before) is [.., { } last] && before[(last.Index + last.Length)..].Trim().Length == 0;
            yield return new Oil(oil.Value.Trim(), refined ? true : Unrefined.IsMatch(described) ? false : null);
        }
    }

    /// <param name="Text">The oil and what it is from, as the list has it.</param>
    /// <param name="IsRefined">Whether the list calls it highly refined, or the opposite; null where it says neither.</param>
    private sealed record Oil(string Text, bool? IsRefined);

    /// <summary>
    /// <paramref name="text"/> without its advisory wording, such as "may contain" or "made in a
    /// facility that", each up to the end of its sentence or of the parentheses it is in.
    /// </summary>
    private static string WithoutAdvice(string text)
    {
        while (Advice().Match(text) is { Success: true } advice)
        {
            int end = advice.Index;
            for (int depth = 0; end < text.Length; end++)
            {
                char c = text[end];
                depth += c == '(' ? 1 : c == ')' ? -1 : 0;
                if (depth < 0 || (c == '.' && (end + 1 == text.Length || char.IsWhiteSpace(text[end + 1]))))
                {
                    break;
                }
            }

            text = $"{text[..advice.Index]} {text[end..]}";
        }

        return text;
    }

    /// <summary>The statement as an element prints it: the product's value, after the design's own words before it, with its lines.</summary>
    private static string Printed(ZoneSpec zone, Product product)
    {
        string text = zone.Text!;
        Match field = Placeholder().Matches(text).First(m => Is(m.Groups[1].Value, Field));
        int from = text.LastIndexOf('}', Math.Max(field.Index - 1, 0)) + 1;
        return WithoutBold($"{text[Math.Min(from, field.Index)..field.Index]}{product.Get(field.Groups[1].Value.Trim())}").Trim();
    }

    /// <summary>The placeholder in <paramref name="text"/> that is the field. Text without the word has none, and is not read for its placeholders: Stations asks this of every product of a list.</summary>
    private static string? Named(string? text, string field) =>
        text?.Contains(field, StringComparison.OrdinalIgnoreCase) == true
            ? FieldFormatter.Placeholders(text).Select(p => p.Name).FirstOrDefault(n => Is(n, field))
            : null;

    private static bool Is(string name, string field) =>
        name.Trim().Equals(field, StringComparison.OrdinalIgnoreCase) || name.Trim().Equals($"facts.{field}", StringComparison.OrdinalIgnoreCase);

    /// <summary>One line, without bold tags or accents, so "pi\u00F1on" is found.</summary>
    private static string Plain(string text)
    {
        string flat = Spaces().Replace(WithoutBold(text), " ");
        return string.Concat(flat.Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)).Trim();
    }

    private static string WithoutBold(string text) =>
        text.Replace(BoldRuns.OpenTag, "", StringComparison.OrdinalIgnoreCase).Replace(BoldRuns.CloseTag, "", StringComparison.OrdinalIgnoreCase);

    private static string And(string[] items) => items.Length == 1 ? items[0] : $"{string.Join(", ", items[..^1])} and {items[^1]}";

    private static Regex Any(IReadOnlyList<string> words, string? unless = null) =>
        new($@"\b(?:{string.Join('|', words.Select(w => Regex.Escape(w).Replace(@"\ ", @"[\s-]*", StringComparison.Ordinal)))})(?:e?s)?\b{(unless is null ? "" : $"(?!{unless})")}",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <param name="Unless">What after the word makes it only the taste of it.</param>
    private sealed class Allergen(NamedAllergen named, string? unless)
    {
        private readonly Regex _words = Any(named.Words, unless);
        private readonly Regex? _from = named.From.Count > 0 ? Any(named.From) : null;

        public string Name => named.Name;

        public bool IsNamed(string text) => _words.IsMatch(text);

        /// <summary>The ingredient made from it that <paramref name="text"/> has; null when none.</summary>
        public string? IsFrom(string text) => _from?.Match(text) is { Success: true } found ? found.Value.ToLowerInvariant() : null;

        public string Remove(string text) => _words.Replace(text, " ");
    }

    [GeneratedRegex(@"\b(?:[Cc]ontains|CONTAINS)\b", RegexOptions.CultureInvariant)]
    private static partial Regex Contains();

    /// <summary>
    /// Where an advisory begins. "Made in", "packed on" and the like are one only where a place or
    /// a machine follows: "cocoa processed with alkali", "cheese made with skim milk" and "packed
    /// in peanut oil" are ingredients, and so is all that comes after them.
    /// </summary>
    [GeneratedRegex(
        @"\bmay\s+(?:also\s+)?contain|\bmight\s+(?:also\s+)?(?:contain|have)|\bcome\s+into\s+contact\b|\bshares\s+|\btraces?\s+of\b" +
        @"|\b(?:facility|facilities|factory|factories|kitchen|equipment|machinery|premises|handles|where)\b" +
        @"|\b(?:(?:hand)?made|produced|processed|manufactured|prepared|packed|packaged|bagged)\s+(?:in|on|at|with|using)\s+(?:(?:an?|the|our)\s+)?(?:\w+\s+)?(?:bakery|plant|stores?|shop|lines?|machines?|environment|building|room|area|site|warehouse|same|shared)\b(?!-)" +
        @"|\b(?:that|which|we|also|stores?|shop|bakery)\s+(?:also\s+)?(?:pack(?:age)?|bag|handle|process|produce|manufacture|make|bake|use|sell)(?:e?s)?\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Advice();

    [GeneratedRegex(@"(?<!\b(?:pine|pinon|brazil|bush|macadamia|cola|kola)[\s-])\b(?:tree[\s-]*)?nuts?\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TreeNut();

    [GeneratedRegex(@"\b(?:crustaceans?(?:\s+shellfish)?|shellfish|fish)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FishOrShellfish();

    [GeneratedRegex(@"\b(?:contains?|and|or|the|following|major|food|allergens?|ingredients?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Filler();

    [GeneratedRegex(@"\p{L}")]
    private static partial Regex Letters();

    /// <summary>A full stop with a space or a capital after it, and a line that does not break off in the middle.</summary>
    [GeneratedRegex(@"(?<!\bno)[.!](?=\s|$)\s*|(?<=[\p{L})\]]{2}[.!])(?=(?-i:\p{Lu})\p{L})|(?<!(?:[,:;&(\[]|\b(?:and|or|contains?))[^\S\n]*)\n\s*(?=(?-i:\p{Lu}))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SentenceEnd();

    [GeneratedRegex(@"\b\w+(?:\s+nut)?[\s-]free\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Free();

    [GeneratedRegex(@"\b(coconut|almond|oat|rice|soy|cashew|hemp|pea|macadamia|hazelnut|walnut|pistachio|flax)[\s-]*milk\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PlantMilk();

    /// <summary>
    /// An oil, what it is from, and the oils it may be: "peanut, canola and/or sunflower oil",
    /// "vegetable oil (contains one or more of: peanut, corn)".
    /// </summary>
    [GeneratedRegex(@"\b(?:(?:(?:peanut|soybean|canola|rapeseed|corn|cottonseed|sunflower|safflower|palm|coconut)\s*,\s*)*(?:peanut|soy|soybean|canola|rapeseed|corn|cottonseed|sunflower|safflower|palm|coconut)\s*,?\s+(?:and/or|and|or|&)\s+)?\w+(?:\s+(?:nut|seed|kernel|germ))?\s+oils?\b(?:\s*[(\[](?![^)\]]*(?:contain(?!s?\s+(?:one|1)\s+or\s+more)|lecithin|milk))[^()\[\]]*[)\]])?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OilWords();

    [GeneratedRegex(@"\{([^{}:]+)(?::[^}]*)?\}")]
    private static partial Regex Placeholder();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
