using System.Globalization;
using Gumption.Configuration;
using Gumption.Data;
using Gumption.Nutrition;

namespace Gumption.Fields;

/// <summary>
/// What Larder's file has one label say (D84): which recipe it is for, and every statement it
/// has to print.
/// </summary>
/// <remarks>
/// It is worked out for each label and not as the list is read, since the day the food is packed
/// and the recipe staff have in hand decide it. The words are Larder's alone: what the product
/// list or the item values have of the same kind is put aside, so that nothing nobody approved
/// prints beside what somebody did.
/// </remarks>
/// <param name="Product">The product's id in Larder; empty where the item has none.</param>
/// <param name="Recipe">The recipe the label is for; null for a shelf tag, which is for every one.</param>
/// <param name="Statements">What the label has to print, in order; empty where the design prints no statements.</param>
/// <param name="Panel">The Nutrition Facts panel for the package in hand, or that it needs none; null where the design prints none, or there is none for it.</param>
public sealed record LarderLabel(string Product, LarderVersion? Recipe, IReadOnlyList<LarderStatement> Statements, LarderPanel? Panel = null)
{
    /// <summary>The field a facts table has its finished panel in, which a condition may ask for (D22).</summary>
    private const string PanelField = "panel";

    /// <summary>The field of the claims a label may make, each with what goes beside it.</summary>
    public const string ClaimsField = "claims";

    /// <summary>The product fields whose words are Larder's, and no list's. A label's name is too, though the list's is the one shown on the screens.</summary>
    public static readonly IReadOnlyList<string> Gives =
        [AllergenStatement.IngredientsField, AllergenStatement.Field, Prop65Warning.Field, IngredientList.NotNeededField, StatementPlace.Rest, ClaimsField];

    /// <summary>How big the package is that the item has that day; null where nobody has measured it in Larder.</summary>
    public LarderPackage? Package { get; init; }

    /// <summary>What the print log keeps of it: the product and its recipe. Empty where the label is of none.</summary>
    public string Written => Recipe is { } recipe ? string.Create(CultureInfo.InvariantCulture, $"{Product} {recipe.Version}") : string.Empty;

