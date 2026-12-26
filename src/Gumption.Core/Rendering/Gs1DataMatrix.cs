using Gumption.Fields;
using ZXing.Datamatrix.Encoder;

namespace Gumption.Rendering;

/// <summary>
/// A GS1 DataMatrix: a square Data Matrix ECC 200 that starts with FNC1, which tells a
/// scanner that GS1's fields follow (D35).
/// </summary>
/// <remarks>
/// ZXing.Net 0.16.11 writes one only in its compact mode, which leaves a symbol's last
/// letters running into its padding: a lot of ABC123 reads back as ABC123GR2u. So the
/// characters are put in codewords here, in the symbology's plain mode, a pair of digits to
/// one and any other character to one; the error correction and the placing are ZXing.Net's.
/// </remarks>
internal static class Gs1DataMatrix
{
    private const char Fnc1 = (char)232;
    private const char Pad = (char)129;

    public static bool[,] Encode(string message)
    {
        var codewords = new List<char> { Fnc1 };
        for (int i = 0; i < message.Length; i++)
        {
            if (message[i] == Gs1Barcode.Separator)
            {
                codewords.Add(Fnc1);
            }
            else if (i + 1 < message.Length && char.IsAsciiDigit(message[i]) && char.IsAsciiDigit(message[i + 1]))
            {
                codewords.Add((char)(130 + ((message[i] - '0') * 10) + (message[i + 1] - '0')));
                i++;
            }
            else
            {
                codewords.Add((char)(message[i] + 1));
            }
        }

        SymbolInfo symbol = SymbolInfo.lookup(codewords.Count, SymbolShapeHint.FORCE_SQUARE);

        int capacity = Enumerable.Range(1, symbol.getInterleavedBlockCount()).Sum(symbol.getDataLengthForInterleavedBlock);

        // The first pad is 129; each after it is scrambled by its place, so that padding makes no pattern.
        for (bool first = true; codewords.Count < capacity; first = false)
        {
            int scrambled = Pad + (149 * (codewords.Count + 1) % 253) + 1;
            codewords.Add(first ? Pad : (char)(scrambled <= 254 ? scrambled : scrambled - 254));
        }

        var placement = new DefaultPlacement(
            ErrorCorrection.encodeECC200(string.Concat(codewords), symbol), symbol.getSymbolDataWidth(), symbol.getSymbolDataHeight());
        placement.place();
        return WithFinders(placement, symbol);
    }

    /// <summary>
    /// The data in its regions, each with a solid bar at its left and foot, which a scanner
    /// finds it by, and a broken one at its head and right, which it counts the squares by.
    /// </summary>
    private static bool[,] WithFinders(DefaultPlacement placement, SymbolInfo symbol)
    {
        int width = symbol.matrixWidth + 2, height = symbol.matrixHeight + 2;
        var cells = new bool[symbol.getSymbolWidth(), symbol.getSymbolHeight()];
        for (int y = 0; y < cells.GetLength(1); y++)
        {
            for (int x = 0; x < cells.GetLength(0); x++)
            {
                int inX = x % width, inY = y % height;
                cells[x, y] = inX == 0 || inY == height - 1
                    || (inY == 0 ? inX % 2 == 0
                        : inX == width - 1 ? inY % 2 == 1
                        : placement.getBit(x - (2 * (x / width)) - 1, y - (2 * (y / height)) - 1));
            }
        }

        return cells;
    }
}
