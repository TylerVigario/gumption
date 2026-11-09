namespace Gumption.Typography;

/// <summary>
/// Synthetic stand-in text for capacity measurement.
/// </summary>
/// <remarks>
/// <para>
/// <b>Made up, and nobody's real data.</b> These strings exist so that a
/// characters-per-square-inch figure is <b>reproducible and has a stated basis</b>: a
/// character count means little without saying what text was measured.
/// </para>
/// <para>
/// Character capacity is not a property of a face and a box alone -- it depends on
/// letter frequency and word length, because wrapping wastes the ragged right edge.
/// Two corpora of different texture are provided so that sensitivity is visible rather
/// than hidden. Treat the spread between them as the error bar on any
/// characters-per-square-inch figure.
/// </para>
/// </remarks>
public static class SampleText
{
    /// <summary>
    /// Long compound words and parentheses, which is what supplier ingredient
    /// statements actually look like. Wraps badly, so it is the pessimistic corpus.
    /// </summary>
    public const string IngredientStyle =
        "Enriched wheat flour (wheat flour, niacin, reduced iron, thiamine mononitrate, " +
        "riboflavin, folic acid), sugar, vegetable shortening (palm oil, soybean oil), " +
        "high fructose corn syrup, dextrose, cultured pasteurized milk, salt, " +
        "leavening (sodium bicarbonate, monocalcium phosphate), natural and artificial " +
        "flavors, soy lecithin, cornstarch, modified food starch, whey protein " +
        "concentrate, nonfat dry milk, partially hydrogenated cottonseed oil, " +
        "caramel color, potassium sorbate, citric acid, xanthan gum, carrageenan, " +
        "disodium phosphate, calcium propionate, tocopherols, annatto extract, " +
        "turmeric oleoresin, paprika oleoresin, ascorbic acid, sodium benzoate, " +
        "maltodextrin, autolyzed yeast extract, hydrolyzed soy protein, " +
        "monosodium glutamate, spices, garlic powder, onion powder, dried parsley, " +
        "sesame seeds, roasted peanuts, almonds, walnuts, pecans, dried cranberries, " +
        "raisins, sunflower kernels, pumpkin seeds, brown sugar, molasses, honey, " +
        "cinnamon, nutmeg, cloves, vanilla extract, water.";

    /// <summary>
    /// Short words, few parentheses. Wraps tightly, so it is the optimistic corpus.
    /// </summary>
    public const string ShortWordStyle =
        "Corn, rice, oats, wheat, rye, salt, sugar, milk, eggs, soy, water, oil, " +
        "yeast, whey, bran, germ, malt, honey, cocoa, cream, butter, cheese, beef, " +
        "pork, lamb, fish, kale, beans, peas, carrot, onion, garlic, basil, thyme, " +
        "sage, mint, dill, cumin, clove, mace, anise, pepper, chili, lemon, lime, " +
        "apple, pear, plum, peach, grape, berry, cherry, date, fig, prune, raisin, " +
        "almond, pecan, walnut, cashew, peanut, sesame, poppy, flax, chia, hemp, " +
        "olive, canola, palm, lard, ghee, agar, gum, starch, flour, meal, grits, " +
        "citric acid, baking soda, sea salt, cane sugar, corn syrup, rice flour.";

    /// <summary>
    /// The pessimistic and optimistic corpora, in that order.
    /// </summary>
    public static IReadOnlyList<(string Label, string Text)> All { get; } =
    [
        ("ingredient-style (long words)", IngredientStyle),
        ("short-word style", ShortWordStyle),
    ];

    /// <summary>
    /// Truncate to at most <paramref name="maxChars"/>, cutting at a word boundary so
    /// the result is not a half word that wraps unrepresentatively.
    /// </summary>
    public static string TruncateOnWord(string text, int maxChars)
    {
        ArgumentNullException.ThrowIfNull(text);

        if (maxChars <= 0)
        {
            return string.Empty;
        }

        if (maxChars >= text.Length)
        {
            return text;
        }

        int cut = text.LastIndexOf(' ', Math.Min(maxChars, text.Length - 1));
        return cut <= 0 ? text[..maxChars] : text[..cut];
    }

    /// <summary>
    /// Repeat the corpus until it is at least <paramref name="minChars"/> long, so
    /// capacities larger than one corpus can still be measured.
    /// </summary>
    public static string Extend(string text, int minChars)
    {
        if (text.Length >= minChars)
        {
            return text;
        }

        var sb = new System.Text.StringBuilder(minChars + text.Length);
        while (sb.Length < minChars)
        {
            if (sb.Length > 0)
            {
                sb.Append(' ');
            }

            sb.Append(text);
        }

        return sb.ToString();
    }
}
