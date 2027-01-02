using Gumption.Configuration;
using Gumption.Data;
using Gumption.Nutrition;

namespace Gumption.Fields;

/// <summary>
/// The sizes of the package one label goes on, from whoever gives them (D87): Larder's of the
/// item, else the product's own field, else the design's.
/// </summary>
/// <remarks>
/// Larder's and the product's own are of one package, so the two have to agree, as far as the
/// law tells their sizes apart. The design's is the largest package it goes on, which a smaller
/// one is no argument with, and a larger one is. A label whose sizes do not agree is refused:
/// one of them is of another package, and its letters or its panel may be for that one.
/// </remarks>
internal static class PackageSizes
{
    private delegate bool Reader<T>(string text, out T? size, out string? error) where T : class;

    /// <summary>The front of the package, which sets how tall a net quantity's letters are (D79); null where nobody gives it, and where <paramref name="problem"/> says what is wrong.</summary>
    public static PackageFront? Front(TemplateSpec template, Product product, out string? problem) =>
        Of(
            "the front of this package",
            "21 CFR 101.7(i)",
            product.OfLarder?.Package?.FrontSquareInches,
            (PackageFront.Field, product.Get(PackageFront.Field)),
            template.PackageFront,
            PackageFront.TryParse,
            LetterMinimum.InchesOn,
            front => front.Description,
            out problem);

    /// <summary>How much of the package can carry labeling, which a panel's layout rests on (D85); null as <see cref="Front"/> is.</summary>
    public static PackageSurface? Surface(TemplateSpec template, Product product, out string? problem) =>
        Of(
            "the surface of this package that can carry labeling",
            "21 CFR 101.9(j)(13)",
            product.OfLarder?.Package?.LabelingSquareInches,
            (PackageSurface.Field, product.Get(PackageSurface.Field)),
            template.PackageSurface,
            PackageSurface.TryParse,
            surface => new PanelPackage(surface, null) is var package && package.IsSmallest ? 0 : package.IsSmall ? 1 : 2,
            surface => surface.Description,
            out problem);

    /// <param name="what">What is measured, as it is said to a person.</param>
    /// <param name="larder">Larder's figure for the item, in square inches; null for one nobody has measured.</param>
    /// <param name="own">The product's field, and what it holds.</param>
    /// <param name="side">Where a size falls among the law's limits: higher for a larger package, and the same for two the law treats alike.</param>
    private static T? Of<T>(
        string what, string cite, string? larder, (string Field, string Text) own, T? ofDesign, Reader<T> read, Func<T, double> side, Func<T, string> say, out string? problem)
        where T : class
    {
        problem = null;
        T? ofProduct = null;
        if (own.Text.Length > 0 && !read(own.Text, out ofProduct, out string? unread))
        {
            problem = $"product field \"{own.Field}\": {unread}";
            return null;
        }

        if (larder is null)
        {
            return ofProduct ?? ofDesign;
        }

        if (!read($"{larder} sq in", out T? size, out _))
        {
            problem = $"Larder's file has {what} as \"{larder}\", which is no area in square inches: correct it in Larder";
            return null;
        }

        string? other =
            ofProduct is not null ? (side(size!) != side(ofProduct) ? $"the product's {own.Field} is {say(ofProduct)}" : null)
            : ofDesign is not null && side(size!) > side(ofDesign) ? $"this design is for one of up to {say(ofDesign)}"
            : null;
        if (other is not null)
        {
            problem = $"Larder's file has {what} as {say(size!)}, and {other}. The law treats the two differently ({cite}): {(ofProduct is null ? "choose another design, or correct" : "correct")} whichever is wrong";
            return null;
        }

        return size;
    }
}