    /// <summary>
    /// <paramref name="product"/> as this label has it: with Larder's words, or what stops them.
    /// The product itself where its station reads no file of Larder's.
    /// </summary>
    /// <param name="answers">What staff entered; null where no one is asked, and the newest recipe is taken.</param>
    public static Product For(Product product, TemplateSpec template, DateTime packDate, IReadOnlyDictionary<string, string>? answers)
    {
        if (product.Larder is not { } item || product.OfLarder is not null)
        {
            return product;
        }

        var day = DateOnly.FromDateTime(packDate);
        Needs needs = Needs.Of(template);
        var fields = new Dictionary<string, string>(product.Fields, StringComparer.OrdinalIgnoreCase);
        foreach (string field in Gives)
        {
            fields[field] = fields[$"facts.{field}"] = string.Empty;
        }

        SetPanel(string.Empty);
        var holds = new List<string>();
        if (needs.Columns.Count > 0)
        {
            holds.Add($"this design prints {{{needs.Columns[0]}}}, a column of a facts table, and Larder's file has none");
        }

        if (item.File is null)
        {
            holds.Add("no whole file from Larder could be read, so what this label may say is not known");
            return Done(new(string.Empty, null, []));
        }

        if (item.On(day) is not { } entry)
        {
            if (!needs.IsTag)
            {
                holds.Add(item.File.Entries(item.Code) is [{ From: { } first }, ..]
                    ? $"Larder's file has nothing for this item before {Day(first)}"
                    : $"Larder's file does not list this item (it is for {item.File.Site.Name})");
            }

            return Done(new(string.Empty, null, []));
        }

        if (entry.Product is not { } id)
        {
            if (needs.Statements || needs.Claims || needs.Panel)
            {
                holds.Add("Larder's file has this item as no food, and this design prints what it says of one");
            }

            return Done(new(string.Empty, null, [])); // Its name is the list's, as a gift card's is.
        }

        if (item.File.Product(id, out string? problem) is not { } food)
        {
            holds.Add($"what Larder's file says of this product cannot be read ({problem})");
            return Done(new(id, null, []));
        }

        LarderVersion[] recipes = OnHand(food, entry, day);
        if (needs.IsTag)
        {
            // A tag is for whatever is on the shelf, so it goes only when no recipe may be sold.
            holds.AddRange(food.Stops.Where(s => s.StopsTags && (recipes.Length > 0 ? recipes : food.Versions).All(v => s.Covers(v.Version))).Select(s => s.Said));
            return Done(new(id, null, []));
        }

        if (recipes.Length == 0)
        {
            holds.Add(entry.Version is { } pinned
                ? $"Larder's file has this item as recipe {pinned}, and does not have that recipe"
                : $"Larder's file has no recipe of this food before {Day(food.Versions[0].FirstDay!.Value)}");
            return Done(new(id, null, []));
        }

        LarderVersion recipe = Chosen(recipes);
        holds.AddRange(food.Stops.Where(s => s.Covers(recipe.Version)).Select(s => s.Said));
        if (needs.Front)
        {
            holds.AddRange(recipe.Front.WhyNot.Select(why => $"the name on the front is not ready: {why}"));
            if (recipe.Front is { IsReady: true, Identity: { } identity, Claims: { } claims })
            {
                fields["name"] = identity.Words;
                fields[ClaimsField] = string.Join('\n', claims.SelectMany(c => c.Beside.Select(b => b.Words).Prepend(c.Words)));
            }
        }

        LarderPanel? panel = null;
        if (needs.Panel)
        {
            panel = PanelOf(recipe, entry.Contents, template, product.With(Sized(new(id, recipe, [])), product.Fields, []), holds);
            SetPanel(panel is { IsReady: true, Panel: { } drawn } ? drawn.Headings.Title : string.Empty);
        }

        // What a small package prints in place of its panel: on the label that would have had it, or that has the rest of what it must say.
        LarderStatement[] contact = (needs.Panel || needs.Statements) && Contact(recipe, entry.Contents) is { } words ? [new(LarderStatement.NutritionContact, new(words))] : [];
        if (!needs.Statements)
        {
            return Done(new(id, recipe, contact, panel));
        }

        holds.AddRange(recipe.Statements.WhyNot.Select(why => $"the statements are not ready: {why}"));
        if (!recipe.Statements.IsReady)
        {
            return Done(new(id, recipe, [], panel));
        }

        var label = new LarderLabel(id, recipe, [.. recipe.Statements.ToPrint, .. contact], panel);
        foreach (string field in Gives.Where(f => f != ClaimsField))
        {
            // What a condition asks of a warning is whether there is one, whichever field prints it.
            IEnumerable<LarderStatement> said = field == Prop65Warning.Field ? label.Statements.Where(s => s.Statement.Boxed) : label.In(field, null, template);
            fields[field] = fields[$"facts.{field}"] = string.Join('\n', said.Select(s => s.Statement.Words));
        }

        fields[IngredientList.NotNeededField] = recipe.Statements.NeedsNoIngredients ? "yes" : string.Empty;
        return Done(label);

        Product Done(LarderLabel label) => product.With(Sized(label), fields, holds);

        LarderLabel Sized(LarderLabel label) => label with { Package = item.On(day)?.Package };

        // What a condition asks of a panel is whether there is one, whichever field it names.
        void SetPanel(string to)
        {
            foreach (string field in template.Zones.Where(z => z.Type == ZoneType.NutritionFacts).Select(z => z.Panel?.Trim() ?? string.Empty).Append(PanelField).Append($"facts.{PanelField}").Where(f => f.Length > 0))
            {
                fields[field] = to;
            }
        }

        LarderVersion Chosen(LarderVersion[] of)
        {
            if (item.Recipe is { } taken)
            {
                return of.FirstOrDefault(v => v.Version == taken) ?? of[^1];
            }

            if (of.Length == 1 || answers is null)
            {
                return of[^1];
            }

            string answer = answers.GetValueOrDefault(RecipeQuestion.Question.Label, string.Empty).Trim();
            if (of.FirstOrDefault(v => RecipeQuestion.Answer(v) == answer) is { } chosen)
            {
                return chosen;
            }

            holds.Add(answer.Length == 0
                ? CounterQuestions.NotEntered(RecipeQuestion.Question)
                : $"Larder's file no longer has recipe {answer} of this food: choose which is in hand");
            return of[^1]; // To be looked at while the choice is made. It cannot print.
        }
    }

