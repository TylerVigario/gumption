using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Gumption.Nutrition;
using Gumption.Typography;
using Gumption.Typography.Rules;

namespace Gumption.Rendering;

/// <summary>
/// Lays out a finished Nutrition Facts panel in the display it names, at the printer's
/// resolution (D22): the standard vertical display, 21 CFR 101.9(d)(12), with its side-by-side
/// sample's vitamins and minerals two to a line and the simplified format drawn as it is, and
/// the vertical dual columns of (e)(5) and (e)(6)(i); the tabular displays, (d)(11)(iii) and (j)(13)(ii)(A)(1), and the tabular dual columns, (e)(6)(ii); the
/// aggregate display, (d)(13)(ii); or the linear display, (j)(13)(ii)(A)(2).
/// </summary>
/// <remarks>
/// <para>
/// <b>Type.</b> Each part prints at the size 101.9 sets for it in that display, raised where
/// that size would put its letters under 101.2(c)'s 1/16" in its face, and rounded up to whole
/// printer dots. The heading is no smaller than any other type but the calories figure; in
/// the vertical display it is set the panel's full width unless that does not fit. Nothing is
/// ever made smaller to fit: a panel that does not fit its element is refused, and says what
/// it needs.
/// </para>
/// <para>
/// <b>Rules.</b> The bars, hairlines and box are drawn in whole printer dots, at least one, so
/// a 1/4 point hairline, 0.7 of a dot at 203 dpi, prints as one dot rather than none.
/// </para>
/// </remarks>
internal static class PanelDrawer
{
    private const double DiuPerPoint = 96.0 / 72.0;

    /// <summary>Letters reaching above the capitals and below the baseline, to keep type clear of the rules.</summary>
    private const string Probe = "Hbdfghjklpqy()";

    /// <summary>Between the vitamins and minerals on one line of a tabular display, as its samples set them.</summary>
    private const string Bullet = " \u2022 ";

    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

    private static double Pt(double points) => points * DiuPerPoint;

    /// <summary>A panel laid out: its text and its rules, in DIU, and the smallest type in it.</summary>
    internal sealed record Layout(
        IReadOnlyList<(FormattedText Text, Point Origin)> Texts,
        IReadOnlyList<Rect> Rules,
        Points SmallestSize,
        Points SmallestFloor,
        double Height);

    /// <summary>What a panel says, line by line as it is laid out: "Total Fat 14g 18%."</summary>
    internal static string Words(Layout layout)
    {
        var lines = new List<List<(FormattedText Text, Point Origin)>>();
        double at = double.NaN;
        foreach ((FormattedText Text, Point Origin) part in layout.Texts.OrderBy(t => t.Origin.Y + t.Text.Baseline))
        {
            double baseline = part.Origin.Y + part.Text.Baseline;
            if (!(Math.Abs(baseline - at) < 1))
            {
                lines.Add([]);
                at = baseline;
            }

            lines[^1].Add(part);
        }

        return string.Join(' ', lines.Select(line => LabelRender.Sentence(string.Join(' ', line.OrderBy(p => p.Origin.X).Select(p => p.Text.Text)))));
    }

    public static (Layout? Layout, string? Refusal) Lay(
        NutritionPanel panel, FaceMetrics regular, FaceMetrics bold, Rect box, int dpi, PanelGraphicsRules graphics) =>
        Lay(panel, regular, bold, box, dpi, graphics, out _);

    /// <param name="height">The least height the panel could print in, as wide as the element, whether or not it fits. Null where it could not be laid out at all.</param>
    public static (Layout? Layout, string? Refusal) Lay(
        NutritionPanel panel, FaceMetrics regular, FaceMetrics bold, Rect box, int dpi, PanelGraphicsRules graphics, out double? height)
    {
        (Layout? layout, string? refusal) = Build(panel, regular, bold, box, dpi, graphics, out Layout? shorter);
        height = (shorter ?? layout)?.Height;
        if (layout is not null && layout.Height > box.Height + 0.01)
        {
            return (null,
                $"the Nutrition Facts panel needs {layout.Height / 96:0.000}\" of height at its smallest lawful type, " +
                $"and the element is {box.Height / 96:0.000}\"; make the element taller or wider");
        }

        return (layout, refusal);
    }

    /// <param name="shorter">The same panel in less height, where its heading was set larger than it must be.</param>
    private static (Layout?, string?) Build(
        NutritionPanel panel, FaceMetrics regular, FaceMetrics bold, Rect box, int dpi, PanelGraphicsRules graphics, out Layout? shorter)
    {
        shorter = null;
        if (PanelDisplays.IsTabular(panel.Display!))
        {
            return new Tabular(panel, regular, bold, box, dpi, graphics).Build();
        }

        if (panel.Display == PanelDisplays.TabularDualColumn)
        {
            return new TabularColumns(panel, regular, bold, box, dpi, graphics).Build();
        }

        if (panel.Display == PanelDisplays.Aggregate)
        {
            return new AggregateColumns(panel, regular, bold, box, dpi, graphics).Build();
        }

        if (panel.Display == PanelDisplays.LinearSmallPackages)
        {
            return new Linear(panel, regular, bold, box, dpi, graphics).Build();
        }

        bool fullWidth = RulePack.UsFda.NutritionFacts.Displays[panel.Display!].FullWidthHeading;
        var vertical = new Vertical(panel, regular, bold, box, dpi, graphics, fullWidth);
        (Layout? layout, string? refusal) = vertical.Build();
        if (layout is null || !vertical.HeadingWasWidened)
        {
            return (layout, refusal);
        }

        // "Unless impractical": a heading set full width that leaves no room for the rest is.
        (shorter, string? shorterRefusal) = new Vertical(panel, regular, bold, box, dpi, graphics, fullWidthHeading: false).Build();
        return layout.Height > box.Height + 0.01 ? (shorter, shorterRefusal) : (layout, refusal);
    }

    /// <summary>What the displays share: the sizes, the faces, the measures and the rules.</summary>
    private abstract class Builder(NutritionPanel panel, FaceMetrics regular, FaceMetrics bold, Rect box, int dpi, PanelGraphicsRules graphics)
    {
        private readonly Dictionary<(FaceMetrics, LetterCase), double> _floors = [];
        private readonly Dictionary<(Typeface, double), (double Above, double Below)> _ink = [];
        private double _smallest = double.MaxValue;
        private double _smallestFloor;

        protected NutritionPanel Panel { get; } = panel;

        protected FaceMetrics Regular { get; } = regular;

        protected FaceMetrics BoldFace { get; } = bold;

        protected Rect Box { get; } = box;

        protected int Dpi { get; } = dpi;

        protected PanelGraphicsRules Graphics { get; } = graphics;

        protected NutritionFactsRules Law { get; } = RulePack.UsFda.NutritionFacts;

        protected DisplayRules Display => Law.Displays[Panel.Display!];

        /// <summary>The inside of the box and its clearance.</summary>
        protected double Left => Box.X + Snap(Graphics.BoxPoints.Value) + Pt(Graphics.BoxClearancePoints.Value);

        protected double Top => Box.Y + Snap(Graphics.BoxPoints.Value) + Pt(Graphics.BoxClearancePoints.Value);

        protected double Width => Box.Width - (2 * (Snap(Graphics.BoxPoints.Value) + Pt(Graphics.BoxClearancePoints.Value)));

        protected double Right => Left + Width;

        protected double Clearance => Pt(Graphics.RuleClearancePoints.Value);

        protected double FootClearance => Pt(Graphics.FootnoteRuleClearancePoints.Value);

        protected double Leading => Pt(Law.LeadingPoints.Value);

        protected double NutrientLeading => Pt(Law.NutrientLeadingPoints.Value);

        public abstract (Layout? Layout, string? Refusal) Build();

        protected FaceMetrics F(string part) => Law.IsBold(part) ? BoldFace : Regular;

        /// <summary>Every nutrient's, vitamin's and mineral's text, in its face, for their one size.</summary>
        protected (FaceMetrics, string)[] NutrientTexts()
        {
            var texts = new List<(FaceMetrics, string)>();
            foreach (PanelRow row in Panel.Nutrients)
            {
                texts.Add((row.Level == 0 ? F("unindentedNutrientNames") : Regular, row.Name!));
                texts.Add((Regular, row.Amount ?? string.Empty));
                texts.Add((F("nutrientDailyValues"), row.DailyValue ?? string.Empty));
                foreach (PanelValue value in row.Values ?? [])
                {
                    texts.AddRange([(Regular, value.Amount ?? string.Empty), (F("nutrientDailyValues"), value.DailyValue ?? string.Empty)]);
                }
            }

            foreach (PanelRow row in Panel.VitaminsAndMinerals)
            {
                texts.AddRange([(Regular, row.Name!), (Regular, row.Amount ?? string.Empty), (Regular, row.DailyValue ?? string.Empty)]);
                foreach (PanelValue value in row.Values ?? [])
                {
                    texts.AddRange([(Regular, value.Amount ?? string.Empty), (Regular, value.DailyValue ?? string.Empty)]);
                }
            }

            return [.. texts];
        }

        /// <summary>A nutrient's name and amount, its name bold where it is not indented; its daily value; and its indent.</summary>
        protected (FormattedText Name, FormattedText? DailyValue, double Indent) Row(PanelRow row, bool vitamin, double size)
        {
            string left = row.Amount is { Length: > 0 } amount ? $"{row.Name} {amount}" : row.Name!;
            FormattedText text = Text(left, Regular, size);
            Typeface name = (!vitamin && row.Level == 0 ? F("unindentedNutrientNames") : Regular).Face.Typeface;
            text.SetFontTypeface(name, 0, row.Name!.Length);
            Typeface dailyValue = (vitamin ? Regular : F("nutrientDailyValues")).Face.Typeface;
            FormattedText? dv = row.DailyValue is { Length: > 0 } d ? Text(d, dailyValue, size) : null;
            return (text, dv, row.Level * Graphics.IndentEms.Value * Pt(size));
        }

        protected static double RowWidth((FormattedText Name, FormattedText? DailyValue, double Indent) row, double size) =>
            row.Indent + row.Name.Width + (row.DailyValue is null ? 0 : Gap(size) + row.DailyValue.Width);

        /// <summary>
        /// The size for a part: the law's minimum, raised to the 1/16" floor of each text in its
        /// face, in whole printer dots.
        /// </summary>
        protected double Size(double minimum, params (FaceMetrics Face, string Text)[] texts)
        {
            double floor = 0;
            foreach ((FaceMetrics face, string text) in texts)
            {
                if (!string.IsNullOrWhiteSpace(text))
                {
                    floor = Math.Max(floor, Floor(face, ComplianceRule.LetterCaseOf(text)));
                }
            }

            double size = Math.Ceiling((Math.Max(minimum, floor) * Dpi / 72.0) - 1e-9) * 72.0 / Dpi;
            if (size < _smallest)
            {
                _smallest = size;
                _smallestFloor = floor;
            }

            return size;
        }

        private double Floor(FaceMetrics face, LetterCase letterCase)
        {
            if (!_floors.TryGetValue((face, letterCase), out double floor))
            {
                Points height = ComplianceRule.LetterHeightAsDrawn(face, letterCase, ComplianceRule.MinimumLetterHeight, Dpi);
                floor = ComplianceRule.MinimumPointSize(face, letterCase, height).Value;
                _floors[(face, letterCase)] = floor;
            }

            return floor;
        }

        protected FormattedText Text(string text, FaceMetrics face, double points) => Text(text, face.Face.Typeface, points);

        protected static FormattedText Text(string text, Typeface face, double points) =>
            new(text, Culture, FlowDirection.LeftToRight, face, Pt(points), Brushes.Black, 1.0) { Trimming = TextTrimming.None };

        /// <summary>A text that wraps at the width, its lines at least its size plus the leading apart.</summary>
        protected FormattedText Wrapped(string text, FaceMetrics face, double size, double width, double leading)
        {
            FormattedText wrapped = Text(text, face, size);
            wrapped.MaxTextWidth = Math.Max(1, width);
            if (Text("Hg", face, size).Height < Pt(size) + leading)
            {
                wrapped.LineHeight = Pt(size) + leading;
            }

            return wrapped;
        }

        /// <summary>The widest word, which a wrapped text cannot be narrower than.</summary>
        protected double WidestWord(string text, FaceMetrics face, double size) =>
            text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Max(word => Text(word, face, size).Width);

        /// <summary>How far either face's letters reach above the baseline and below it, at this size.</summary>
        protected (double Above, double Below) Ink(double size)
        {
            (double a1, double b1) = Ink(Regular.Face.Typeface, size);
            (double a2, double b2) = Ink(BoldFace.Face.Typeface, size);
            return (Math.Max(a1, a2), Math.Max(b1, b2));
        }

        private (double Above, double Below) Ink(Typeface face, double size)
        {
            if (!_ink.TryGetValue((face, size), out (double, double) ink))
            {
                FormattedText probe = Text(Probe, face, size);
                double bottom = probe.Height + probe.OverhangAfter;
                double top = bottom - probe.Extent;
                ink = (probe.Baseline - top, bottom - probe.Baseline);
                _ink[(face, size)] = ink;
            }

            return ink;
        }

        protected Flow NewFlow(Sheet sheet, double left, double right) =>
            new(sheet, left, right, SnapY, Ink, Snap(Graphics.HairlinePoints.Value));

