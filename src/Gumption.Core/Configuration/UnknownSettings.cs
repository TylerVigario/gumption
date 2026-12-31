using System.Collections;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Gumption.Configuration;

/// <summary>
/// The settings in a site's files that this Gumption does not know: kept as they were
/// written, so saving a station or a design does not take them away, and named in the
/// configuration's check (D23).
/// </summary>
/// <remarks>
/// <para>
/// A setting is unknown because it is misspelt, or because a newer Gumption wrote it: the
/// stations following a shared site are not all updated at once, and any of them may save.
/// </para>
/// <para>
/// System.Text.Json passes over a member it does not know, unless the type has a property
/// for them. <see cref="Keep"/> gives every settings type one, here rather than in each
/// class, so a type added later cannot be without it.
/// </para>
/// </remarks>
public static class UnknownSettings
{
    /// <summary>A setting this Gumption does not know.</summary>
    /// <param name="Where">Where it is, from the part asked about, such as <c>.products.inclde</c>.</param>
    /// <param name="Meant">The setting there it is probably a misspelling of, or empty.</param>
    public sealed record Unknown(string Where, string Meant);

    /// <summary>An editor's note of which schema a file follows: no setting, and no mistake.</summary>
    private const string Schema = "$schema";

    private static readonly ConditionalWeakTable<object, Dictionary<string, JsonElement>> Kept = [];

    /// <summary>For a contract's modifiers: gives a settings type a place for the members it does not know.</summary>
    public static void Keep(JsonTypeInfo info)
    {
        if (info.Kind != JsonTypeInfoKind.Object || !IsSettings(info.Type))
        {
            return;
        }

        JsonPropertyInfo kept = info.CreateJsonPropertyInfo(typeof(Dictionary<string, JsonElement>), "(unknown settings)");
        kept.IsExtensionData = true;
        kept.Get = settings => Kept.TryGetValue(settings, out Dictionary<string, JsonElement>? unknown) ? unknown : null;
        kept.Set = (settings, unknown) => Kept.AddOrUpdate(settings, (Dictionary<string, JsonElement>)unknown!);
        info.Properties.Add(kept);
    }

    /// <summary>Gives <paramref name="to"/> what <paramref name="from"/> itself has that this Gumption does not know, and nothing else.</summary>
    internal static void Copy(object from, object to)
    {
        if (Kept.TryGetValue(from, out Dictionary<string, JsonElement>? unknown))
        {
            Kept.AddOrUpdate(to, unknown);
        }
        else
        {
            Kept.Remove(to);
        }
    }

    /// <summary>
    /// Every setting in <paramref name="settings"/> and its parts that this Gumption does not
    /// know, each with where it is, as the check names places: a list's items by their id
    /// where they have one, or their place.
    /// </summary>
    /// <param name="settings">A part of the configuration, such as a station.</param>
    /// <param name="except">Settings of <paramref name="settings"/> itself whose parts are not looked into.</param>
    public static IEnumerable<Unknown> In(object settings, params string[] except) => In(settings, string.Empty, except);

    private static IEnumerable<Unknown> In(object? value, string at, string[] except)
    {
        if (value is null or string)
        {
            yield break;
        }

        if (value is IDictionary map)
        {
            foreach (DictionaryEntry entry in map)
            {
                foreach (Unknown unknown in In(entry.Value, $"{at}[{entry.Key}]", []))
                {
                    yield return unknown;
                }
            }

            yield break;
        }

        if (value is IEnumerable list)
        {
            int place = 0;
            foreach (object? item in list)
            {
                foreach (Unknown unknown in In(item, $"{at}[{IdOf(item) ?? $"{place}"}]", []))
                {
                    yield return unknown;
                }

                place++;
            }

            yield break;
        }

        if (!IsSettings(value.GetType()) || ConfigLoader.JsonOptions.GetTypeInfo(value.GetType()) is not { Kind: JsonTypeInfoKind.Object } info)
        {
            yield break;
        }

        JsonPropertyInfo[] known = [.. info.Properties.Where(p => !p.IsExtensionData && p.Get is not null)];
        if (Kept.TryGetValue(value, out Dictionary<string, JsonElement>? kept))
        {
            foreach (string name in kept.Keys.Where(n => n != Schema))
            {
                yield return new Unknown($"{at}.{name}", Nearest(name, known.Select(p => p.Name)));
            }
        }

        foreach (JsonPropertyInfo property in known.Where(p => !except.Contains(p.Name)))
        {
            foreach (Unknown unknown in In(property.Get!(value), $"{at}.{property.Name}", []))
            {
                yield return unknown;
            }
        }
    }

    /// <summary>Whether <paramref name="type"/> is a part of the configuration, and not .NET's own.</summary>
    internal static bool IsSettings(Type type) => type.IsClass && type.Assembly == typeof(LabelConfig).Assembly;

    private static string? IdOf(object? item) => item switch
    {
        ZoneSpec zone => zone.Id,
        StationProfile station => station.Id,
        TemplateSpec template => template.Id,
        StockSpec stock => stock.Id,
        _ => null,
    };

    /// <summary>The one of <paramref name="names"/> a slip or two of the fingers from <paramref name="written"/>, or empty for none.</summary>
    private static string Nearest(string written, IEnumerable<string> names)
    {
        int most = written.Length < 5 ? 1 : 2;
        return names.Select(name => (Name: name, Slips: Slips(written.ToUpperInvariant(), name.ToUpperInvariant())))
            .Where(n => n.Slips <= most)
            .OrderBy(n => n.Slips)
            .Select(n => n.Name)
            .FirstOrDefault(string.Empty);
    }

    /// <summary>How many letters to add, drop or change to make one of the other (Levenshtein's distance).</summary>
    private static int Slips(string a, string b)
    {
        int[] row = [.. Enumerable.Range(0, b.Length + 1)];
        for (int i = 1; i <= a.Length; i++)
        {
            int above = row[0];
            row[0] = i;
            for (int j = 1; j <= b.Length; j++)
            {
                int change = above + (a[i - 1] == b[j - 1] ? 0 : 1);
                above = row[j];
                row[j] = Math.Min(change, Math.Min(row[j], row[j - 1]) + 1);
            }
        }

        return row[^1];
    }
}