    /// <summary>
    /// The panel of a recipe for the package in hand, with what stops a label that prints it: a
    /// panel for another size of package has other servings, and may lack a column this one needs
    /// (21 CFR 101.9(b)(6), (8) and (12)).
    /// </summary>
    private static LarderPanel? PanelOf(LarderVersion recipe, LarderContents? contents, TemplateSpec template, Product product, List<string> holds)
    {
        if (contents is not { IsSaid: true })
        {
            holds.Add("Larder's file does not say how much a package of this item holds, so which Nutrition Facts panel is for it is not known");
            return null;
        }

        if (PackageContents.Differs(contents, product) is { } listed)
        {
            holds.Add($"Larder's Nutrition Facts panel is for a package of {contents}, and the product list has {listed}: correct whichever is wrong");
        }

        if (recipe.PanelFor(contents) is not { } panel)
        {
            holds.Add($"Larder's file has no Nutrition Facts panel of this recipe for a package of {contents}");
            return null;
        }

        if (!panel.IsNotNeeded)
        {
            holds.AddRange(panel.WhyNot.Select(why => $"the Nutrition Facts panel is not ready: {why}"));
        }
        // Here and not where the panel is drawn: a design may hide the element of a product that has none.
        else if (panel.Because == LarderPanel.SmallPackage
            && (PanelPackage.Of(template, product, out string? unread) is { } package ? package.NotSmallest() : unread) is { } wrong)
        {
            holds.Add(wrong);
        }

        return panel;
    }

    /// <summary>What is worth a look in a label at a station that reads Larder's file, of the panel its package has: what nothing could be held against, and what another label of the package has to print.</summary>
    internal static IEnumerable<string> PanelFindings(TemplateSpec template, Product product, DateTime packDate)
    {
        if (product is not { Larder: { } item, OfLarder: { Recipe: { } recipe } label } || item.On(DateOnly.FromDateTime(packDate)) is not { Contents: { IsSaid: true } contents })
        {
            yield break;
        }

        if (label.Panel is { IsReady: true } && PackageContents.AreNotCompared(contents, product))
        {
            yield return $"the Nutrition Facts panel is for a package of {contents}, and the product list does not say how much a package holds: check that it is the one in hand";
        }

        if (label.Statements.Count == 0 && Needs.Of(template) is { Panel: false, Statements: false } && Contact(recipe, contents) is { } words)
        {
            yield return $"this package goes without its Nutrition Facts panel, so one of its labels has to say where to ask (21 CFR 101.9(j)(13)(i)(A)), and this design has no place for it: \"{words}\"";
        }
    }

    /// <summary>Where to ask for the nutrition information of a small package that goes without its panel; null for any other.</summary>
    internal static string? Contact(LarderVersion recipe, LarderContents? contents) =>
        contents is { IsSaid: true } && recipe.PanelFor(contents) is { IsNotNeeded: true, Contact: { Length: > 0 } words } ? words : null;

    /// <summary>The recipes that stock on hand on a day may be of, the oldest first: the item's own where it names one, and otherwise each that had begun, or may have.</summary>
    internal static LarderVersion[] OnHand(LarderProduct food, LarderEntry entry, DateOnly day) =>
    [
        .. food.Versions.Where(v => entry.Version is { } pinned
            ? v.Version == pinned
            : v.FirstDay is not { } first || first <= day),
    ];