        /// <summary>The box round what was drawn, and the layout.</summary>
        protected (Layout?, string?) Finish(Sheet sheet, double inkBottom)
        {
            double boxThickness = Snap(Graphics.BoxPoints.Value);
            double bottom = SnapY(inkBottom + Pt(Graphics.BoxClearancePoints.Value) + boxThickness);
            double boxLeft = SnapY(Box.X);
            double boxRight = SnapY(Box.Right);
            double boxTop = SnapY(Box.Y);
            sheet.Rules.Add(new Rect(boxLeft, boxTop, boxRight - boxLeft, boxThickness));
            sheet.Rules.Add(new Rect(boxLeft, bottom - boxThickness, boxRight - boxLeft, boxThickness));
            sheet.Rules.Add(new Rect(boxLeft, boxTop, boxThickness, bottom - boxTop));
            sheet.Rules.Add(new Rect(boxRight - boxThickness, boxTop, boxThickness, bottom - boxTop));
            return (new Layout(sheet.Texts, sheet.Rules, new Points(_smallest), new Points(_smallestFloor), bottom - Box.Y), null);
        }

        /// <summary>The heading on two lines, as the tabular samples set it, broken where the longer line is shortest.</summary>
        protected string[] HeadingLines(string heading, double size)
        {
            string[] words = heading.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (words.Length < 2)
            {
                return [heading];
            }

            string[] best = [heading];
            double bestWidth = double.MaxValue;
            for (int i = 1; i < words.Length; i++)
            {
                string[] lines = [string.Join(' ', words[..i]), string.Join(' ', words[i..])];
                double width = lines.Max(line => Text(line, F("heading"), size).Width);
                if (width < bestWidth)
                {
                    best = lines;
                    bestWidth = width;
                }
            }

            return best;
        }

        /// <summary>
        /// The nutrients in two columns, the second starting at a nutrient that is not indented,
        /// so a nutrient and those under it stay together; as near even as that allows, the
        /// first the longer. One column where nothing can start the second.
        /// </summary>
        protected static List<PanelRow>[] Groups(List<PanelRow> rows)
        {
            int best = rows.Count;
            int bestLonger = rows.Count;
            for (int i = 1; i < rows.Count; i++)
            {
                int longer = Math.Max(i, rows.Count - i);
                if (rows[i].Level == 0 && (longer < bestLonger || (longer == bestLonger && i > best)))
                {
                    best = i;
                    bestLonger = longer;
                }
            }

            return best == rows.Count ? [rows] : [rows[..best], rows[best..]];
        }

        /// <summary>A vitamin or mineral as one item, its daily value after its amount, as the tabular and side-by-side samples set them.</summary>
        protected static string Item(PanelRow row) =>
            string.Join(' ', new[] { row.Name, row.Amount, row.DailyValue }.Where(part => !string.IsNullOrWhiteSpace(part)));

        /// <summary>A name in the names' column of a dual-column display, bold where it is not indented.</summary>
        protected FormattedText Name(PanelRow row, bool vitamin, double size) =>
            Text(row.Name!, !vitamin && row.Level == 0 ? F("unindentedNutrientNames") : Regular, size);

        protected double Indent(PanelRow row, double size) => row.Level * Graphics.IndentEms.Value * Pt(size);

        /// <summary>A column's amount, set left in it, and its daily value, set right, bold but for a vitamin's or mineral's.</summary>
        protected (FormattedText? Amount, FormattedText? DailyValue) Value(PanelValue value, bool vitamin, double size) =>
            (value.Amount is { Length: > 0 } amount ? Text(amount, Regular, size) : null,
             value.DailyValue is { Length: > 0 } dv ? Text(dv, vitamin ? Regular : F("nutrientDailyValues"), size) : null);

        /// <summary>A text's words in lines no wider than the width, each as full as it can be.</summary>
        protected List<string> Wrap(string text, FaceMetrics face, double size, double width)
        {
            var lines = new List<string>();
            string current = string.Empty;
            foreach (string word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                string longer = current.Length == 0 ? word : current + " " + word;
                if (current.Length > 0 && Text(longer, face, size).Width > width + 0.01)
                {
                    lines.Add(current);
                    current = word;
                }
                else
                {
                    current = longer;
                }
            }

            lines.Add(current);
            return lines;
        }

        /// <summary>
        /// Under the bar that closes the nutrients, the statement and the footnote, a hairline
        /// between them, as the simplified format's sample sets them (101.9(f)(4)); then, after a
        /// hairline, the calories per gram. Across the panel's whole width, each wrapping.
        /// </summary>
        protected string? Foot(Flow flow, double statement, double footnote, double caloriesPerGram)
        {
            NutritionPanel p = Panel;
            if (p.NotSignificantSource is not null || p.Footnote is not null)
            {
                flow.Bar(Snap(Graphics.FootnoteBarPoints.Value), Clearance);
            }

            if (p.NotSignificantSource is { } notSignificant)
            {
                if (WidestWord(notSignificant, Regular, statement) > Width + 0.01)
                {
                    return NeedsWidth($"\"{notSignificant}\"", WidestWord(notSignificant, Regular, statement), statement);
                }

                flow.Block(Wrapped(notSignificant, Regular, statement, Width, Leading), statement, FootClearance);
            }

            if (p.Footnote is { } note)
            {
                if (WidestWord(note, Regular, footnote) > Width + 0.01)
                {
                    return NeedsWidth($"\"{note}\"", WidestWord(note, Regular, footnote), footnote);
                }

                FormattedText text = Wrapped(note, Regular, footnote, Width, Leading);
                if (p.NotSignificantSource is null)
                {
                    flow.Block(text, footnote, FootClearance);
                }
                else
                {
                    flow.BlockAfterHairline(text, footnote, Leading, FootClearance);
                }
            }

            // (d)(10): "horizontally", wrapping as the sample with voluntary provisions wraps it.
            if (p.CaloriesPerGram is { } perGram)
            {
                if (WidestWord(perGram, Regular, caloriesPerGram) > Width + 0.01)
                {
                    return NeedsWidth($"\"{perGram}\"", WidestWord(perGram, Regular, caloriesPerGram), caloriesPerGram);
                }

                double columns = PerGramLinesWidth(caloriesPerGram);
                if (columns > Width + 0.01)
                {
                    return NeedsWidth("The calories per gram in columns", columns, caloriesPerGram);
                }

                flow.BlockAfterHairline(Wrapped(perGram, Regular, caloriesPerGram, Width, Leading), caloriesPerGram, Leading, FootClearance);
                PerGramLines(flow, caloriesPerGram);
            }

            return null;
        }

        /// <summary>The one size of the calories per gram, a line of text or a heading and its lines; 0 for none.</summary>
        protected double PerGramSize() => Panel.CaloriesPerGram is { } perGram
            ? Size(
                Law.CaloriesPerGramPoints.Value,
                [(Regular, perGram), .. (Panel.CaloriesPerGramLines ?? []).SelectMany(line => new[] { (Regular, line.Label!), (Regular, line.Amount!) })])
            : 0;

        /// <summary>How wide the calories per gram are in columns: the names', the gap and the figures'; 0 for none.</summary>
        protected double PerGramLinesWidth(double size)
        {
            (double names, double figures) = PerGramColumns(size);
            return names + figures;
        }

        /// <summary>
        /// 101.9(d)(10): "vertically in columns", a line each as (d)(8) has the vitamins and
        /// minerals "arrayed vertically": the names in one column and the figures in the next,
        /// set right in it so their digits line up, and near enough to read across.
        /// </summary>
        protected void PerGramLines(Flow flow, double size)
        {
            (double names, double figures) = PerGramColumns(size);
            foreach (PanelPair line in Panel.CaloriesPerGramLines ?? [])
            {
                FormattedText figure = Text(line.Amount!, Regular, size);
                flow.Line([(Text(line.Label!, Regular, size), flow.Left), (figure, flow.Left + names + figures - figure.Width)], size, Leading);
            }
        }

        /// <summary>The names' column, with the gap after it, and the figures'.</summary>
        private (double Names, double Figures) PerGramColumns(double size) =>
            Panel.CaloriesPerGramLines is { Count: > 0 } lines
                ? (lines.Max(line => Text(line.Label!, Regular, size).Width) + (Graphics.ColumnGapEms.Value * Pt(size)),
                   lines.Max(line => Text(line.Amount!, Regular, size).Width))
                : (0, 0);

        protected string NeedsWidth(string what, double need, double size) =>
            $"{what} needs {need / 96:0.000}\" of width at {P(size)}, and the panel has {Width / 96:0.000}\" inside its box; make the element wider";

        /// <summary>The least space between a line's left and right parts: half an em.</summary>
        protected static double Gap(double size) => Pt(size) / 2;

        protected static (Layout?, string?) Refuse(string reason) => (null, reason);

        protected static string P(double points) => new Points(points).ToString();

        /// <summary>A thickness in whole printer dots, at least one, as DIU.</summary>
        protected double Snap(double points) => Math.Max(1, Math.Round(points * Dpi / 72.0)) * 96.0 / Dpi;

        /// <summary>A position on the printer's dot grid, as DIU.</summary>
        protected double SnapY(double diu) => Math.Round(diu * Dpi / 96.0) * 96.0 / Dpi;
    }

    /// <summary>What a layout has drawn so far.</summary>
    private sealed class Sheet
    {
        public List<(FormattedText Text, Point Origin)> Texts { get; } = [];

        public List<Rect> Rules { get; } = [];
    }

    /// <summary>
    /// One column of the panel, filled from the top: where its last line's baseline is, the
    /// bottom of that line's ink, and the bottom of its last rule.
    /// </summary>
    private sealed class Flow(Sheet sheet, double left, double right, Func<double, double> snap, Func<double, (double Above, double Below)> ink, double hairline)
    {
        public double Left { get; } = left;

        public double Right { get; } = right;

        public double Baseline { get; private set; }

        public double InkBottom { get; set; }

        public double RuleBottom { get; set; } = double.NaN;

        public void First((FormattedText Text, double X)[] parts, double size, double top)
        {
            (double above, double below) = ink(size);
            Place(parts, top + above, below);
        }

        /// <summary>The next line, at least its size plus the leading below the last, and its ink clear of the last's by the leading.</summary>
        public void Line((FormattedText Text, double X)[] parts, double size, double leading)
        {
            (double above, double below) = ink(size);
            Place(parts, Math.Max(Baseline + Pt(size) + leading, InkBottom + leading + above), below);
        }

        /// <summary>A line on a baseline the display works out itself, its ink reaching that far below it.</summary>
        public void At((FormattedText Text, double X)[] parts, double baseline, double below) => Place(parts, baseline, below);

        public void AfterRule((FormattedText Text, double X)[] parts, double size, double clearance)
        {
            (double above, double below) = ink(size);
            Place(parts, RuleBottom + clearance + above, below);
        }

        /// <summary>The next line, with a hairline centred between its type and the last line's.</summary>
        public void AfterHairline((FormattedText Text, double X)[] parts, double size, double leading, double clearance, double ruleLeft)
        {
            (double above, double below) = ink(size);
            double baseline = HairlineAbove(above, Pt(size) + leading, clearance, ruleLeft);
            Place(parts, baseline, below);
        }

        /// <summary>Lines set apart by their own baselines, under a hairline: "Calories", "per serving" under it, and its figure.</summary>
        public void GroupAfterHairline((FormattedText Text, double X, double Dy)[] parts, double above, double below, double advance, double clearance)
        {
            double baseline = HairlineAbove(above, advance, clearance, Left);
            foreach ((FormattedText text, double x, double dy) in parts)
            {
                sheet.Texts.Add((text, new Point(x, baseline + dy - text.Baseline)));
            }

            Baseline = baseline;
            InkBottom = baseline + below;
        }

        public void Bar(double thickness, double clearance)
        {
            AddRule(InkBottom + clearance, thickness, Left);
            InkBottom = RuleBottom;
        }

        /// <summary>A wrapped block after a rule, or after the last line where there is none.</summary>
        public void Block(FormattedText text, double size, double clearance)
        {
            (double above, double below) = ink(size);
            double baseline = (double.IsNaN(RuleBottom) ? InkBottom : Math.Max(RuleBottom, InkBottom)) + clearance + above;
            PlaceBlock(text, baseline, below);
        }

        /// <summary>A wrapped block under a hairline centred between it and the last line.</summary>
        public void BlockAfterHairline(FormattedText text, double size, double leading, double clearance)
        {
            (double above, double below) = ink(size);
            PlaceBlock(text, HairlineAbove(above, Pt(size) + leading, clearance, Left), below);
        }

        /// <summary>
        /// Where a rule is drawn across the flow: in one piece, or across a dual-column display's
        /// columns, in one piece in each, stopping short of the vertical lines between them.
        /// </summary>
        public IReadOnlyList<(double Left, double Right)>? Spans { get; set; }

        public void AddRule(double y, double thickness, double ruleLeft)
        {
            double top = snap(y);
            IReadOnlyList<(double Left, double Right)> spans = Spans ?? [(Left, Right)];
            foreach ((double left, double right) in spans)
            {
                double l = snap(Math.Max(left, ruleLeft));
                sheet.Rules.Add(new Rect(l, top, snap(right) - l, thickness));
            }

            RuleBottom = top + thickness;
        }

        private double HairlineAbove(double above, double advance, double clearance, double ruleLeft)
        {
            double baseline = Math.Max(Baseline + advance, InkBottom + clearance + hairline + clearance + above);
            double gap = baseline - above - InkBottom;
            AddRule(InkBottom + ((gap - hairline) / 2), hairline, ruleLeft);
            return baseline;
        }

