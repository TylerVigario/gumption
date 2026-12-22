namespace Gumption.Station.ViewModels;

/// <summary>
/// Finds font families by what is typed, for the Design screen's family fields. A computer
/// has hundreds of families, and the part of a name a person remembers is seldom its
/// start: "Sans" for Noto Sans, "Cond" for a condensed face, "Light" for a family named
/// for its weight.
/// </summary>
public static class FontSearch
{
    /// <summary>
    /// The families whose names hold every word typed, ignoring case: "sans bold" finds
    /// "Noto Sans Bold" and "Sans Serif Bold". Names that start with what is typed come
    /// first, then names with a word that starts with its first word, then the rest, each
    /// in the order given. With nothing typed, or only the family already chosen, every
    /// family, so the list can be browsed from the face it has.
    /// </summary>
    /// <param name="families">The families to search, in the order to show them.</param>
    /// <param name="typed">What is in the field.</param>
    /// <param name="chosen">The family the face has now.</param>
    public static IReadOnlyList<string> Find(IReadOnlyList<string> families, string typed, string chosen)
    {
        if (ListsEvery(typed, chosen))
        {
            return families;
        }

        string search = typed.Trim();
        string[] words = search.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return [.. families
            .Where(family => words.All(word => family.Contains(word, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(family => Rank(family, search, words[0]))];
    }

    /// <summary>
    /// Which of the families found is marked, the one Enter chooses: browsing, the face's
    /// own family, so the list opens on it; searching, the best match, at the top. -1 for
    /// none, when nothing matches or the face's family is not among them, and Enter keeps
    /// what is typed.
    /// </summary>
    public static int Marked(IReadOnlyList<string> found, string typed, string chosen)
    {
        if (!ListsEvery(typed, chosen))
        {
            return found.Count > 0 ? 0 : -1;
        }

        for (int i = 0; i < found.Count; i++)
        {
            if (string.Equals(found[i], chosen.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    /// Whether the field holds nothing, or the family the face has, as it does when it is
    /// opened: then the list is every family, to browse from the face it has.
    /// </summary>
    public static bool ListsEvery(string typed, string chosen)
    {
        string search = typed.Trim();
        return search.Length == 0 || string.Equals(search, chosen.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>0 for a name that starts with what is typed, 1 for one with a word that starts with its first word, 2 otherwise.</summary>
    private static int Rank(string family, string search, string firstWord)
    {
        if (family.StartsWith(search, StringComparison.OrdinalIgnoreCase))
        {
            return 0;
        }

        return family.Split(' ', StringSplitOptions.RemoveEmptyEntries).Any(word => word.StartsWith(firstWord, StringComparison.OrdinalIgnoreCase)) ? 1 : 2;
    }
}
