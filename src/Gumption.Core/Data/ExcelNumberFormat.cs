using System.Globalization;
using System.Text;

namespace Gumption.Data;

/// <summary>
/// What one cell of a workbook reads as: its text, or <see cref="TextEncodings.Unreadable"/>
/// with why, for a value that cannot be told. A label that needs such a cell is refused.
/// </summary>
internal readonly record struct ExcelText(string Text, string? Problem = null)
{
    public static ExcelText Unread(string why) => new(TextEncodings.Unreadable.ToString(), why);
}

/// <summary>
/// A cell's number format, read as far as its number needs: a workbook keeps the number and
/// the format apart, and the person who typed a price sees only the two together (D32).
/// </summary>
/// <remarks>
/// <para>
/// A number reads as it is shown, rounded to the places shown and with the zeros shown
/// before it, but written plainly: without its currency sign, its thousands separators or
/// its colour, a minus sign for one shown in parentheses. So a price shown as $1,234.50 is
/// 1234.50, and an item number shown as 00042 is 00042. Any other text a format puts with
/// a number is part of what is shown, and kept: <c>8.0 oz</c>, <c>555-123-4567</c>.
/// </para>
/// <para>
/// Rounding is Excel's: a half goes away from zero, on the number's first 15 digits, which
/// are all Excel keeps. 2.675 to the cent is 2.68, which rounding the stored binary number
/// makes 2.67.
/// </para>
/// <para>
/// A date reads as <c>2026-12-25</c> whatever its format, since the commonest format shows
/// one date differently on two computers.
/// </para>
/// </remarks>
internal sealed class ExcelNumberFormat
{
    /// <summary>The first number of more than the 15 digits Excel keeps of one.</summary>
    private const decimal TooLong = 1_000_000_000_000_000m;

    /// <summary>1 March 1900, before which a date is likelier a number in a date's format; Excel's calendar also has a 29 February 1900.</summary>
    private const decimal FirstDate = 61;

    /// <summary>The day after 31 December 9999, the last Excel has.</summary>
    private const decimal PastDates = 2_958_466;

    private const string NoSuchDate = "a number in a date's format that is no date";

    private readonly List<Section> _sections = [];

    private ExcelNumberFormat(string code)
    {
        Code = code;
        Parse(code);
        _sections.RemoveAll(s => s.Kind == SectionKind.Text);
    }

    /// <summary>The format as the workbook writes it.</summary>
    public string Code { get; }

    public static ExcelNumberFormat General { get; } = new("General");

    public static ExcelNumberFormat Of(string code) => new(code);

    /// <summary>
    /// The format a workbook names by number alone: those ECMA-376 lists (Part 1, 18.8.30),
    /// and the currency ones, 5 to 8 and 41 to 44, which it leaves to the workbook and whose
    /// sign, the only thing that differs, is not read. Null for another, such as the date
    /// formats of one language.
    /// </summary>
    public static ExcelNumberFormat? BuiltIn(int id) => id switch
    {
        0 => General,
        1 => Of("0"),
        2 => Of("0.00"),
        3 or 37 or 38 or 41 or 42 => Of("#,##0"),
        4 or 39 or 40 or 43 or 44 => Of("#,##0.00"),
        5 or 6 => Of("#,##0"),
        7 or 8 => Of("#,##0.00"),
        9 => Of("0%"),
        10 => Of("0.00%"),
        11 => Of("0.00E+00"),
        12 => Of("# ?/?"),
        13 => Of("# ??/??"),
        14 => Of("mm-dd-yy"),
        15 => Of("d-mmm-yy"),
        16 => Of("d-mmm"),
        17 => Of("mmm-yy"),
        18 => Of("h:mm AM/PM"),
        19 => Of("h:mm:ss AM/PM"),
        20 => Of("h:mm"),
        21 => Of("h:mm:ss"),
        22 => Of("m/d/yy h:mm"),
        45 => Of("mm:ss"),
        46 => Of("[h]:mm:ss"),
        47 => Of("mmss.0"),
        48 => Of("##0.0E+0"),
        49 => Of("@"),
        _ => null,
    };

