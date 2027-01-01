using Gumption.Configuration;
using Gumption.Data;
using Gumption.Typography.Rules;

namespace Gumption.Nutrition;

/// <summary>
/// The package a Nutrition Facts panel goes on, as far as the panel's layout rests on it (D85):
/// the design's, or the product's own in its place. What nobody has measured is null, and then
/// allows nothing that only some packages may have.
/// </summary>
/// <param name="Surface">How much of it can carry labeling.</param>
/// <param name="Space">Its largest unbroken space for a panel.</param>
public sealed record PanelPackage(PackageSurface? Surface, PanelSpace? Space)
{
    private static readonly SmallPackageRules Rules = RulePack.UsFda.NutritionFacts.SmallPackages;

    /// <summary>Whether it is said to have 40 sq in or less, and so may have the short forms, and the small displays where no other fits it.</summary>
    public bool IsSmall => Surface?.SquareInches <= Rules.UpToSquareInches.Value;

    /// <summary>Whether it is said to have less than 12 sq in, and so may have the small displays whatever fits it.</summary>
    public bool IsSmallest => Surface?.SquareInches < Rules.SmallestUnderSquareInches.Value;

    /// <summary>A product's package, or null and why what the product says of it cannot be read.</summary>
    public static PanelPackage? Of(TemplateSpec template, Product product, out string? problem)
    {
        PackageSurface? surface = template.PackageSurface;
        if (product.Get(PackageSurface.Field) is { Length: > 0 } ownSurface && !PackageSurface.TryParse(ownSurface, out surface, out problem))
        {
            problem = $"product field \"{PackageSurface.Field}\": {problem}";
            return null;
        }

        PanelSpace? space = template.PanelSpace;
        if (product.Get(PanelSpace.Field) is { Length: > 0 } ownSpace && !PanelSpace.TryParse(ownSpace, out space, out problem))
        {
            problem = $"product field \"{PanelSpace.Field}\": {problem}";
            return null;
        }

        problem = null;
        return new PanelPackage(surface, space);
    }

    /// <summary>Whether a design has a panel whose layout its package's size may decide.</summary>
    public static bool IsRead(TemplateSpec template) => template.Zones.Any(z => z.Type == ZoneType.NutritionFacts);

    /// <summary>
    /// Why a panel Larder leaves off as a small package's is missing here; null where it is not
    /// one of those, or nothing says this package is larger. The exemption is for "a total surface
    /// area available to bear labeling of less than 12 square inches" (21 CFR 101.9(j)(13)(i)).
    /// </summary>
    internal string? NotSmallest(LarderPanel panel) =>
        panel.Because == LarderPanel.SmallPackage && Surface is not null && !IsSmallest
            ? $"Larder's file leaves the Nutrition Facts panel off as a small package's, which has less than {Rules.SmallestUnderSquareInches.Value:0} sq in to carry labeling (21 CFR 101.9(j)(13)(i)), and this package has {Surface.Description}: correct whichever is wrong"
            : null;

    /// <summary>
    /// What is wrong with a finished panel's display for this package; null for nothing, or for
    /// what nobody has measured. Whoever made the panel chose its display (D22), and may not have
    /// had this package in mind.
    /// </summary>
    public string? Misuse(string? display) =>
        display is PanelDisplays.TabularSmallPackages or PanelDisplays.LinearSmallPackages && Surface is not null && !IsSmall
            ? $"the panel is in {PanelDisplays.NameOf(display)}, which is only for a package with {Rules.UpToSquareInches.Value:0} sq in or less to carry labeling (21 CFR 101.9(j)(13)(ii)(A)), and this one has {Surface.Description}"
            : null;
}
