using System.Globalization;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;

namespace Gumption.Typography;

/// <summary>
/// Whether the face a <see cref="FaceSpec"/> resolved to is the face it asked for, judged
/// by what the font says of itself, never by its file's name (D16).
/// </summary>
/// <remarks>
/// <para>
/// WPF never says no: a family string it does not know is read word by word from the end
/// as a style of a shorter family, a weight or width the family lacks takes the nearest,
/// and a bold or italic it lacks is drawn by thickening or slanting another face. Each of
/// those prints in letters that were not measured, or not chosen. So a face passes when:
/// </para>
/// <list type="bullet">
/// <item>it came from the family asked for, by the whole name written, not a shorter one;</item>
/// <item>Windows draws it as it was designed, not thickened or slanted;</item>
/// <item>its designed weight, width and style are those asked for;</item>
/// <item>and, from a <see cref="FontFolder"/>, its file is one of the folder's, unchanged.</item>
/// </list>
/// <para>
/// A file's name is no part of it. Windows treats as installed whatever file its Fonts
/// registry names for a face, and a font copied in from another computer is often registered
/// as "Copy of arialbd.ttf": the face every program there uses for Arial Bold. The rule that
/// a regulated face resolve to a named file refused that face, while it would have passed
/// any face saved as arialbd.ttf.
/// </para>
/// </remarks>
public static class FaceIdentity
{
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");

    /// <summary>
    /// Null when <paramref name="face"/> resolves to the face it names; otherwise what it
    /// resolves to instead, and what to write to get it.
    /// </summary>
    public static string? Check(FaceSpec face)
    {
        if (!face.Typeface.TryGetGlyphTypeface(out GlyphTypeface? gt) || gt is null)
        {
            return $"{face.Family} is not installed";
        }

        if (face.Folder is { } folder && folder.Check(gt.FontUri.LocalPath) is { } changed)
        {
            return changed;
        }

        LanguageSpecificStringDictionary matched = face.Typeface.FontFamily.FamilyNames;
        if (!matched.Values.Any(name => string.Equals(name, face.Family, StringComparison.OrdinalIgnoreCase)))
        {
            string family = matched.TryGetValue(XmlLanguage.GetLanguage("en-us"), out string? english)
                ? english
                : matched.Values.FirstOrDefault() ?? "another family";
            return $"there is no family \"{face.Family}\"; WPF read its last words as a style of \"{family}\" " +
                $"and found {Describe(gt)}. Name the family \"{family}\", with the weight and stretch meant";
        }

        if (gt.StyleSimulations != StyleSimulations.None)
        {
            string how = gt.StyleSimulations switch
            {
                StyleSimulations.BoldSimulation => "thickened to look bold",
                StyleSimulations.ItalicSimulation => "slanted to look italic",
                _ => "thickened and slanted",
            };
            return $"{face.Family} has no {Asked(face)} face here, so its {Name(gt.Win32FaceNames) ?? "nearest"} face " +
                $"({File(gt)}) would be {how}: letters that were not designed, or measured, as they would print";
        }

        if (gt.Weight != face.Weight || gt.Stretch != face.Stretch || gt.Style != FontStyles.Normal)
        {
            return $"{face.Family} has no {Asked(face)} face here; the nearest is {Describe(gt)}. " +
                $"To print in it, set weight {gt.Weight} and stretch {gt.Stretch}";
        }

        return null;
    }

    /// <summary>What a resolved face is, e.g. "Arial Narrow Bold (arialnb.ttf: Bold, Condensed)".</summary>
    public static string Describe(GlyphTypeface gt) =>
        $"{Name(gt.Win32FamilyNames)} {Name(gt.Win32FaceNames)} ({File(gt)}: {gt.Weight}, {gt.Stretch}{(gt.Style == FontStyles.Normal ? string.Empty : $", {gt.Style}")})";

    /// <summary>The face's version as it states it (name ID 5), e.g. "Version 7.07", or null.</summary>
    public static string? Version(GlyphTypeface gt) => Name(gt.VersionStrings)?.Trim();

    private static string Asked(FaceSpec face) =>
        face.Stretch == FontStretches.Normal ? $"{face.Weight}" : $"{face.Weight} {face.Stretch}";

    private static string File(GlyphTypeface gt) => System.IO.Path.GetFileName(gt.FontUri.LocalPath).ToLowerInvariant();

    private static string? Name(IDictionary<CultureInfo, string> names) =>
        names.TryGetValue(English, out string? name) ? name : names.Values.FirstOrDefault();
}