        private void Place((FormattedText Text, double X)[] parts, double baseline, double below)
        {
            foreach ((FormattedText text, double x) in parts)
            {
                sheet.Texts.Add((text, new Point(x, baseline - text.Baseline)));
            }

            Baseline = baseline;
            InkBottom = baseline + below;
        }

        private void PlaceBlock(FormattedText text, double baseline, double below)
        {
            var origin = new Point(Left, baseline - text.Baseline);
            sheet.Texts.Add((text, origin));
            InkBottom = Math.Max(origin.Y + text.Height + text.OverhangAfter, origin.Y + text.Baseline);
            Baseline = InkBottom - below;
        }
    }

    /// <summary>
    /// The standard vertical display, 21 CFR 101.9(d)(12), and its side-by-side sample; the
    /// simplified format drawn as it is (f)(5); and the dual columns drawn as (e) has it,
    /// "consistent with" (d) but for the columns.
    /// </summary>
    private sealed class Vertical(
        NutritionPanel panel, FaceMetrics regular, FaceMetrics bold, Rect box, int dpi, PanelGraphicsRules graphics, bool fullWidthHeading)
        : Builder(panel, regular, bold, box, dpi, graphics)
    {
        public bool HeadingWasWidened { get; private set; }

        public override (Layout? Layout, string? Refusal) Build()
        {
            NutritionPanel p = Panel;

            // ---- the sizes ----
            double servings = p.Servings is { } s ? Size(Display.ServingsPerContainerPoints.Value, (Regular, s)) : 0;
            (FaceMetrics, string)[] servingSizeTexts = [(F("servingSize"), p.ServingSize!.Label!), (F("servingSize"), p.ServingSize.Amount!)];
            double servingSize = Size(Display.ServingSizePoints.Value, servingSizeTexts);
            bool dual = p.Columns is { Count: > 0 };
            double amountPerServing = dual ? 0 : Size(Law.AmountPerServingPoints.Value, (F("amountPerServing"), p.AmountPerServing!));
            double columnHeading = dual ? Size(Law.ColumnHeadingPoints.Value, [.. p.Columns!.Select(c => (F("columnHeadings"), c.Heading!))]) : 0;
            double calories = Size(Display.CaloriesPoints.Value, (F("calories"), p.Calories!.Label!));
            string[] figures = dual ? [.. p.Columns!.Select(c => c.Calories!.Amount!)] : [p.Calories.Amount!];
            double caloriesAmount = Size(Display.CaloriesAmountPoints.Value, [.. figures.Select(f => (F("caloriesAmount"), f))]);
            double dailyValueHeading = Size(Law.DailyValueHeadingPoints.Value, (F("dailyValueHeading"), p.DailyValueHeading!));
            double nutrient = Size(Law.NutrientPoints.Value, NutrientTexts());
            double statement = p.NotSignificantSource is { } n ? Size(Law.NotSignificantSourcePoints.Value, (Regular, n)) : 0;
            double footnote = p.Footnote is { } f ? Size(Law.FootnotePoints.Value, (Regular, f)) : 0;
            double caloriesPerGram = PerGramSize();

            // 101.9(d)(2): no smaller than all other print but the calories figure.
            double headingLeast = Size(
                new[] { servings, servingSize, amountPerServing, columnHeading, calories, dailyValueHeading, nutrient, statement, footnote, caloriesPerGram }.Max(),
                (F("heading"), p.Heading!));
            FormattedText headingAtLeast = Text(p.Heading!, F("heading"), headingLeast);
            if (headingAtLeast.Width > Width + 0.01)
            {
                return Refuse(NeedsWidth($"\"{p.Heading}\", no smaller than the panel's other type,", headingAtLeast.Width, headingLeast));
            }

            double heading = headingLeast;
            if (fullWidthHeading)
            {
                // Full width, in whole dots, never past the panel's measure.
                double full = Math.Floor(headingLeast * (Width / headingAtLeast.Width) * Dpi / 72.0) * 72.0 / Dpi;
                while (full > headingLeast && Text(p.Heading!, F("heading"), full).Width > Width + 0.01)
                {
                    full -= 72.0 / Dpi;
                }

                if (full > headingLeast)
                {
                    heading = full;
                    HeadingWasWidened = true;
                }
            }

            // ---- the flow, top to bottom ----
            var sheet = new Sheet();
            Flow flow = NewFlow(sheet, Left, Right);
            flow.First([(Text(p.Heading!, F("heading"), heading), Left)], heading, Top);

            if (servings > 0)
            {
                FormattedText text = Text(p.Servings!, Regular, servings);
                if (text.Width > Width + 0.01)
                {
                    return Refuse(NeedsWidth($"\"{p.Servings}\"", text.Width, servings));
                }

                flow.AfterHairline([(text, Left)], servings, Leading, Clearance, Left);
            }

            // 101.9(d)(3)(ii): 8 point where the serving size does not fit at 10.
            FormattedText servingLabel = Text(p.ServingSize.Label!, F("servingSize"), servingSize);
            FormattedText servingAmount = Text(p.ServingSize.Amount!, F("servingSize"), servingSize);
            if (servingLabel.Width + Gap(servingSize) + servingAmount.Width > Width + 0.01)
            {
                double smaller = Size(Law.ServingSizeIfItDoesNotFitPoints.Value, servingSizeTexts);
                servingLabel = Text(p.ServingSize.Label!, F("servingSize"), smaller);
                servingAmount = Text(p.ServingSize.Amount!, F("servingSize"), smaller);
                double need = servingLabel.Width + Gap(smaller) + servingAmount.Width;
                if (need > Width + 0.01)
                {
                    return Refuse(NeedsWidth($"\"{p.ServingSize.Label} {p.ServingSize.Amount}\"", need, smaller));
                }

                servingSize = smaller;
            }

            (FormattedText, double)[] servingLine = [(servingLabel, Left), (servingAmount, Right - servingAmount.Width)];
            if (servings > 0)
            {
                flow.Line(servingLine, servingSize, Leading);
            }
            else
            {
                flow.AfterHairline(servingLine, servingSize, Leading, Clearance, Left);
            }

            flow.Bar(Snap(Graphics.ThickBarPoints.Value), Clearance);

            string? middle = dual
                ? Columns(sheet, flow, columnHeading, calories, caloriesAmount, dailyValueHeading, nutrient)
                : Column(flow, amountPerServing, calories, caloriesAmount, dailyValueHeading, nutrient);
            if (middle is not null)
            {
                return Refuse(middle);
            }

            return Foot(flow, statement, footnote, caloriesPerGram) is { } foot ? Refuse(foot) : Finish(sheet, flow.InkBottom);
        }

        /// <summary>From "Amount per serving" to the last mineral, in the one column of (d)(12).</summary>
        private string? Column(Flow flow, double amountPerServing, double calories, double caloriesAmount, double dailyValueHeading, double nutrient)
        {
            NutritionPanel p = Panel;
            FormattedText perServing = Text(p.AmountPerServing!, F("amountPerServing"), amountPerServing);
            if (perServing.Width > Width + 0.01)
            {
                return NeedsWidth($"\"{p.AmountPerServing}\"", perServing.Width, amountPerServing);
            }

            flow.AfterRule([(perServing, Left)], amountPerServing, Clearance);

            FormattedText caloriesLabel = Text(p.Calories!.Label!, F("calories"), calories);
            FormattedText caloriesFigure = Text(p.Calories.Amount!, F("caloriesAmount"), caloriesAmount);
            double caloriesNeed = caloriesLabel.Width + Gap(calories) + caloriesFigure.Width;
            if (caloriesNeed > Width + 0.01)
            {
                return NeedsWidth($"\"{p.Calories.Label} {p.Calories.Amount}\"", caloriesNeed, calories);
            }

            flow.Line([(caloriesLabel, Left), (caloriesFigure, Right - caloriesFigure.Width)], Math.Max(calories, caloriesAmount), Leading);
            flow.Bar(Snap(Graphics.ThinBarPoints.Value), Clearance);

            FormattedText dvHeading = Text(p.DailyValueHeading!, F("dailyValueHeading"), dailyValueHeading);
            if (dvHeading.Width > Width + 0.01)
            {
                return NeedsWidth($"\"{p.DailyValueHeading}\"", dvHeading.Width, dailyValueHeading);
            }

            flow.AfterRule([(dvHeading, Right - dvHeading.Width)], dailyValueHeading, Clearance);

            foreach (PanelRow row in p.Nutrients)
            {
                if (Place(flow, row, vitamin: false, nutrient, afterRule: false) is { } problem)
                {
                    return problem;
                }
            }

            // 101.9(d)(8): a bar between the nutrients and the vitamins and minerals.
            if (p.VitaminsAndMinerals.Count > 0 && p.Display == PanelDisplays.SideBySide)
            {
                flow.Bar(Snap(Graphics.ThickBarPoints.Value), Clearance);
                return Pairs(flow, nutrient);
            }

            if (p.VitaminsAndMinerals.Count > 0)
            {
                flow.Bar(Snap(Graphics.ThickBarPoints.Value), Clearance);
                bool first = true;
                foreach (PanelRow row in p.VitaminsAndMinerals)
                {
                    if (Place(flow, row, vitamin: true, nutrient, afterRule: first) is { } problem)
                    {
                        return problem;
                    }

                    first = false;
                }
            }

            return null;
        }

        /// <summary>
        /// From the columns' headings to the last mineral, in the dual-column displays of 101.9(e)(5)
        /// and (e)(6)(i), as their samples set them: the names on the left, and to their right each
        /// column's heading, its calories figure, its Daily Value heading, and each line's amount
        /// and daily value, the columns "separated by vertical lines" ((e)(3), (e)(6)). The columns
        /// are as wide as each other, and the bars and hairlines across them stop short of the lines.
        /// </summary>
        private string? Columns(Sheet sheet, Flow flow, double columnHeading, double calories, double caloriesAmount, double dailyValueHeading, double nutrient)
        {
            NutritionPanel p = Panel;
            List<PanelColumn> columns = p.Columns!;
            int n = columns.Count;
            double line = Snap(Graphics.ColumnLinePoints.Value);
            double dot = 96.0 / Dpi;
            List<(PanelRow Row, bool Vitamin)> rows = [.. p.Nutrients.Select(r => (r, false)), .. p.VitaminsAndMinerals.Select(r => (r, true))];

            // ---- the widths ----
            FormattedText caloriesLabel = Text(p.Calories!.Label!, F("calories"), calories);
            double names = Math.Max(caloriesLabel.Width, rows.Max(r => Indent(r.Row, nutrient) + Name(r.Row, r.Vitamin, nutrient).Width));
            double values = Text(p.DailyValueHeading!, F("dailyValueHeading"), dailyValueHeading).Width;
            for (int i = 0; i < n; i++)
            {
                values = Math.Max(values, WidestWord(columns[i].Heading!, F("columnHeadings"), columnHeading));
                values = Math.Max(values, Text(columns[i].Calories!.Amount!, F("caloriesAmount"), caloriesAmount).Width);
                foreach ((PanelRow row, bool vitamin) in rows)
                {
                    (FormattedText? amount, FormattedText? dv) = Value(row.Values![i], vitamin, nutrient);
                    values = Math.Max(values, (amount?.Width ?? 0) + (amount is null || dv is null ? 0 : Gap(nutrient)) + (dv?.Width ?? 0));
                }
            }

            // Each line has the rules' clearance either side of it, and a dot for setting it on the printer's grid.
            double need = names + (n * (Clearance + line + Clearance + values + dot));
            if (need > Width + 0.01)
            {
                return NeedsWidth($"a line across the names and {n} columns", need, nutrient);
            }

            // What is over goes to every column alike, the names' too, as the samples share it.
            double extra = (Width - need) / (n + 1);
            var lineX = new double[n];
            var from = new double[n];
            var to = new double[n];
            double x = Left + names + extra;
            for (int i = 0; i < n; i++)
            {
                lineX[i] = SnapY(x + Clearance);
                from[i] = lineX[i] + line + Clearance;
                to[i] = i == n - 1 ? Right : from[i] + values + extra + dot;
                x = to[i];
            }

            List<(double Left, double Right)> spans = [(Left, lineX[0] - Clearance), .. from.Zip(to)];
            double linesTop = flow.RuleBottom + Clearance;

            // ---- each column's heading, set right and wrapped to its column, the last lines on one baseline ----
            List<string>[] headings = [.. columns.Select((c, i) => Wrap(c.Heading!, F("columnHeadings"), columnHeading, to[i] - from[i]))];
            int most = headings.Max(h => h.Count);
            for (int j = 0; j < most; j++)
            {
                var parts = new List<(FormattedText, double)>();
                for (int i = 0; i < n; i++)
                {
                    int k = j - (most - headings[i].Count);
                    if (k >= 0)
                    {
                        FormattedText text = Text(headings[i][k], F("columnHeadings"), columnHeading);
                        parts.Add((text, to[i] - text.Width));
                    }
                }

                if (j == 0)
                {
                    flow.AfterRule([.. parts], columnHeading, Clearance);
                }
                else
                {
                    flow.Line([.. parts], columnHeading, Leading);
                }
            }

            // ---- "Calories", and each column's figure ----
            List<(FormattedText, double)> caloriesLine = [(caloriesLabel, Left)];
            List<(FormattedText, double)> dvLine = [];
            for (int i = 0; i < n; i++)
            {
                FormattedText figure = Text(columns[i].Calories!.Amount!, F("caloriesAmount"), caloriesAmount);
                caloriesLine.Add((figure, to[i] - figure.Width));
                FormattedText dvHeading = Text(p.DailyValueHeading!, F("dailyValueHeading"), dailyValueHeading);
                dvLine.Add((dvHeading, to[i] - dvHeading.Width));
            }

            flow.Line([.. caloriesLine], Math.Max(calories, caloriesAmount), Leading);
            flow.Spans = spans;
            flow.Bar(Snap(Graphics.ThinBarPoints.Value), Clearance);
            flow.AfterRule([.. dvLine], dailyValueHeading, Clearance);

            // ---- the nutrients, then, after a bar (101.9(e)(4), (e)(6)(i)), the vitamins and minerals ----
            bool first = true;
            foreach ((PanelRow row, bool vitamin) in rows)
            {
                double indent = Indent(row, nutrient);
                List<(FormattedText, double)> parts = [(Name(row, vitamin, nutrient), Left + indent)];
                for (int i = 0; i < n; i++)
                {
                    (FormattedText? amount, FormattedText? dv) = Value(row.Values![i], vitamin, nutrient);
                    if (amount is not null)
                    {
                        parts.Add((amount, from[i]));
                    }

                    if (dv is not null)
                    {
                        parts.Add((dv, to[i] - dv.Width));
                    }
                }

                if (vitamin && first)
                {
                    flow.Bar(Snap(Graphics.ThickBarPoints.Value), Clearance);
                    flow.AfterRule([.. parts], nutrient, Clearance);
                    first = false;
                }
                else
                {
                    flow.AfterHairline([.. parts], nutrient, NutrientLeading, Clearance, row.Level >= PanelRow.DeepestLevel ? Left + indent : Left);
                }
            }

            // From the bar over the columns to their last line, which the rule under it, or the box, clears.
            double top = SnapY(linesTop);
            double bottom = SnapY(flow.InkBottom);
            foreach (double at in lineX)
            {
                sheet.Rules.Add(new Rect(at, top, line, bottom - top));
            }

            flow.Spans = null;
            return null;
        }

        /// <summary>
        /// The vitamins and minerals two to a line, as 101.9(d)(8) lists them "horizontally in two
        /// columns", "vitamin D and calcium ... on the first line and iron and potassium ... on the
        /// second", and the side-by-side sample of (d)(12) sets them: the first of each pair set
        /// left, the second set right, and a bullet between them at the same place on every line,
        /// halfway across the room the widest items leave; a hairline between the lines. An odd
        /// one out goes alone on the last line.
        /// </summary>
        private string? Pairs(Flow flow, double size)
        {
            List<PanelRow> rows = Panel.VitaminsAndMinerals;
            var lines = new List<(FormattedText First, FormattedText? Second)>();
            for (int i = 0; i < rows.Count; i += 2)
            {
                lines.Add((Text(Item(rows[i]), Regular, size), i + 1 < rows.Count ? Text(Item(rows[i + 1]), Regular, size) : null));
            }

            FormattedText bullet = Text("\u2022", Regular, size);
            double firsts = lines.Max(line => line.First.Width);
            double seconds = lines.Max(line => line.Second?.Width ?? 0);
            double need = seconds == 0 ? firsts : firsts + Gap(size) + bullet.Width + Gap(size) + seconds;
            if (need > Width + 0.01)
            {
                return NeedsWidth("the vitamins and minerals two to a line", need, size);
            }

            double from = Left + firsts + Gap(size);
            double to = Right - seconds - Gap(size) - bullet.Width;
            double bulletX = (from + to) / 2;
            bool first = true;
            foreach ((FormattedText left, FormattedText? right) in lines)
            {
                List<(FormattedText, double)> parts = [(left, Left)];
                if (right is not null)
                {
                    parts.Add((bullet, bulletX));
                    parts.Add((right, Right - right.Width));
                }

                if (first)
                {
                    flow.AfterRule([.. parts], size, Clearance);
                    first = false;
                }
                else
                {
                    flow.AfterHairline([.. parts], size, NutrientLeading, Clearance, Left);
                }
            }

            return null;
        }

        /// <summary>
        /// A nutrient's line, under a hairline centred between it and the line above
        /// (101.9(d)(1)(v)). One too wide wraps at its spaces, as the sample with voluntary
        /// provisions wraps "Folate 200mcg DFE (120mcg folic acid)": the daily value on the first
        /// line, and the lines after it a step further in, with no hairline between them.
        /// </summary>
        private string? Place(Flow flow, PanelRow row, bool vitamin, double size, bool afterRule)
        {
            (FormattedText name, FormattedText? dv, double indent) = Row(row, vitamin, size);
            List<FormattedText> lines = [name];
            double step = Graphics.IndentEms.Value * Pt(size);
            if (RowWidth((name, dv, indent), size) > Width + 0.01)
            {
                double beside = dv is null ? 0 : Gap(size) + dv.Width;
                (List<FormattedText>? wrapped, double need) = Wrap(row, vitamin, size, Width - indent - beside, Width - indent - step);
                if (wrapped is null)
                {
                    return NeedsWidth($"\"{row.Name}{(row.Amount is null ? string.Empty : " " + row.Amount)}{(dv is null ? string.Empty : "  " + row.DailyValue)}\", wrapped,", need, size);
                }

                lines = wrapped;
            }

            List<(FormattedText, double)> parts = [(lines[0], Left + indent)];
            if (dv is not null)
            {
                parts.Add((dv, Right - dv.Width));
            }

            if (afterRule)
            {
                flow.AfterRule([.. parts], size, Clearance);
            }
            else
            {
                // Appendix B shortens the rule above Added Sugars, the deepest indent, to start at it.
                flow.AfterHairline([.. parts], size, NutrientLeading, Clearance, row.Level >= PanelRow.DeepestLevel ? Left + indent : Left);
            }

            foreach (FormattedText line in lines.Skip(1))
            {
                flow.Line([(line, Left + indent + step)], size, Leading);
            }

            return null;
        }

        /// <summary>
        /// A line's name and amount in lines no wider than the room on the first, beside the
        /// daily value, and on the rest, a parenthesis kept on one line where it fits one, as
        /// the sample keeps "(120mcg folic acid)"; or, where a word does not fit, none, and the
        /// panel's width it needs: the first word beside the daily value, every other a step in.
        /// </summary>
        private (List<FormattedText>? Lines, double Need) Wrap(PanelRow row, bool vitamin, double size, double first, double rest)
        {
            string text = row.Amount is { Length: > 0 } amount ? $"{row.Name} {amount}" : row.Name!;
            Typeface name = (!vitamin && row.Level == 0 ? F("unindentedNutrientNames") : Regular).Face.Typeface;
            FormattedText Piece(int start, int end)
            {
                FormattedText piece = Text(text[start..end], Regular, size);
                int bold = Math.Min(row.Name!.Length, end) - start;
                if (bold > 0)
                {
                    piece.SetFontTypeface(name, 0, bold);
                }

                return piece;
            }

            List<(int Start, int End)> words = [];
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] != ' ' && (i == 0 || text[i - 1] == ' '))
                {
                    int end = text.IndexOf(' ', i) is var space && space < 0 ? text.Length : space;
                    words.Add((i, end));
                }
            }

            double short1 = Piece(words[0].Start, words[0].End).Width - first;
            double shortRest = words.Skip(1).Select(w => Piece(w.Start, w.End).Width - rest).DefaultIfEmpty(double.NegativeInfinity).Max();
            if (Math.Max(short1, shortRest) > 0.01)
            {
                return (null, Width + Math.Max(short1, shortRest));
            }

            List<(int Start, int End)> units = [];
            for (int i = 0; i < words.Count; i++)
            {
                int close = text[words[i].Start] == '(' ? words.FindIndex(i, w => text[w.End - 1] == ')') : -1;
                if (close > i && Piece(words[i].Start, words[close].End).Width <= rest + 0.01)
                {
                    units.Add((words[i].Start, words[close].End));
                    i = close;
                }
                else
                {
                    units.Add(words[i]);
                }
            }

            List<FormattedText> lines = [];
            int from = 0;
            while (from < units.Count)
            {
                double room = lines.Count == 0 ? first : rest;
                int to = from;
                while (to + 1 < units.Count && Piece(units[from].Start, units[to + 1].End).Width <= room + 0.01)
                {
                    to++;
                }

                lines.Add(Piece(units[from].Start, units[to].End));
                from = to + 1;
            }

            return (lines, Width);
        }
    }

    /// <summary>
    /// The aggregate display, 21 CFR 101.9(d)(13)(ii), as its sample sets it: on the left the
    /// vertical display's heading, servings, serving size, "Amount per serving" and "Calories",
    /// over the names; to their right a column for each food, its identity beside the heading,
    /// set right and wrapped to the column, the last lines on the heading's baseline; its own
    /// servings and serving size on the panel's lines for them, where it has them; its calories
    /// figure on "Calories"' baseline; its Daily Value heading; and each line's amount and daily
    /// value. After a bar the vitamins and minerals, in the same columns; then the footnote
    /// beneath, across the panel, as (d)(9) places it. The columns are as wide as each other, a
    /// vertical line before each from the panel's top to its last mineral, and the bars and
    /// hairlines across them stop short of the lines, as the sample draws them.
    /// </summary>
    private sealed class AggregateColumns(NutritionPanel panel, FaceMetrics regular, FaceMetrics bold, Rect box, int dpi, PanelGraphicsRules graphics)
        : Builder(panel, regular, bold, box, dpi, graphics)
    {
        public override (Layout? Layout, string? Refusal) Build()
        {
            NutritionPanel p = Panel;
            List<PanelColumn> columns = p.Columns!;
            int n = columns.Count;
            List<(PanelRow Row, bool Vitamin)> rows = [.. p.Nutrients.Select(r => (r, false)), .. p.VitaminsAndMinerals.Select(r => (r, true))];

            // ---- the sizes ----
            double identity = Size(Law.FoodIdentityPoints.Value, [.. columns.Select(c => (Regular, c.Heading!))]);
            string[] servingsTexts = [.. new[] { p.Servings }.Concat(columns.Select(c => c.Servings)).OfType<string>()];
            double servings = servingsTexts.Length > 0 ? Size(Display.ServingsPerContainerPoints.Value, [.. servingsTexts.Select(s => (Regular, s))]) : 0;
            (FaceMetrics, string)[] servingSizeTexts =
                [.. new[] { p.ServingSize!.Label, p.ServingSize.Amount }.Concat(columns.Select(c => c.ServingSize?.Amount)).OfType<string>().Select(t => (F("servingSize"), t))];
            double servingSize = Size(Display.ServingSizePoints.Value, servingSizeTexts);
            double amountPerServing = Size(Law.AmountPerServingPoints.Value, (F("amountPerServing"), p.AmountPerServing!));
            double calories = Size(Display.CaloriesPoints.Value, (F("calories"), p.Calories!.Label!));
            double caloriesAmount = Size(Display.CaloriesAmountPoints.Value, [.. columns.Select(c => (F("caloriesAmount"), c.Calories!.Amount!))]);
            double dailyValueHeading = Size(Law.DailyValueHeadingPoints.Value, (F("dailyValueHeading"), p.DailyValueHeading!));
            double nutrient = Size(Law.NutrientPoints.Value, NutrientTexts());
            double statement = p.NotSignificantSource is { } ns ? Size(Law.NotSignificantSourcePoints.Value, (Regular, ns)) : 0;
            double footnote = p.Footnote is { } fn ? Size(Law.FootnotePoints.Value, (Regular, fn)) : 0;
            double caloriesPerGram = PerGramSize();

            // 101.9(d)(2): no smaller than all other print but the calories figures, the foods' names too.
            double heading = Size(
                new[] { identity, servings, servingSize, amountPerServing, calories, dailyValueHeading, nutrient, statement, footnote, caloriesPerGram }.Max(),
                (F("heading"), p.Heading!));

            // ---- the widths: the names' and the columns', at the serving size's size ----
            FormattedText headingText = Text(p.Heading!, F("heading"), heading);
            FormattedText perServing = Text(p.AmountPerServing!, F("amountPerServing"), amountPerServing);
            FormattedText caloriesLabel = Text(p.Calories.Label!, F("calories"), calories);
            double namesBut = new[] { headingText.Width, perServing.Width, caloriesLabel.Width, p.Servings is { } panelServings ? Text(panelServings, Regular, servings).Width : 0 }
                .Concat(rows.Select(r => Indent(r.Row, nutrient) + Name(r.Row, r.Vitamin, nutrient).Width))
                .Max();
            double valuesBut = Text(p.DailyValueHeading!, F("dailyValueHeading"), dailyValueHeading).Width;
            for (int i = 0; i < n; i++)
            {
                valuesBut = Math.Max(valuesBut, WidestWord(columns[i].Heading!, Regular, identity));
                valuesBut = Math.Max(valuesBut, columns[i].Servings is { } s ? Text(s, Regular, servings).Width : 0);
                valuesBut = Math.Max(valuesBut, Text(columns[i].Calories!.Amount!, F("caloriesAmount"), caloriesAmount).Width);
                foreach ((PanelRow row, bool vitamin) in rows)
                {
                    (FormattedText? amount, FormattedText? dv) = Value(row.Values![i], vitamin, nutrient);
                    valuesBut = Math.Max(valuesBut, (amount?.Width ?? 0) + (amount is null || dv is null ? 0 : Gap(nutrient)) + (dv?.Width ?? 0));
                }
            }

            double line = Snap(Graphics.ColumnLinePoints.Value);
            double dot = 96.0 / Dpi;
            (double Names, double Values, double Need) Measure(double size)
            {
                double label = Text(p.ServingSize.Label!, F("servingSize"), size).Width;
                double names = Math.Max(namesBut, label + (p.ServingSize.Amount is { } shared ? Gap(size) + Text(shared, F("servingSize"), size).Width : 0));
                double values = columns.Select(c => c.ServingSize?.Amount is { } a ? Text(a, F("servingSize"), size).Width : 0).Append(valuesBut).Max();

                // Each line has the rules' clearance either side of it, and a dot for setting it on the printer's grid.
                return (names, values, names + (n * (Clearance + line + Clearance + values + dot)));
            }

            (double names, double values, double need) = Measure(servingSize);
            if (need > Width + 0.01)
            {
                // 101.9(d)(3)(ii): 8 point where the serving size does not fit at 10.
                double smaller = Size(Law.ServingSizeIfItDoesNotFitPoints.Value, servingSizeTexts);
                (double Names, double Values, double Need) atSmaller = Measure(smaller);
                if (atSmaller.Need < need)
                {
                    (names, values, need) = atSmaller;
                    servingSize = smaller;
                }
            }

            if (need > Width + 0.01)
            {
                return Refuse(NeedsWidth($"a line across the names and {n} foods' columns", need, nutrient));
            }

            // What is over goes to every column alike, the names' too.
            double extra = (Width - need) / (n + 1);
            var lineX = new double[n];
            var from = new double[n];
            var to = new double[n];
            double x = Left + names + extra;
            for (int i = 0; i < n; i++)
            {
                lineX[i] = SnapY(x + Clearance);
                from[i] = lineX[i] + line + Clearance;
                to[i] = i == n - 1 ? Right : from[i] + values + extra + dot;
                x = to[i];
            }

            double namesRight = lineX[0] - Clearance;
            var sheet = new Sheet();
            Flow flow = NewFlow(sheet, Left, Right);
            flow.Spans = [(Left, namesRight), .. from.Zip(to)];

            // ---- the heading, and each food's name beside it ----
            List<string>[] identities = [.. columns.Select((c, i) => Wrap(c.Heading!, Regular, identity, to[i] - from[i]))];
            int most = identities.Max(lines => lines.Count);
            (double headingAbove, double headingBelow) = Ink(heading);
            (double identityAbove, double identityBelow) = Ink(identity);
            double step = Math.Max(Pt(identity) + Leading, identityBelow + Leading + identityAbove);
            double baseline = Top + Math.Max(headingAbove, identityAbove + ((most - 1) * step));
            List<(FormattedText, double)> headingLine = [(headingText, Left)];
            for (int i = 0; i < n; i++)
            {
                for (int k = 0; k < identities[i].Count; k++)
                {
                    FormattedText text = Text(identities[i][k], Regular, identity);
                    int up = identities[i].Count - 1 - k;
                    if (up == 0)
                    {
                        headingLine.Add((text, to[i] - text.Width));
                    }
                    else
                    {
                        sheet.Texts.Add((text, new Point(to[i] - text.Width, baseline - (up * step) - text.Baseline)));
                    }
                }
            }

            flow.At([.. headingLine], baseline, Math.Max(headingBelow, identityBelow));

            // ---- the servings and the serving size, the panel's on the left and each food's in its column ----
            if (servings > 0)
            {
                List<(FormattedText, double)> servingsLine = [];
                if (p.Servings is { } own)
                {
                    servingsLine.Add((Text(own, Regular, servings), Left));
                }

                for (int i = 0; i < n; i++)
                {
                    if (columns[i].Servings is { } s)
                    {
                        FormattedText text = Text(s, Regular, servings);
                        servingsLine.Add((text, to[i] - text.Width));
                    }
                }

                flow.AfterHairline([.. servingsLine], servings, Leading, Clearance, Left);
            }

            List<(FormattedText, double)> servingLine = [(Text(p.ServingSize.Label!, F("servingSize"), servingSize), Left)];
            if (p.ServingSize.Amount is { } sharedSize)
            {
                // 101.9(d)(3)(ii): right justified.
                FormattedText text = Text(sharedSize, F("servingSize"), servingSize);
                servingLine.Add((text, namesRight - text.Width));
            }

            for (int i = 0; i < n; i++)
            {
                if (columns[i].ServingSize?.Amount is { } food)
                {
                    FormattedText text = Text(food, F("servingSize"), servingSize);
                    servingLine.Add((text, to[i] - text.Width));
                }
            }

            if (servings > 0)
            {
                flow.Line([.. servingLine], servingSize, Leading);
            }
            else
            {
                flow.AfterHairline([.. servingLine], servingSize, Leading, Clearance, Left);
            }

            flow.Bar(Snap(Graphics.ThickBarPoints.Value), Clearance);

            // ---- "Amount per serving" over "Calories", and each food's figure on its baseline, up to the bar ----
            flow.AfterRule([(perServing, Left)], amountPerServing, Clearance);
            (double caloriesAbove, double caloriesBelow) = Ink(calories);
            (double figureAbove, double figureBelow) = Ink(caloriesAmount);
            double caloriesBaseline = Math.Max(
                Math.Max(flow.Baseline + Pt(calories) + Leading, flow.InkBottom + Leading + caloriesAbove),
                flow.RuleBottom + Clearance + figureAbove);
            List<(FormattedText, double)> caloriesLine = [(caloriesLabel, Left)];
            List<(FormattedText, double)> dvLine = [];
            for (int i = 0; i < n; i++)
            {
                FormattedText figure = Text(columns[i].Calories!.Amount!, F("caloriesAmount"), caloriesAmount);
                caloriesLine.Add((figure, to[i] - figure.Width));
                FormattedText dvHeading = Text(p.DailyValueHeading!, F("dailyValueHeading"), dailyValueHeading);
                dvLine.Add((dvHeading, to[i] - dvHeading.Width));
            }

            flow.At([.. caloriesLine], caloriesBaseline, Math.Max(caloriesBelow, figureBelow));
            flow.Bar(Snap(Graphics.ThinBarPoints.Value), Clearance);
            flow.AfterRule([.. dvLine], dailyValueHeading, Clearance);

            // ---- the nutrients, then, after a bar, the vitamins and minerals, in the same columns ----
            bool first = true;
            foreach ((PanelRow row, bool vitamin) in rows)
            {
                double indent = Indent(row, nutrient);
                List<(FormattedText, double)> parts = [(Name(row, vitamin, nutrient), Left + indent)];
                for (int i = 0; i < n; i++)
                {
                    (FormattedText? value, FormattedText? dv) = Value(row.Values![i], vitamin, nutrient);
                    if (value is not null)
                    {
                        parts.Add((value, from[i]));
                    }

                    if (dv is not null)
                    {
                        parts.Add((dv, to[i] - dv.Width));
                    }
                }

                if (vitamin && first)
                {
                    flow.Bar(Snap(Graphics.ThickBarPoints.Value), Clearance);
                    flow.AfterRule([.. parts], nutrient, Clearance);
                    first = false;
                }
                else
                {
                    // Appendix B shortens the rule above Added Sugars, the deepest indent, to start at it.
                    flow.AfterHairline([.. parts], nutrient, NutrientLeading, Clearance, row.Level >= PanelRow.DeepestLevel ? Left + indent : Left);
                }
            }

            // From the panel's top to the last line, which the rule under it, or the box, clears.
            double top = SnapY(Top);
            double bottom = SnapY(flow.InkBottom);
            foreach (double at in lineX)
            {
                sheet.Rules.Add(new Rect(at, top, line, bottom - top));
            }

            flow.Spans = null;
            return Foot(flow, statement, footnote, caloriesPerGram) is { } foot ? Refuse(foot) : Finish(sheet, flow.InkBottom);
        }
    }

    /// <summary>
    /// The linear display for small packages, 21 CFR 101.9(j)(13)(ii)(A)(2), as its sample sets
    /// it: the panel as one paragraph in its box, its parts in order, a comma after each and a
    /// period after the last; a daily value in parentheses after its amount, and a nutrient at
    /// level 2, Added Sugars, in the parentheses of the one before it. A part goes to the next
    /// line whole where it fits there, and breaks between its words only where it is wider than
    /// a line. A statement, the footnote and the calories per gram follow, each on its own lines.
    /// </summary>
    private sealed class Linear(NutritionPanel panel, FaceMetrics regular, FaceMetrics bold, Rect box, int dpi, PanelGraphicsRules graphics)
        : Builder(panel, regular, bold, box, dpi, graphics)
    {
        /// <summary>A word, or the part of one, in one face and size; and whether a space comes before it.</summary>
        private readonly record struct Piece(string Text, FaceMetrics Face, double Size, bool SpaceBefore);

        public override (Layout? Layout, string? Refusal) Build()
        {
            NutritionPanel p = Panel;

            // ---- the sizes ----
            double servings = p.Servings is { } s ? Size(Display.ServingsPerContainerPoints.Value, (Regular, s)) : 0;
            double servingSize = Size(Display.ServingSizePoints.Value, (F("servingSize"), p.ServingSize!.Label!), (F("servingSize"), p.ServingSize.Amount!));
            double header = Size(Law.AmountPerServingPoints.Value, (F("amountPerServing"), p.AmountPerServing!));
            double calories = Size(Display.CaloriesPoints.Value, (F("calories"), p.Calories!.Label!));
            double figure = Size(Display.CaloriesAmountPoints.Value, (F("caloriesAmount"), p.Calories.Amount!));
            double nutrient = Size(Law.NutrientPoints.Value, NutrientTexts());
            double statement = p.NotSignificantSource is { } n ? Size(Law.NotSignificantSourcePoints.Value, (Regular, n)) : 0;
            double footnote = p.Footnote is { } f ? Size(Law.FootnotePoints.Value, (Regular, f)) : 0;
            double perGram = PerGramSize();

            // 101.9(d)(2): no smaller than all other print but the calories figure; any width.
            double heading = Size(
                new[] { servings, servingSize, header, calories, nutrient, statement, footnote, perGram }.Max(),
                (F("heading"), p.Heading!));

            // ---- the parts, in order, as the sample strings them ----
            var items = new List<List<(string Text, FaceMetrics Face, double Size)>>
            {
                new() { (p.Heading!, F("heading"), heading) },
            };
            if (p.Servings is { } servingsText)
            {
                items.Add([(servingsText, Regular, servings)]);
            }

            items.Add([($"{p.ServingSize.Label} {p.ServingSize.Amount}", F("servingSize"), servingSize)]);
            items.Add([(p.AmountPerServing!, F("amountPerServing"), header), (" " + p.Calories.Label, F("calories"), calories), (" " + p.Calories.Amount, F("caloriesAmount"), figure)]);
            for (int i = 0; i < p.Nutrients.Count; i++)
            {
                PanelRow row = p.Nutrients[i];
                if (row.Level == PanelRow.DeepestLevel)
                {
                    continue;
                }

                var inside = new List<(string Text, FaceMetrics Face)>();
                if (i + 1 < p.Nutrients.Count && p.Nutrients[i + 1].Level == PanelRow.DeepestLevel)
                {
                    PanelRow inner = p.Nutrients[i + 1];
                    bool dv = inner.DailyValue is { Length: > 0 };
                    inside.Add((NameAndAmount(inner) + (dv ? "," : string.Empty), Regular));
                    if (dv)
                    {
                        inside.Add((" " + inner.DailyValue, F("nutrientDailyValues")));
                    }
                }
                else if (row.DailyValue is { Length: > 0 } dailyValue)
                {
                    inside.Add((dailyValue, F("nutrientDailyValues")));
                }

                items.Add(Item(row, row.Level == 0 ? F("unindentedNutrientNames") : Regular, inside, nutrient));
            }

            foreach (PanelRow row in p.VitaminsAndMinerals)
            {
                List<(string, FaceMetrics)> inside = row.DailyValue is { Length: > 0 } dailyValue ? [(dailyValue, Regular)] : [];
                items.Add(Item(row, Regular, inside, nutrient));
            }

            // A comma after each part but the heading, in its last word's type; a period after the last.
            for (int i = 1; i < items.Count; i++)
            {
                (string text, FaceMetrics face, double size) = items[i][^1];
                items[i][^1] = (text + (i == items.Count - 1 ? "." : ","), face, size);
            }

            // ---- the lines ----
            var lines = new List<List<Piece>> { new() };
            foreach (List<Piece> item in items.Select(Pieces))
            {
                List<Piece> line = lines[^1];
                if (Fits([.. line, .. item]))
                {
                    line.AddRange(item);
                    continue;
                }

                if (Fits(item))
                {
                    lines.Add(item);
                    continue;
                }

                // Wider than a line: on from where the last part ended, breaking between its words.
                foreach (List<Piece> word in Words(item))
                {
                    if (line.Count > 0 && !Fits([.. line, .. word]))
                    {
                        line = [];
                        lines.Add(line);
                    }

                    if (line.Count == 0 && !Fits(word))
                    {
                        return Refuse(NeedsWidth($"\"{string.Concat(word.Select(piece => piece.Text))}\"", LineWidth(word), word.Max(piece => piece.Size)));
                    }

                    line.AddRange(word);
                }
            }

            var sheet = new Sheet();
            double baseline = double.NaN;
            double inkBottom = Top;
            foreach (List<Piece> line in lines.Where(line => line.Count > 0))
            {
                double size = line.Max(piece => piece.Size);
                double above = line.Max(piece => Ink(piece.Size).Above);
                double below = line.Max(piece => Ink(piece.Size).Below);
                baseline = double.IsNaN(baseline) ? Top + above : Math.Max(baseline + Pt(size) + Leading, inkBottom + Leading + above);
                foreach ((FormattedText text, double x) in Segments(line))
                {
                    sheet.Texts.Add((text, new Point(Left + x, baseline - text.Baseline)));
                }

                inkBottom = baseline + below;
            }

            // ---- under it: the statement (101.9(c)(6)), the footnote, the calories per gram ----
            foreach ((string? text, double size) in new[] { (p.NotSignificantSource, statement), (p.Footnote, footnote), (p.CaloriesPerGram, perGram) })
            {
                if (text is null)
                {
                    continue;
                }

                double widest = WidestWord(text, Regular, size);
                if (widest > Width + 0.01)
                {
                    return Refuse(NeedsWidth($"A word of \"{text}\"", widest, size));
                }

                (double above, double below) = Ink(size);
                FormattedText block = Wrapped(text, Regular, size, Width, Leading);
                double at = Math.Max(baseline + Pt(size) + Leading, inkBottom + Leading + above);
                var origin = new Point(Left, at - block.Baseline);
                sheet.Texts.Add((block, origin));
                inkBottom = Math.Max(origin.Y + block.Height + block.OverhangAfter, origin.Y + block.Baseline);
                baseline = inkBottom - below;
            }

            return Finish(sheet, inkBottom);
        }

        private static string NameAndAmount(PanelRow row) => row.Amount is { Length: > 0 } amount ? $"{row.Name} {amount}" : row.Name!;

        /// <summary>A nutrient's name, in its type; its amount; and what goes in its parentheses after them.</summary>
        private List<(string Text, FaceMetrics Face, double Size)> Item(
            PanelRow row, FaceMetrics nameFace, List<(string Text, FaceMetrics Face)> inside, double size)
        {
            var runs = new List<(string, FaceMetrics, double)> { (row.Name!, nameFace, size) };
            if (row.Amount is { Length: > 0 } amount)
            {
                runs.Add((" " + amount, Regular, size));
            }

            for (int i = 0; i < inside.Count; i++)
            {
                string text = inside[i].Text;
                if (i == 0)
                {
                    text = " (" + text;
                }

                if (i == inside.Count - 1)
                {
                    text += ")";
                }

                runs.Add((text, inside[i].Face, size));
            }

            return runs;
        }

        /// <summary>
        /// The runs of a part, as words: a word in two faces is two pieces with no space between.
        /// A space comes before the part's first word, after the part before it; none at a line's start.
        /// </summary>
        private static List<Piece> Pieces(List<(string Text, FaceMetrics Face, double Size)> runs)
        {
            var pieces = new List<Piece>();
            bool space = false;
            foreach ((string text, FaceMetrics face, double size) in runs)
            {
                string[] words = text.Split(' ');
                for (int w = 0; w < words.Length; w++)
                {
                    space |= w > 0;
                    if (words[w].Length == 0)
                    {
                        continue;
                    }

                    pieces.Add(new Piece(words[w], face, size, space || pieces.Count == 0));
                    space = false;
                }
            }

            return pieces;
        }

        private static IEnumerable<List<Piece>> Words(List<Piece> pieces)
        {
            List<Piece>? word = null;
            foreach (Piece piece in pieces)
            {
                if (word is null || piece.SpaceBefore)
                {
                    if (word is not null)
                    {
                        yield return word;
                    }

                    word = [];
                }

                word.Add(piece);
            }

            if (word is not null)
            {
                yield return word;
            }
        }

        private bool Fits(List<Piece> line) => LineWidth(line) <= Width + 0.01;

        private double LineWidth(List<Piece> line) =>
            Segments(line) is { Count: > 0 } segments ? segments[^1].X + segments[^1].Text.Width : 0;

        /// <summary>
        /// A line's pieces set as texts, one for each run of a face and size: a space inside a
        /// run is the run's own, and one between two runs is the width of a space in the second.
        /// </summary>
        private List<(FormattedText Text, double X)> Segments(List<Piece> line)
        {
            var segments = new List<(FormattedText, double)>();
            var text = new System.Text.StringBuilder();
            Piece? run = null;
            double x = 0;
            foreach (Piece piece in line)
            {
                if (run is { } same && same.Face == piece.Face && same.Size == piece.Size)
                {
                    text.Append(piece.SpaceBefore ? " " : string.Empty).Append(piece.Text);
                    continue;
                }

                if (run is { } done)
                {
                    FormattedText set = Text(text.ToString(), done.Face, done.Size);
                    segments.Add((set, x));
                    x += set.Width + (piece.SpaceBefore ? Text(" ", piece.Face, piece.Size).WidthIncludingTrailingWhitespace : 0);
                }

                run = piece;
                text.Clear().Append(piece.Text);
            }

            if (run is { } last)
            {
                segments.Add((Text(text.ToString(), last.Face, last.Size), x));
            }

            return segments;
        }
    }

    /// <summary>
    /// The tabular display with dual columns, 21 CFR 101.9(e)(6)(ii), as its sample sets it: the
    /// heading, servings and serving size in a block on the left, and under them "Calories" and
    /// each column's figure side by side, its basis under it and a vertical line between; the
    /// nutrients in two groups, each with the names and, for each column, its heading over the
    /// Daily Value heading, then each line's amount set left and daily value set right; after a
    /// bar, the vitamins and minerals in the same columns, shared between the groups, and a
    /// vertical line between the groups. The footnote goes beneath after a bar, as (d)(9) puts it
    /// and the sample sets it. The bars and hairlines stop short of each column, as the sample
    /// draws them; it draws no line between a group's own columns.
    /// </summary>
    private sealed class TabularColumns(NutritionPanel panel, FaceMetrics regular, FaceMetrics bold, Rect box, int dpi, PanelGraphicsRules graphics)
        : Builder(panel, regular, bold, box, dpi, graphics)
    {
        private double _servings;
        private double _servingSize;
        private double _columnHeading;
        private double _dvHeader;
        private double _basis;
        private double _calories;
        private double _caloriesAmount;
        private double _nutrient;
        private double _statement;
        private double _footnote;
        private double _perGram;
        private string[] _headingLines = [];
        private double _block;
        private double _gap;
        private double _names;
        private double _values;
        private double[] _figures = [];
        private List<PanelRow>[] _groups = [];
        private List<PanelRow>[] _vitamins = [];

        /// <summary>A trial layout, and how far down each part of it reaches.</summary>
        private sealed record Arrangement(Sheet Sheet, double LeftBottom, double RestBottom, double Bottom);

        public override (Layout? Layout, string? Refusal) Build()
        {
            NutritionPanel p = Panel;
            List<PanelColumn> columns = p.Columns!;
            int n = columns.Count;

            // ---- the sizes ----
            _servings = p.Servings is { } s ? Size(Display.ServingsPerContainerPoints.Value, (Regular, s)) : 0;
            _servingSize = Size(Display.ServingSizePoints.Value, (F("servingSize"), p.ServingSize!.Label!), (F("servingSize"), p.ServingSize.Amount!));
            _columnHeading = Size(Law.ColumnHeadingPoints.Value, [.. columns.Select(c => (F("columnHeadings"), c.Heading!))]);
            _dvHeader = Size(Law.DailyValueHeadingPoints.Value, (F("dailyValueHeading"), p.DailyValueHeading!));
            string[] bases = [.. columns.Select(c => c.Calories!.Basis).OfType<string>()];
            _basis = bases.Length > 0 ? Size(Law.AmountPerServingPoints.Value, [.. bases.Select(b => (F("caloriesBasis"), b))]) : 0;
            _calories = Size(Display.CaloriesPoints.Value, (F("calories"), p.Calories!.Label!));
            _caloriesAmount = Size(Display.CaloriesAmountPoints.Value, [.. columns.Select(c => (F("caloriesAmount"), c.Calories!.Amount!))]);
            _nutrient = Size(Law.NutrientPoints.Value, NutrientTexts());
            _statement = p.NotSignificantSource is { } ns ? Size(Law.NotSignificantSourcePoints.Value, (Regular, ns)) : 0;
            _footnote = p.Footnote is { } fn ? Size(Law.FootnotePoints.Value, (Regular, fn)) : 0;
            _perGram = PerGramSize();

            // 101.9(d)(2): no smaller than all other print but the calories figures; (d)(2) excepts
            // (e)(6)(ii) from full width, and its sample sets it on two lines.
            double headingLeast = Size(
                new[] { _servings, _servingSize, _columnHeading, _dvHeader, _basis, _calories, _nutrient, _statement, _footnote, _perGram }.Max(),
                (F("heading"), p.Heading!));
            _headingLines = HeadingLines(p.Heading!, headingLeast);
            _gap = Graphics.ColumnGapEms.Value * Pt(_nutrient);

            // ---- the widths: the block, then the groups, their names and columns as wide in each ----
            _figures = [.. columns.Select(c => Math.Max(
                Text(c.Calories!.Amount!, F("caloriesAmount"), _caloriesAmount).Width,
                c.Calories.Basis is { } basis ? Text(basis, F("caloriesBasis"), _basis).Width : 0))];
            _block = new[]
            {
                Text(p.ServingSize.Label!, F("servingSize"), _servingSize).Width,
                Text(p.ServingSize.Amount!, F("servingSize"), _servingSize).Width,
                Text(p.Calories.Label!, F("calories"), _calories).Width,
                _figures.Sum() + ((n - 1) * _gap),
                _servings > 0 ? WidestWord(p.Servings!, Regular, _servings) : 0,
                HeadingWidth(headingLeast),
            }.Max();

            _groups = Groups(p.Nutrients);
            int k = _groups.Length;
            int firstShare = (p.VitaminsAndMinerals.Count + k - 1) / k;
            _vitamins = k == 1 ? [p.VitaminsAndMinerals] : [p.VitaminsAndMinerals[..firstShare], p.VitaminsAndMinerals[firstShare..]];
            List<(PanelRow Row, bool Vitamin)> rows = [.. p.Nutrients.Select(r => (r, false)), .. p.VitaminsAndMinerals.Select(r => (r, true))];
            _names = rows.Max(r => Indent(r.Row, _nutrient) + Name(r.Row, r.Vitamin, _nutrient).Width);
            _values = Text(p.DailyValueHeading!, F("dailyValueHeading"), _dvHeader).Width;
            for (int i = 0; i < n; i++)
            {
                _values = Math.Max(_values, WidestWord(columns[i].Heading!, F("columnHeadings"), _columnHeading));
                foreach ((PanelRow row, bool vitamin) in rows)
                {
                    (FormattedText? amount, FormattedText? dv) = Value(row.Values![i], vitamin, _nutrient);
                    _values = Math.Max(_values, (amount?.Width ?? 0) + (amount is null || dv is null ? 0 : Gap(_nutrient)) + (dv?.Width ?? 0));
                }
            }

            double area = (k * (_names + (n * (_gap + _values)))) + ((k - 1) * _gap);
            double under = new[]
            {
                p.Footnote is { } note ? WidestWord(note, Regular, _footnote) : 0,
                p.NotSignificantSource is { } statement ? WidestWord(statement, Regular, _statement) : 0,
                p.CaloriesPerGram is { } perGram ? Text(perGram, Regular, _perGram).Width : 0,
                PerGramLinesWidth(_perGram),
            }.Max();
            double need = _block + _gap + Math.Max(area, under);
            if (need > Width + 0.01)
            {
                return Refuse(
                    $"the tabular panel needs {need / 96:0.000}\" of width at its smallest lawful type, " +
                    $"and the panel has {Width / 96:0.000}\" inside its box; make the element wider");
            }

            // What is over goes to every column alike, the names' too.
            double spare = (Width - _block - _gap - area) / (k * (n + 1));
            _names += spare;
            _values += spare;

            // ---- the heading: as wide as the block, as the sample sets it, unless that makes the block the tallest part ----
            double dot = 72.0 / Dpi;
            double heading = headingLeast;
            int steps = (int)Math.Floor(((headingLeast * (_block / HeadingWidth(headingLeast))) - headingLeast) / dot);
            while (steps > 0 && HeadingWidth(headingLeast + (steps * dot)) > _block + 0.01)
            {
                steps--;
            }

            if (steps > 0)
            {
                int lo = 0;
                int hi = steps;
                while (lo < hi)
                {
                    int mid = (lo + hi + 1) / 2;
                    Arrangement trial = Arrange(headingLeast + (mid * dot));
                    if (trial.LeftBottom <= trial.RestBottom + 0.01)
                    {
                        lo = mid;
                    }
                    else
                    {
                        hi = mid - 1;
                    }
                }

                heading = headingLeast + (lo * dot);
            }

            Arrangement arranged = Arrange(heading);
            return Finish(arranged.Sheet, arranged.Bottom);
        }

        private Arrangement Arrange(double heading)
        {
            NutritionPanel p = Panel;
            List<PanelColumn> columns = p.Columns!;
            int n = columns.Count;
            var sheet = new Sheet();
            double line = Snap(Graphics.ColumnLinePoints.Value);

            // ---- the block on the left ----
            Flow left = NewFlow(sheet, Left, Left + _block);
            FormattedText[] lines = [.. _headingLines.Select(text => Text(text, F("heading"), heading))];
            left.First([(lines[0], Left)], heading, Top);
            foreach (FormattedText text in lines.Skip(1))
            {
                left.Line([(text, Left)], heading, Leading);
            }

            FormattedText label = Text(p.ServingSize!.Label!, F("servingSize"), _servingSize);
            FormattedText amount = Text(p.ServingSize.Amount!, F("servingSize"), _servingSize);
            if (_servings > 0)
            {
                left.BlockAfterHairline(Wrapped(p.Servings!, Regular, _servings, _block, Leading), _servings, Leading, Clearance);
                left.Line([(label, Left)], _servingSize, Leading);
            }
            else
            {
                left.AfterHairline([(label, Left)], _servingSize, Leading, Clearance, Left);
            }

            left.Line([(amount, Left)], _servingSize, Leading);

            // "Calories", and under it each column's figure side by side, its basis under it, a vertical line between.
            int textsFrom = sheet.Texts.Count;
            int rulesFrom = sheet.Rules.Count;
            (double labelAbove, double labelBelow) = Ink(_calories);
            (double figureAbove, double figureBelow) = Ink(_caloriesAmount);
            (double basisAbove, double basisBelow) = _basis > 0 ? Ink(_basis) : (0, 0);
            double labelDy = -Math.Max(Pt(_caloriesAmount) + Leading, labelBelow + Leading + figureAbove);
            double basisDy = _basis > 0 ? Math.Max(Pt(_basis) + Leading, figureBelow + Leading + basisAbove) : 0;
            double above = Math.Max(figureAbove, labelAbove - labelDy);
            double below = _basis > 0 ? basisDy + basisBelow : figureBelow;
            var parts = new List<(FormattedText, double, double)> { (Text(p.Calories!.Label!, F("calories"), _calories), Left, labelDy) };
            var dividers = new List<double>();
            double x = Left;
            for (int i = 0; i < n; i++)
            {
                parts.Add((Text(columns[i].Calories!.Amount!, F("caloriesAmount"), _caloriesAmount), x, 0));
                if (columns[i].Calories!.Basis is { } basis)
                {
                    parts.Add((Text(basis, F("caloriesBasis"), _basis), x, basisDy));
                }

                x += _figures[i];
                if (i < n - 1)
                {
                    dividers.Add(SnapY(x + ((_gap - line) / 2)));
                    x += _gap;
                }
            }

            left.GroupAfterHairline([.. parts], above, below, above + Leading, Clearance);
            double dividerTop = SnapY(left.Baseline - figureAbove);
            foreach (double at in dividers)
            {
                sheet.Rules.Add(new Rect(at, dividerTop, line, SnapY(left.Baseline + below) - dividerTop));
            }

            int textsTo = sheet.Texts.Count;
            int rulesTo = sheet.Rules.Count;

            // ---- the nutrients in their groups, each under the columns' headings ----
            double areaLeft = Left + _block + _gap;
            int k = _groups.Length;
            double group = _names + (n * (_gap + _values));
            double bar = Snap(Graphics.TabularBarPoints.Value);
            double headerSize = Math.Max(_columnHeading, _dvHeader);
            List<string>[] headings = [.. columns.Select(c => Wrap(c.Heading!, F("columnHeadings"), _columnHeading, _values))];
            int most = headings.Max(h => h.Count);
            var flows = new List<Flow>();
            var froms = new List<double[]>();
            double rowsBottom = Top;
            for (int g = 0; g < k; g++)
            {
                double x0 = areaLeft + (g * (group + _gap));
                double[] from = [.. Enumerable.Range(0, n).Select(i => x0 + _names + _gap + (i * (_values + _gap)))];
                Flow flow = NewFlow(sheet, x0, x0 + group);
                flow.Spans = [(x0, x0 + _names), .. from.Select(at => (at, at + _values))];

                // Each column's heading over the Daily Value heading, set right, the headings' last lines on one baseline.
                for (int j = 0; j <= most; j++)
                {
                    var header = new List<(FormattedText, double)>();
                    for (int i = 0; i < n; i++)
                    {
                        int at = j - (most - headings[i].Count);
                        FormattedText? text = j == most ? Text(p.DailyValueHeading!, F("dailyValueHeading"), _dvHeader)
                            : at >= 0 ? Text(headings[i][at], F("columnHeadings"), _columnHeading) : null;
                        if (text is not null)
                        {
                            header.Add((text, from[i] + _values - text.Width));
                        }
                    }

                    if (j == 0)
                    {
                        flow.First([.. header], headerSize, Top);
                    }
                    else
                    {
                        flow.Line([.. header], headerSize, Leading);
                    }
                }

                flow.Bar(bar, Clearance);
                Place(flow, _groups[g], vitamin: false, from);
                rowsBottom = Math.Max(rowsBottom, flow.InkBottom);
                flows.Add(flow);
                froms.Add(from);
            }

            // 101.9(d)(8): a bar, then the vitamins and minerals in the same columns, shared between the groups.
            double bottom = rowsBottom;
            if (p.VitaminsAndMinerals.Count > 0)
            {
                for (int g = 0; g < k; g++)
                {
                    flows[g].AddRule(rowsBottom + Clearance, bar, flows[g].Left);
                    flows[g].InkBottom = flows[g].RuleBottom;
                    Place(flows[g], _vitamins[g], vitamin: true, froms[g]);
                    bottom = Math.Max(bottom, flows[g].InkBottom);
                }
            }

            // A vertical line between the groups, from the top to their last line, as the sample draws it.
            for (int g = 1; g < k; g++)
            {
                double at = SnapY(flows[g].Left - ((_gap + line) / 2));
                sheet.Rules.Add(new Rect(at, SnapY(Top), line, SnapY(bottom) - SnapY(Top)));
            }

            // ---- beneath: the statement and the footnote after a bar (101.9(d)(9)), the calories per gram ----
            double areaWidth = (k * group) + ((k - 1) * _gap);
            Flow rest = NewFlow(sheet, areaLeft, areaLeft + areaWidth);
            rest.InkBottom = bottom;
            if (p.Footnote is not null || p.NotSignificantSource is not null)
            {
                rest.Bar(Snap(Graphics.FootnoteBarPoints.Value), Clearance);
                if (p.NotSignificantSource is { } statement)
                {
                    rest.Block(Wrapped(statement, Regular, _statement, areaWidth, Leading), _statement, FootClearance);
                }

                if (p.Footnote is { } note)
                {
                    FormattedText text = Wrapped(note, Regular, _footnote, areaWidth, Leading);
                    if (p.NotSignificantSource is null)
                    {
                        rest.Block(text, _footnote, FootClearance);
                    }
                    else
                    {
                        rest.BlockAfterHairline(text, _footnote, Leading, FootClearance);
                    }
                }
            }

            if (p.CaloriesPerGram is { } perGram)
            {
                rest.AfterHairline([(Text(perGram, Regular, _perGram), areaLeft)], _perGram, Leading, FootClearance, areaLeft);
                PerGramLines(rest, _perGram);
            }

            // The calories sit at the bottom of the block, level with the last line beside them, as in the sample.
            double leftBottom = left.InkBottom;
            double end = Math.Max(leftBottom, rest.InkBottom);
            double drop = Math.Floor((end - leftBottom) * Dpi / 96.0) * 96.0 / Dpi;
            if (drop > 0)
            {
                for (int i = textsFrom; i < textsTo; i++)
                {
                    (FormattedText text, Point origin) = sheet.Texts[i];
                    sheet.Texts[i] = (text, new Point(origin.X, origin.Y + drop));
                }

                for (int i = rulesFrom; i < rulesTo; i++)
                {
                    Rect rule = sheet.Rules[i];
                    rule.Offset(0, drop);
                    sheet.Rules[i] = rule;
                }
            }

            return new Arrangement(sheet, leftBottom, rest.InkBottom, end);
        }

        /// <summary>A group's lines: the first after the bar over them, the rest under a hairline, the one above Added Sugars from its indent.</summary>
        private void Place(Flow flow, List<PanelRow> rows, bool vitamin, double[] from)
        {
            bool first = true;
            foreach (PanelRow row in rows)
            {
                double indent = Indent(row, _nutrient);
                List<(FormattedText, double)> parts = [(Name(row, vitamin, _nutrient), flow.Left + indent)];
                for (int i = 0; i < from.Length; i++)
                {
                    (FormattedText? amount, FormattedText? dv) = Value(row.Values![i], vitamin, _nutrient);
                    if (amount is not null)
                    {
                        parts.Add((amount, from[i]));
                    }

                    if (dv is not null)
                    {
                        parts.Add((dv, from[i] + _values - dv.Width));
                    }
                }

                if (first)
                {
                    flow.AfterRule([.. parts], _nutrient, Clearance);
                }
                else
                {
                    flow.AfterHairline([.. parts], _nutrient, NutrientLeading, Clearance, row.Level >= PanelRow.DeepestLevel ? flow.Left + indent : flow.Left);
                }

                first = false;
            }
        }

        private double HeadingWidth(double size) => _headingLines.Max(text => Text(text, F("heading"), size).Width);
    }

    /// <summary>
    /// The tabular displays, 21 CFR 101.9(d)(11)(iii) and (j)(13)(ii)(A)(1), as their samples set
    /// them: the heading, servings, serving size and calories in a block on the left; the
    /// nutrients in two columns, each under its own headings; the vitamins and minerals on a line
    /// under both. The footnote, where there is one, goes on the right with no line before it,
    /// as the sample of (d)(11)(iii) sets it, or beneath the vitamins and minerals after a bar,
    /// as (d)(9) puts it: whichever leaves the panel shorter.
    /// </summary>
    private sealed class Tabular(NutritionPanel panel, FaceMetrics regular, FaceMetrics bold, Rect box, int dpi, PanelGraphicsRules graphics)
        : Builder(panel, regular, bold, box, dpi, graphics)
    {
        private double _servings;
        private double _servingSize;
        private double _header;
        private double _dvHeader;
        private double _basis;
        private double _calories;
        private double _caloriesAmount;
        private double _nutrient;
        private double _statement;
        private double _footnote;
        private double _perGram;
        private string[] _headingLines = [];
        private double _block;
        private double _gap;
        private List<PanelRow>[] _columns = [];

        /// <summary>A trial layout, and how far down each part of it reaches.</summary>
        private sealed record Arrangement(Sheet Sheet, double LeftBottom, double RestBottom, double FootnoteBottom, double Bottom);

        public override (Layout? Layout, string? Refusal) Build()
        {
            NutritionPanel p = Panel;

            // ---- the sizes ----
            _servings = p.Servings is { } s ? Size(Display.ServingsPerContainerPoints.Value, (Regular, s)) : 0;
            _servingSize = Size(Display.ServingSizePoints.Value, (F("servingSize"), p.ServingSize!.Label!), (F("servingSize"), p.ServingSize.Amount!));
            _header = Size(Law.AmountPerServingPoints.Value, (F("amountPerServing"), p.AmountPerServing!));
            _dvHeader = Size(Law.DailyValueHeadingPoints.Value, (F("dailyValueHeading"), p.DailyValueHeading!));
            _basis = p.Calories!.Basis is { } b ? Size(Law.AmountPerServingPoints.Value, (F("caloriesBasis"), b)) : 0;
            _calories = Size(Display.CaloriesPoints.Value, (F("calories"), p.Calories.Label!));
            _caloriesAmount = Size(Display.CaloriesAmountPoints.Value, (F("caloriesAmount"), p.Calories.Amount!));
            _nutrient = Size(Law.NutrientPoints.Value, NutrientTexts());
            _statement = p.NotSignificantSource is { } n ? Size(Law.NotSignificantSourcePoints.Value, (Regular, n)) : 0;
            _footnote = p.Footnote is { } f ? Size(Law.FootnotePoints.Value, (Regular, f)) : 0;
            _perGram = PerGramSize();

            // 101.9(d)(2): no smaller than all other print but the calories figure. Not full
            // width: (d)(2) excepts the tabular displays, whose samples set it on two lines.
            double headingLeast = Size(
                new[] { _servings, _servingSize, _header, _dvHeader, _basis, _calories, _nutrient, _statement, _footnote, _perGram }.Max(),
                (F("heading"), p.Heading!));
            _headingLines = HeadingLines(p.Heading!, headingLeast);

            // ---- the widths ----
            FormattedText caloriesLabel = Text(p.Calories.Label!, F("calories"), _calories);
            double basisWidth = p.Calories.Basis is { } basis ? Text(basis, F("caloriesBasis"), _basis).Width : 0;
            double caloriesWidth = Math.Max(caloriesLabel.Width, basisWidth) + Gap(_calories) + Text(p.Calories.Amount!, F("caloriesAmount"), _caloriesAmount).Width;
            _block = new[]
            {
                Text(p.ServingSize.Label!, F("servingSize"), _servingSize).Width,
                Text(p.ServingSize.Amount!, F("servingSize"), _servingSize).Width,
                caloriesWidth,
                _servings > 0 ? WidestWord(p.Servings!, Regular, _servings) : 0,
                HeadingWidth(headingLeast),
            }.Max();

            _columns = Groups(p.Nutrients);
            int k = _columns.Length;
            _gap = Graphics.ColumnGapEms.Value * Pt(_nutrient);
            double natural = Text(p.AmountPerServing!, F("amountPerServing"), _header).Width + Gap(Math.Max(_header, _dvHeader))
                + Text(p.DailyValueHeading!, F("dailyValueHeading"), _dvHeader).Width;
            natural = Math.Max(natural, p.Nutrients.Max(row => RowWidth(Row(row, vitamin: false, _nutrient), _nutrient)));

            // What runs under every column: no item, word or line of it may be wider than they are together.
            double under = p.VitaminsAndMinerals.Count == 0 ? 0 : p.VitaminsAndMinerals.Max(row => Text(Item(row), Regular, _nutrient).Width);
            under = Math.Max(under, p.NotSignificantSource is { } statement ? WidestWord(statement, Regular, _statement) : 0);
            under = Math.Max(under, p.CaloriesPerGram is { } perGram ? Text(perGram, Regular, _perGram).Width : 0);
            under = Math.Max(under, PerGramLinesWidth(_perGram));
            natural = Math.Max(natural, (under - ((k - 1) * _gap)) / k);

            double columns = (k * natural) + ((k - 1) * _gap);
            double need = _block + _gap + columns;
            if (need > Width + 0.01)
            {
                return Refuse(
                    $"the tabular panel needs {need / 96:0.000}\" of width at its smallest lawful type, " +
                    $"and the panel has {Width / 96:0.000}\" inside its box; make the element wider");
            }

            // ---- the footnote: beside the nutrients in the narrowest column no taller than the rest, or beneath them ----
            double available = Width - _block - _gap;
            double footnoteWidth = 0;
            bool beside = false;
            if (_footnote > 0)
            {
                bool Fits(double width)
                {
                    Arrangement trial = Arrange(ColumnWidth(width), width, headingLeast, beside: true);
                    return trial.FootnoteBottom <= Math.Max(trial.LeftBottom, trial.RestBottom) + 0.01;
                }

                double lo = WidestWord(p.Footnote!, Regular, _footnote);
                double hi = available - columns - _gap;
                if (hi >= lo - 0.01)
                {
                    if (Fits(lo))
                    {
                        hi = lo;
                    }
                    else
                    {
                        for (int i = 0; i < 24 && hi - lo > 0.25; i++)
                        {
                            double mid = (lo + hi) / 2;
                            if (Fits(mid))
                            {
                                hi = mid;
                            }
                            else
                            {
                                lo = mid;
                            }
                        }
                    }

                    double besideBottom = Arrange(ColumnWidth(hi), hi, headingLeast, beside: true).Bottom;
                    double beneathBottom = Arrange(ColumnWidth(0), 0, headingLeast, beside: false).Bottom;
                    beside = besideBottom <= beneathBottom + 0.01;
                    footnoteWidth = beside ? hi : 0;
                }
            }

            double columnWidth = ColumnWidth(footnoteWidth);

            // ---- the heading: as wide as the block, as the samples set it, unless that makes the block the tallest part ----
            double dot = 72.0 / Dpi;
            double heading = headingLeast;
            int steps = (int)Math.Floor(((headingLeast * (_block / HeadingWidth(headingLeast))) - headingLeast) / dot);
            while (steps > 0 && HeadingWidth(headingLeast + (steps * dot)) > _block + 0.01)
            {
                steps--;
            }

            bool NoTaller(int step)
            {
                Arrangement trial = Arrange(columnWidth, footnoteWidth, headingLeast + (step * dot), beside);
                return trial.LeftBottom <= Math.Max(trial.RestBottom, trial.FootnoteBottom) + 0.01;
            }

            if (steps > 0)
            {
                int lo = 0;
                int hi = steps;
                while (lo < hi)
                {
                    int mid = (lo + hi + 1) / 2;
                    if (NoTaller(mid))
                    {
                        lo = mid;
                    }
                    else
                    {
                        hi = mid - 1;
                    }
                }

                heading = headingLeast + (lo * dot);
            }

            Arrangement arranged = Arrange(columnWidth, footnoteWidth, heading, beside);
            return Finish(arranged.Sheet, arranged.Bottom);

            double ColumnWidth(double footnote) => (available - (footnote > 0 ? footnote + _gap : 0) - ((k - 1) * _gap)) / k;
        }

        private Arrangement Arrange(double columnWidth, double footnoteWidth, double heading, bool beside)
        {
            NutritionPanel p = Panel;
            var sheet = new Sheet();

            // ---- the block on the left ----
            Flow left = NewFlow(sheet, Left, Left + _block);
            FormattedText[] lines = [.. _headingLines.Select(line => Text(line, F("heading"), heading))];
            left.First([(lines[0], Left)], heading, Top);
            foreach (FormattedText line in lines.Skip(1))
            {
                left.Line([(line, Left)], heading, Leading);
            }

            FormattedText label = Text(p.ServingSize!.Label!, F("servingSize"), _servingSize);
            FormattedText amount = Text(p.ServingSize.Amount!, F("servingSize"), _servingSize);
            if (_servings > 0)
            {
                left.BlockAfterHairline(Wrapped(p.Servings!, Regular, _servings, _block, Leading), _servings, Leading, Clearance);
                left.Line([(label, Left)], _servingSize, Leading);
            }
            else
            {
                left.AfterHairline([(label, Left)], _servingSize, Leading, Clearance, Left);
            }

            left.Line([(amount, Left)], _servingSize, Leading);

            // "Calories", "per serving" under it, and the figure on the last line's baseline, at the block's right.
            int textsFrom = sheet.Texts.Count;
            int rulesFrom = sheet.Rules.Count;
            FormattedText caloriesLabel = Text(p.Calories!.Label!, F("calories"), _calories);
            FormattedText figure = Text(p.Calories.Amount!, F("caloriesAmount"), _caloriesAmount);
            (double labelAbove, double labelBelow) = Ink(_calories);
            (double figureAbove, double figureBelow) = Ink(_caloriesAmount);
            double labelDy = 0;
            double below = Math.Max(labelBelow, figureBelow);
            var parts = new List<(FormattedText, double, double)>();
            if (p.Calories.Basis is { } basis)
            {
                (double basisAbove, double basisBelow) = Ink(_basis);
                labelDy = -Math.Max(Pt(_basis) + Leading, labelBelow + Leading + basisAbove);
                parts.Add((Text(basis, F("caloriesBasis"), _basis), Left, 0));
                below = Math.Max(basisBelow, figureBelow);
            }

            double above = Math.Max(figureAbove, labelAbove - labelDy);
            parts.Add((caloriesLabel, Left, labelDy));
            parts.Add((figure, Left + _block - figure.Width, 0));
            left.GroupAfterHairline([.. parts], above, below, above + Leading, Clearance);
            int textsTo = sheet.Texts.Count;
            int rulesTo = sheet.Rules.Count;

            // ---- the nutrients, in columns ----
            double areaLeft = Left + _block + _gap;
            double areaWidth = (_columns.Length * columnWidth) + ((_columns.Length - 1) * _gap);
            double headerSize = Math.Max(_header, _dvHeader);
            double bar = Snap(Graphics.TabularBarPoints.Value);
            var flows = new List<Flow>();
            double rowsTop = Top;
            double columnsBottom = Top;
            for (int c = 0; c < _columns.Length; c++)
            {
                double x = areaLeft + (c * (columnWidth + _gap));
                Flow column = NewFlow(sheet, x, x + columnWidth);
                FormattedText perServing = Text(p.AmountPerServing!, F("amountPerServing"), _header);
                FormattedText dvHeading = Text(p.DailyValueHeading!, F("dailyValueHeading"), _dvHeader);
                column.First([(perServing, x), (dvHeading, x + columnWidth - dvHeading.Width)], headerSize, Top);
                column.Bar(bar, Clearance);
                rowsTop = column.RuleBottom;
                bool first = true;
                foreach (PanelRow row in _columns[c])
                {
                    (FormattedText name, FormattedText? dv, double indent) = Row(row, vitamin: false, _nutrient);
                    List<(FormattedText, double)> line = [(name, x + indent)];
                    if (dv is not null)
                    {
                        line.Add((dv, x + columnWidth - dv.Width));
                    }

                    if (first)
                    {
                        column.AfterRule([.. line], _nutrient, Clearance);
                    }
                    else
                    {
                        // As in the vertical display, the rule above Added Sugars starts at its indent.
                        column.AfterHairline([.. line], _nutrient, NutrientLeading, Clearance, row.Level >= PanelRow.DeepestLevel ? x + indent : x);
                    }

                    first = false;
                }

                columnsBottom = Math.Max(columnsBottom, column.InkBottom);
                flows.Add(column);
            }

            // ---- under the columns: a bar across each (101.9(d)(8)), the vitamins and minerals, the statement ----
            Flow rest = NewFlow(sheet, areaLeft, areaLeft + areaWidth);
            rest.InkBottom = columnsBottom;
            bool vitamins = p.VitaminsAndMinerals.Count > 0;
            bool beneath = p.Footnote is not null && !beside;
            if (vitamins || beneath || p.NotSignificantSource is not null)
            {
                foreach (Flow column in flows)
                {
                    column.AddRule(columnsBottom + Clearance, bar, column.Left);
                }

                rest.RuleBottom = flows[0].RuleBottom;
                rest.InkBottom = rest.RuleBottom;
            }

            if (vitamins)
            {
                bool first = true;
                foreach (string line in VitaminLines(areaWidth))
                {
                    FormattedText text = Text(line, Regular, _nutrient);
                    if (first)
                    {
                        rest.AfterRule([(text, areaLeft)], _nutrient, Clearance);
                    }
                    else
                    {
                        rest.Line([(text, areaLeft)], _nutrient, NutrientLeading);
                    }

                    first = false;
                }
            }

            if (beneath)
            {
                // 101.9(d)(9): beneath the vitamins and minerals, set off by a bar; the statement
                // above it and a hairline between, as in the vertical display.
                if (vitamins)
                {
                    rest.Bar(Snap(Graphics.FootnoteBarPoints.Value), Clearance);
                }

                FormattedText footnote = Wrapped(p.Footnote!, Regular, _footnote, areaWidth, Leading);
                if (p.NotSignificantSource is { } statement)
                {
                    rest.Block(Wrapped(statement, Regular, _statement, areaWidth, Leading), _statement, FootClearance);
                    rest.BlockAfterHairline(footnote, _footnote, Leading, FootClearance);
                }
                else
                {
                    rest.Block(footnote, _footnote, FootClearance);
                }
            }
            else if (p.NotSignificantSource is { } statement)
            {
                FormattedText text = Wrapped(statement, Regular, _statement, areaWidth, Leading);
                if (vitamins)
                {
                    rest.BlockAfterHairline(text, _statement, Leading, Clearance);
                }
                else
                {
                    rest.Block(text, _statement, Clearance);
                }
            }

            if (p.CaloriesPerGram is { } perGram)
            {
                rest.AfterHairline([(Text(perGram, Regular, _perGram), areaLeft)], _perGram, Leading, beneath ? FootClearance : Clearance, areaLeft);
                PerGramLines(rest, _perGram);
            }

            // ---- the footnote, beside the nutrients ----
            double footnoteBottom = Top;
            if (beside && p.Footnote is { } note)
            {
                double x = areaLeft + areaWidth + _gap;
                Flow footnote = NewFlow(sheet, x, x + footnoteWidth);
                footnote.RuleBottom = rowsTop;
                footnote.InkBottom = rowsTop;
                footnote.Block(Wrapped(note, Regular, _footnote, footnoteWidth, Leading), _footnote, Clearance);
                footnoteBottom = footnote.InkBottom;
            }

            // The calories sit at the bottom of the block, level with the last line beside them, as in the samples.
            double leftBottom = left.InkBottom;
            double bottom = Math.Max(leftBottom, Math.Max(rest.InkBottom, footnoteBottom));
            double drop = Math.Floor((bottom - leftBottom) * Dpi / 96.0) * 96.0 / Dpi;
            if (drop > 0)
            {
                for (int i = textsFrom; i < textsTo; i++)
                {
                    (FormattedText text, Point origin) = sheet.Texts[i];
                    sheet.Texts[i] = (text, new Point(origin.X, origin.Y + drop));
                }

                for (int i = rulesFrom; i < rulesTo; i++)
                {
                    Rect rule = sheet.Rules[i];
                    rule.Offset(0, drop);
                    sheet.Rules[i] = rule;
                }
            }

            return new Arrangement(sheet, leftBottom, rest.InkBottom, footnoteBottom, bottom);
        }

        private double HeadingWidth(double size) => _headingLines.Max(line => Text(line, F("heading"), size).Width);

        /// <summary>"Vitamin D 0mcg 0%", one of the line under the columns.</summary>
        /// <summary>The vitamins and minerals, a bullet between each, broken only between them, as the samples break them.</summary>
        private List<string> VitaminLines(double width)
        {
            var lines = new List<string>();
            string line = string.Empty;
            foreach (string item in Panel.VitaminsAndMinerals.Select(Item))
            {
                string longer = line.Length == 0 ? item : line + Bullet + item;
                if (line.Length > 0 && Text(longer, Regular, _nutrient).Width > width + 0.01)
                {
                    lines.Add(line);
                    line = item;
                }
                else
                {
                    line = longer;
                }
            }

            lines.Add(line);
            return lines;
        }
    }
}