    /// <summary>What a cell holding <paramref name="value"/> reads as, its dates counted from 1904 or from 1900.</summary>
    public ExcelText Read(double value, bool from1904)
    {
        if (!double.IsFinite(value) || Math.Abs(value) >= (double)TooLong)
        {
            return ExcelText.Unread("a number of more than 15 digits, and Excel makes every digit after the 15th a 0: format the cells as Text and enter them again");
        }

        decimal number = decimal.Parse(value.ToString("E14", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture);
        if (_sections.Any(s => s.Conditional))
        {
            return Unsupported();
        }

        Section? section = number switch
        {
            < 0 when _sections.Count > 1 => _sections[1],
            0 when _sections.Count > 2 => _sections[2],
            _ => _sections.FirstOrDefault(),
        };
        return section?.Kind switch
        {
            null or SectionKind.General when section is null || section.Tokens.Count == 1 => new ExcelText(Plain(number)),
            SectionKind.Date => ReadDate(number, section!, from1904),
            SectionKind.Scientific => Scientific(number, section!),
            SectionKind.Unsupported => Unsupported(),
            _ => Shown(number, section!, ownSign: number < 0 && _sections.Count > 1),
        };
    }

    /// <summary>What a cell holding the date <paramref name="value"/> itself reads as, as a strict workbook writes one.</summary>
    public ExcelText Read(DateTime value)
    {
        (bool date, bool time) = _sections.FirstOrDefault() is { Kind: SectionKind.Date } section
            ? (section.HasDate, section.HasTime)
            : (true, value.TimeOfDay != TimeSpan.Zero);
        return date && value < new DateTime(1900, 3, 1) ? ExcelText.Unread(NoSuchDate) : new ExcelText(DateText(value, date, time));
    }

    private ExcelText Unsupported() => ExcelText.Unread($"a number in a format Gumption does not read, {Code}: format the cells as Number or as Text");

    private static string Plain(decimal number) => number.ToString("0.############################", CultureInfo.InvariantCulture);

    /// <summary>
    /// A number in powers of ten. Excel gives a code such as 12E4 this format, and keeps
    /// 120000: shown as 1.20E+05 it holds nothing more than is shown, and what was typed
    /// cannot be told. Excel for the web also gives it to any number of 12 digits or more,
    /// such as a UPC: shown as 3.60E+10 it holds all its digits, and they are read.
    /// </summary>
    private static ExcelText Scientific(decimal number, Section section)
    {
        int shown = section.Tokens.TakeWhile(t => t.Kind != TokenKind.Exponent).Count(t => t.Kind == TokenKind.Digit);
        string rounded = ((double)number).ToString("E" + Math.Max(shown - 1, 0), CultureInfo.InvariantCulture);
        return number != 0 && decimal.Parse(rounded, NumberStyles.Float, CultureInfo.InvariantCulture) == number
            ? ExcelText.Unread("a number in the Scientific format, which Excel gives a code such as 12E4: format the cells as Text and enter them again, or as Number if they are numbers")
            : new ExcelText(Plain(number));
    }

    private static ExcelText ReadDate(decimal number, Section section, bool from1904)
    {
        if (number < (section.HasDate && !from1904 ? FirstDate : 0) || number >= PastDates)
        {
            return ExcelText.Unread(NoSuchDate);
        }

        DateTime start = from1904 ? new DateTime(1904, 1, 1) : new DateTime(1899, 12, 30);
        DateTime value = section.HasTime
            ? start.AddSeconds((double)decimal.Round(number * 86_400, 0, MidpointRounding.AwayFromZero))
            : start.AddDays((double)decimal.Floor(number));
        return new ExcelText(DateText(value, section.HasDate, section.HasTime));
    }

    private static string DateText(DateTime value, bool date, bool time)
    {
        string clock = value.Second == 0 ? "HH:mm" : "HH:mm:ss";
        return value.ToString(date && time ? $"yyyy-MM-dd {clock}" : date ? "yyyy-MM-dd" : clock, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// The number as <paramref name="section"/> shows it, plainly unless the section puts
    /// text of its own with it. <paramref name="ownSign"/>: the section is for numbers below
    /// zero, so it shows their sign itself, in its own way.
    /// </summary>
    private ExcelText Shown(decimal number, Section section, bool ownSign)
    {
        List<Token> tokens = section.Tokens;
        if (tokens.Count == 0)
        {
            return new ExcelText(string.Empty); // the format hides it
        }

        var shown = new StringBuilder();
        var plain = new StringBuilder();
        decimal size = Math.Abs(number);
        if (section.Kind == SectionKind.General)
        {
            foreach (Token token in tokens)
            {
                shown.Append(token.Kind == TokenKind.General ? Plain(size) : token.Text);
            }

            plain.Append(Plain(size));
        }
        else
        {
            foreach (Token _ in tokens.Where(t => t.Kind == TokenKind.Percent))
            {
                size *= 100;
            }

            int point = tokens.FindIndex(t => t.Kind == TokenKind.Point);
            List<Token> whole = point < 0 ? tokens : tokens[..point];
            List<Token> after = point < 0 ? [] : tokens[(point + 1)..];
            int places = after.Count(t => t.Kind == TokenKind.Digit);
            if (places > 28)
            {
                return Unsupported();
            }

            if (whole.Concat(after).All(t => t.Kind != TokenKind.Digit) && !section.HasText && number != 0)
            {
                return Unsupported(); // a sign alone, for a number that is not zero
            }

            size = decimal.Round(size, places, MidpointRounding.AwayFromZero);
            string[] digits = size.ToString("F" + places, CultureInfo.InvariantCulture).Split('.');
            Whole(whole, digits[0] == "0" ? string.Empty : digits[0], shown, plain);
            Fraction(after, digits.Length > 1 ? digits[1] : string.Empty, shown, plain);
        }

        // A number below zero that rounds to it is shown as zero, with no sign.
        string text = plain.Length == 0 || plain[0] == '.' ? "0" + plain : plain.ToString();
        string sign = number < 0 && text.Any(c => c is >= '1' and <= '9') ? "-" : string.Empty;
        return new ExcelText(section.HasText ? ((ownSign ? string.Empty : sign) + shown).Trim() : sign + text);
    }

    /// <summary>The digits before the point, laid into their places from the right; the first place takes all that are left.</summary>
    private static void Whole(List<Token> tokens, string digits, StringBuilder shown, StringBuilder plain)
    {
        int places = tokens.Count(t => t.Kind == TokenKind.Digit);
        bool grouped = tokens.Any(t => t.Kind == TokenKind.Comma);
        int left = digits.Length;
        int written = 0;

        void Write(char digit)
        {
            if (grouped && written > 0 && written % 3 == 0)
            {
                shown.Insert(0, ',');
            }

            shown.Insert(0, digit);
            plain.Insert(0, digit);
            written++;
        }

        void WriteRest()
        {
            while (left > 0)
            {
                Write(digits[--left]);
            }
        }

        if (places == 0)
        {
            WriteRest(); // .00 shows what comes before its point all the same
        }

        for (int i = tokens.Count - 1; i >= 0; i--)
        {
            Token token = tokens[i];
            if (token.Kind != TokenKind.Digit)
            {
                shown.Insert(0, token.Kind == TokenKind.Comma ? string.Empty : token.Text);
                continue;
            }

            if (left > 0)
            {
                Write(digits[--left]);
            }
            else if (token.Text == "0")
            {
                Write('0');
            }

            if (--places == 0)
            {
                WriteRest();
            }
        }
    }

    /// <summary>The digits after the point, without the last zeros where the format shows none, or the point when no digit follows it.</summary>
    private static void Fraction(List<Token> tokens, string digits, StringBuilder shown, StringBuilder plain)
    {
        string places = string.Concat(tokens.Where(t => t.Kind == TokenKind.Digit).Select(t => t.Text));
        int kept = digits.Length;
        while (kept > 0 && places[kept - 1] != '0' && digits[kept - 1] == '0')
        {
            kept--;
        }

        if (kept > 0)
        {
            shown.Append('.');
            plain.Append('.').Append(digits.AsSpan(0, kept));
        }

        int at = 0;
        foreach (Token token in tokens)
        {
            if (token.Kind != TokenKind.Digit)
            {
                shown.Append(token.Text);
            }
            else if (at++ < kept)
            {
                shown.Append(digits[at - 1]);
            }
        }
    }

    /// <summary>The format's sections, for numbers above zero, below it, at it, and for text, each what it shows in order.</summary>
    private void Parse(string code)
    {
        var tokens = new List<Token>();
        for (int i = 0; i < code.Length; i++)
        {
            char c = code[i];
            string rest = code[i..];
            switch (c)
            {
                case ';':
                    _sections.Add(new Section(tokens));
                    tokens = [];
                    break;
                case '"':
                    int close = code.IndexOf('"', i + 1);
                    close = close < 0 ? code.Length : close;
                    tokens.Add(new Token(TokenKind.Literal, code[(i + 1)..close]));
                    i = close;
                    break;
                case '\\' when i + 1 < code.Length:
                    tokens.Add(new Token(TokenKind.Literal, code[++i].ToString()));
                    break;
                case '_' or '*':
                    i++; // a space the width of the next character, or it repeated to fill the cell
                    break;
                case '[':
                    int end = code.IndexOf(']', i);
                    end = end < 0 ? code.Length : end;
                    if (Bracket(code[(i + 1)..end]) is { } token)
                    {
                        tokens.Add(token);
                    }

                    i = end;
                    break;
                case '0' or '#' or '?':
                    tokens.Add(new Token(TokenKind.Digit, c.ToString()));
                    break;
                case '.':
                    tokens.Add(new Token(TokenKind.Point, "."));
                    break;
                case ',':
                    tokens.Add(new Token(TokenKind.Comma, ","));
                    break;
                case '%':
                    tokens.Add(new Token(TokenKind.Percent, "%"));
                    break;
                case '@':
                    tokens.Add(new Token(TokenKind.Text, "@"));
                    break;
                case '/':
                    tokens.Add(new Token(TokenKind.Slash, "/"));
                    break;
                case 'E' or 'e' when i + 1 < code.Length && code[i + 1] is '+' or '-':
                    tokens.Add(new Token(TokenKind.Exponent, "E"));
                    i++;
                    break;
                default:
                    if (rest.StartsWith("General", StringComparison.OrdinalIgnoreCase))
                    {
                        tokens.Add(new Token(TokenKind.General, "General"));
                        i += "General".Length - 1;
                    }
                    else if (rest.StartsWith("AM/PM", StringComparison.OrdinalIgnoreCase) || rest.StartsWith("A/P", StringComparison.OrdinalIgnoreCase))
                    {
                        tokens.Add(new Token(TokenKind.Date, "h"));
                        i += rest.StartsWith("AM", StringComparison.OrdinalIgnoreCase) ? 4 : 2;
                    }
                    else
                    {
                        char letter = char.ToLowerInvariant(c);
                        tokens.Add(letter switch
                        {
                            'y' or 'm' or 'd' or 'h' or 's' => new Token(TokenKind.Date, letter.ToString()),
                            'b' or 'e' or 'g' => new Token(TokenKind.Era, letter.ToString()),
                            _ => new Token(TokenKind.Literal, c.ToString()),
                        });
                    }

                    break;
            }
        }

        _sections.Add(new Section(tokens));
    }

    /// <summary>What a bracket means: a currency, which is not read; a colour or a language, which say nothing of the number (null); or what is not supported.</summary>
    private static Token? Bracket(string inside)
    {
        if (inside.StartsWith('$'))
        {
            return null;
        }

        if (inside.Length > 0 && inside.All(c => char.ToLowerInvariant(c) is 'h' or 'm' or 's'))
        {
            return new Token(TokenKind.Unsupported, inside); // hours past 24
        }

        if (inside.StartsWith('<') || inside.StartsWith('>') || inside.StartsWith('='))
        {
            return new Token(TokenKind.Condition, inside);
        }

        return inside.ToUpperInvariant() is "BLACK" or "BLUE" or "CYAN" or "GREEN" or "MAGENTA" or "RED" or "WHITE" or "YELLOW"
            || inside.StartsWith("Color", StringComparison.OrdinalIgnoreCase)
            ? null
            : new Token(TokenKind.Unsupported, inside);
    }

    private enum TokenKind
    {
        /// <summary>A place for a digit: 0, # or ?.</summary>
        Digit,
        Point,
        Comma,
        Percent,
        Literal,
        General,

        /// <summary>The text of a text cell, @.</summary>
        Text,

        /// <summary>A part of a date or a time: y, m, d, h or s.</summary>
        Date,

        /// <summary>A part of a year in another calendar.</summary>
        Era,
        Exponent,
        Slash,
        Condition,
        Unsupported,
    }

    private readonly record struct Token(TokenKind Kind, string Text);

    private enum SectionKind
    {
        Number,
        General,
        Date,
        Scientific,
        Text,
        Unsupported,
    }

    private sealed class Section
    {
        /// <summary>
        /// Currencies written in letters, which Excel's own currency formats put with a number
        /// as they would any text: <c>#,##0.00 "zł"</c> is its format for a price in Poland.
        /// Matched exactly, since <c>Ft</c> is a currency and <c>ft</c> a length.
        /// </summary>
        private static readonly HashSet<string> Currencies = new(StringComparer.Ordinal)
        {
            "USD", "US$", "CAD", "CA$", "C$", "AUD", "A$", "NZD", "NZ$", "EUR", "GBP", "CHF", "Fr.", "SFr.", "MXN", "R$",
            "kr", "kr.", "DKK", "NOK", "SEK", "ISK", "zł", "PLN", "Kč", "CZK", "Ft", "HUF", "lei", "RON", "лв.", "BGN",
            "RM", "Rp", "Rs", "Rs.", "INR", "руб.", "грн.", "TL", "KM", "din.", "RSD",
        };

        public Section(List<Token> tokens)
        {
            Tokens = tokens;
            bool Has(TokenKind kind) => tokens.Any(t => t.Kind == kind);
            bool Part(string letter) => tokens.Any(t => t.Kind == TokenKind.Date && t.Text == letter);

            Conditional = Has(TokenKind.Condition);
            HasTime = Part("h") || Part("s");
            HasDate = Part("y") || Part("d") || (Part("m") && !HasTime);
            Kind = Has(TokenKind.Unsupported) ? SectionKind.Unsupported
                : Has(TokenKind.Date) ? SectionKind.Date
                : Has(TokenKind.Era) || Has(TokenKind.Slash) || Scaled(tokens) ? SectionKind.Unsupported
                : Has(TokenKind.Exponent) ? SectionKind.Scientific
                : Has(TokenKind.Text) ? SectionKind.Text
                : Has(TokenKind.General) ? SectionKind.General
                : SectionKind.Number;

            int first = tokens.FindIndex(t => t.Kind == TokenKind.Digit);
            int last = tokens.FindLastIndex(t => t.Kind == TokenKind.Digit);
            HasText = tokens.Where((t, i) => t.Kind == TokenKind.Percent || (t.Kind == TokenKind.Literal && ((i > first && i < last) || !(t.Text.All(OfANumber) || Currencies.Contains(t.Text.Trim()))))).Any();
        }

        public List<Token> Tokens { get; }

        public SectionKind Kind { get; }

        public bool Conditional { get; }

        public bool HasDate { get; }

        public bool HasTime { get; }

        /// <summary>Whether it shows text that is not a number's own: a unit, a word, a percent sign, or a dash between digits.</summary>
        public bool HasText { get; }

        /// <summary>A currency sign, a sign, parentheses or space, which a plain number is written without.</summary>
        private static bool OfANumber(char c) =>
            c is '-' or '+' or '(' or ')' || char.IsWhiteSpace(c) || char.GetUnicodeCategory(c) == UnicodeCategory.CurrencySymbol;

        /// <summary>Whether a comma after the last digit before the point, or after it, shows the number in thousands.</summary>
        private static bool Scaled(List<Token> tokens)
        {
            int point = tokens.FindIndex(t => t.Kind == TokenKind.Point);
            int end = point < 0 ? tokens.Count : point;
            int lastWhole = tokens[..end].FindLastIndex(t => t.Kind == TokenKind.Digit);
            return tokens.Where((t, i) => t.Kind == TokenKind.Comma && (i > end || (lastWhole >= 0 && i > lastWhole))).Any();
        }
    }
}
