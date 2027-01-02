namespace Gumption.Rendering;

/// <summary>
/// Code 39, drawn in whole printer dots.
/// </summary>
/// <remarks>
/// <para>
/// Code 39 is what many till scanners already read. It is drawn after rasterising, in
/// dot space, so every narrow bar is exactly the same integer number of dots -- the
/// property a barcode image scaled by a non-integer factor does not have.
/// </para>
/// <para>
/// Each character is nine elements, bar first, alternating bar and space; three of the
/// nine are wide. The table is the standard one, written as nine-bit masks with the
/// first element in the high bit. The tests decode the drawn result with an
/// independent reader rather than re-reading this table.
/// </para>
/// </remarks>
public static class Code39
{
    private const string Alphabet = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ-. $/+%*";

    private static readonly int[] Patterns =
    [
        0x034, 0x121, 0x061, 0x160, 0x031, 0x130, 0x070, 0x025, 0x124, 0x064, // 0-9
        0x109, 0x049, 0x148, 0x019, 0x118, 0x058, 0x00D, 0x10C, 0x04C, 0x01C, // A-J
        0x103, 0x043, 0x142, 0x013, 0x112, 0x052, 0x007, 0x106, 0x046, 0x016, // K-T
        0x181, 0x0C1, 0x1C0, 0x091, 0x190, 0x0D0,                             // U-Z
        0x085, 0x184, 0x0C4, 0x0A8, 0x0A2, 0x08A, 0x02A,                      // - . space $ / + %
        0x094,                                                                // * start/stop
    ];

    /// <summary>The characters Code 39 can carry, excluding the start/stop asterisk.</summary>
    public static bool CanEncode(string data, out char? bad)
    {
        foreach (char c in data)
        {
            int i = Alphabet.IndexOf(char.ToUpperInvariant(c));
            if (i < 0 || c == '*')
            {
                bad = c;
                return false;
            }
        }

        bad = null;
        return true;
    }

    /// <summary>
    /// The elements of <paramref name="data"/> with start and stop characters and
    /// one-narrow inter-character gaps, as (isBar, isWide) pairs.
    /// </summary>
    public static IReadOnlyList<(bool Bar, bool Wide)> Elements(string data)
    {
        if (!CanEncode(data, out char? bad))
        {
            throw new ArgumentException($"'{bad}' cannot be encoded in Code 39", nameof(data));
        }

        string full = "*" + data.ToUpperInvariant() + "*";
        var elements = new List<(bool, bool)>(full.Length * 10);
        for (int ci = 0; ci < full.Length; ci++)
        {
            int pattern = Patterns[Alphabet.IndexOf(full[ci])];
            for (int e = 0; e < 9; e++)
            {
                bool wide = (pattern & (1 << (8 - e))) != 0;
                elements.Add((e % 2 == 0, wide));
            }

            if (ci < full.Length - 1)
            {
                elements.Add((false, false)); // inter-character gap
            }
        }

        return elements;
    }

    /// <summary>Width in dots of the symbol, without quiet zones.</summary>
    public static int SymbolWidth(string data, int narrow, int wide) =>
        Elements(data).Sum(e => e.Wide ? wide : narrow);

    /// <summary>
    /// Draw the symbol with its left edge at <paramref name="x"/>. Returns the width
    /// drawn. Bars span <paramref name="height"/> dots from <paramref name="y"/>.
    /// </summary>
    public static int Draw(Action<int, int, int, int> fill, string data, int x, int y, int height, int narrow, int wide)
    {
        int at = x;
        foreach ((bool bar, bool isWide) in Elements(data))
        {
            int w = isWide ? wide : narrow;
            if (bar)
            {
                fill(at, y, w, height);
            }

            at += w;
        }

        return at - x;
    }

    /// <summary>The pattern table, for the structural tests.</summary>
    internal static IReadOnlyList<int> PatternTable => Patterns;

    internal static string Characters => Alphabet;
}