    /// <summary>The statements a field of a design prints.</summary>
    internal IReadOnlyList<LarderStatement> In(string name, string? format, TemplateSpec template) =>
        [.. Statements.Where(s => StatementPlace.Of(s, template).IsGivenBy(name, format))];

    private static string Day(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>
    /// What a field has whose words are Larder's, where the product's own field does not say it
    /// all: on a label, with its bold words marked as a design's own bold runs are. Null for any
    /// other field or product. What must be right beside the name or a claim follows it on a
    /// line of its own, wherever a design prints it.
    /// </summary>
    /// <param name="bold">Whether to mark them: not inside a run the design made.</param>
    internal static string? Text(string name, string? format, FieldContext context, bool bold)
    {
        if (context.Product.OfLarder is not { } label)
        {
            return null;
        }

        if (!context.AsLabelText)
        {
            // In a condition or a barcode: the words alone, which the product has of every field but
            // this one, and of this one wherever the design prints them.
            return name.Equals(StatementPlace.One, StringComparison.OrdinalIgnoreCase)
                ? string.Join('\n', label.Statements.Where(s => s.Kind.Equals(format?.Trim(), StringComparison.OrdinalIgnoreCase)).Select(s => s.Statement.Words))
                : null;
        }

        LarderPrinted[]? lines =
            name.Equals("name", StringComparison.OrdinalIgnoreCase) && label.Recipe?.Front is { IsReady: true, Identity: { } identity } ? [new(identity.Words), .. identity.Beside]
            : name.Equals(ClaimsField, StringComparison.OrdinalIgnoreCase) && label.Recipe?.Front is { IsReady: true, Claims: { } claims }
                ? [.. claims.SelectMany(c => c.Beside.Prepend(new LarderPrinted(c.Words)))]
            : label.In(name, format, context.Template) is { Count: > 0 } statements ? [.. statements.Select(s => s.Statement)]
            : null;
        return lines is null ? null : string.Join('\n', lines.Select(Line));

        string Line(LarderPrinted printed)
        {
            string words = BoldRuns.Strip(printed.Words);
            return bold && printed.Bold is { Length: > 0 } first && BoldRuns.Strip(first) is { Length: > 0 } run && words.StartsWith(run, StringComparison.Ordinal)
                ? $"{BoldRuns.Open}{run}{BoldRuns.Close}{words[run.Length..]}"
                : words;
        }
    }

    /// <summary>Which of Larder's parts a design prints. Each is approved by itself, and a label waits only for those it prints.</summary>
    /// <param name="IsTag">Whether it is a shelf tag that says nothing of the food but its name, which is then the list's.</param>
    /// <param name="Columns">The columns of a facts table it names, which Larder's file has none of.</param>
    internal sealed record Needs(bool IsTag, bool Name, bool Claims, bool Statements, bool Panel, IReadOnlyList<string> Columns)
    {
        public bool Front => Name || Claims;

        public static Needs Of(TemplateSpec template)
        {
            string[] names = [.. template.Zones.SelectMany(z => new[] { z.Text, z.When }).SelectMany(t => FieldFormatter.Placeholders(t ?? string.Empty)).Select(p => p.Name)];
            bool claims = names.Any(n => Is(n, ClaimsField));
            bool statements = names.Any(n => n.Equals(StatementPlace.One, StringComparison.OrdinalIgnoreCase) || Gives.Any(g => g != ClaimsField && Is(n, g)));
            bool panel = template.Zones.Any(z => z.Type == ZoneType.NutritionFacts);
            bool tag = !claims && !statements && !panel && ShelfTag.Is(template);
            return new(
                tag,
                !tag && names.Any(n => n.Equals("name", StringComparison.OrdinalIgnoreCase)),
                claims,
                statements,
                panel,
                [.. names.Where(n => n.StartsWith("facts.", StringComparison.OrdinalIgnoreCase) && !Gives.Append(PanelField).Any(g => Is(n, g)))]);
        }

        private static bool Is(string name, string field) => StatementPlace.Plain(name).Equals(field, StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>One of the recipes of a food that staff may have in hand, as they choose it.</summary>
/// <param name="Value">What is kept as entered: the recipe's number.</param>
/// <param name="Title">Which it is.</param>
/// <param name="Detail">How its stock is told from the other's.</param>
public sealed record RecipeChoice(string Value, string Title, string Detail)
{
    /// <summary>What a list shows, and so what a screen reader names it.</summary>
    public override string ToString() => Detail.Length == 0 ? Title : $"{Title}. {Detail}";
}

/// <summary>
/// Which recipe of a food is being packed, asked while stock of more than one may be on hand
/// (D84). None is taken unasked: the newest is a guess that a shelf of older stock makes wrong,
/// and a label of another recipe may leave out an allergen.
/// </summary>
public static class RecipeQuestion
{
    public static CounterQuestion Question { get; } = new("Which recipe", Required: true);

    /// <summary>The recipes to choose from for a label, the oldest first; none where there is nothing to choose.</summary>
    public static IReadOnlyList<RecipeChoice> Choices(Product product, TemplateSpec template, DateTime packDate)
    {
        var day = DateOnly.FromDateTime(packDate);
        if (product.Larder is not { Recipe: null, File: { } file } item || item.On(day) is not { Product: { } id } entry || file.Product(id, out _) is not { } food
            || LarderLabel.Needs.Of(template) is { Front: false, Statements: false, Panel: false })
        {
            return [];
        }

        LarderVersion[] recipes = LarderLabel.OnHand(food, entry, day);
        return recipes.Length < 2 ? [] : [.. recipes.Select((v, i) => new RecipeChoice(Answer(v), Title(v, i == 0), Detail(v, i == 0 ? recipes[1] : null)))];
    }

    /// <summary>The product once for each recipe there is to choose from, as if it had been chosen; once, as it is, where there is nothing to choose.</summary>
    public static IReadOnlyList<(string Recipe, Product Product)> Each(Product product, TemplateSpec template, DateTime packDate) =>
        Choices(product, template, packDate) is { Count: > 0 } choices
            ? [.. choices.Select(c => (c.Value, product.OfRecipe(int.Parse(c.Value, CultureInfo.InvariantCulture))))]
            : [(string.Empty, product)];

    /// <summary>The recipe to show a design with where no one is asked: the newest that may print, else the newest. Null where there is nothing to choose.</summary>
    internal static string? ToShow(Product product, TemplateSpec template, DateTime packDate)
    {
        IReadOnlyList<(string Recipe, Product Product)> each = Each(product, template, packDate);
        return each.Count < 2 ? null : each.LastOrDefault(e => LarderLabel.For(e.Product, template, packDate, null).Holds.Count == 0, each[^1]).Recipe;
    }

    internal static string Answer(LarderVersion recipe) => recipe.Version.ToString(CultureInfo.InvariantCulture);

    private static string Title(LarderVersion recipe, bool first) =>
        recipe.FirstDay is { } day ? string.Create(CultureInfo.InvariantCulture, $"Recipe {recipe.Version}, from {day:MMM d, yyyy}")
        : first ? $"Recipe {recipe.Version}, the older one"
        : $"Recipe {recipe.Version}, first day not known";

    private static string Detail(LarderVersion recipe, LarderVersion? next)
    {
        string marks = string.Join("; ", (recipe.Marks ?? []).Select(m => $"{Mark(m.Kind)} {m.Detail}"));
        string[] said = [recipe.Differs ?? string.Empty, marks.Length == 0 ? string.Empty : $"{marks}."];
        string detail = string.Join(' ', said.Where(s => s.Length > 0));
        return detail.Length > 0 || next is null ? detail : $"Stock made before recipe {next.Version}.";
    }

    private static string Mark(string kind) => kind switch
    {
        "best_by" => "Best by",
        "item_number" => "Item number",
        "lot" => "Lot",
        _ => kind.Replace('_', ' '),
    };
}
