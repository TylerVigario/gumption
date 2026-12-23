using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Gumption.Nutrition;
using Gumption.Typography;
using Gumption.Typography.Rules;

namespace Gumption.Rendering;

/// <summary>
/// Lays out a finished Nutrition Facts panel in the standard vertical display, 21 CFR
/// 101.9(d)(12), at the printer's resolution (D22).
/// </summary>
/// <remarks>
/// <para>
/// <b>Type.</b> Each part prints at the size 101.9(d) sets for it, raised where that size
/// would put its letters under 101.2(c)'s 1/16" in its face, and rounded up to whole printer
/// dots. The heading is no smaller than any other type but the calories figure, and set the
/// panel's full width unless that does not fit. Nothing is ever made smaller to fit: a panel
/// that does not fit its element is refused, and says what it needs.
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

    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

    /// <summary>A panel laid out: its text and its rules, in DIU, and the smallest type in it.</summary>
    internal sealed record Layout(
        IReadOnlyList<(FormattedText Text, Point Origin)> Texts,
        IReadOnlyList<Rect> Rules,
        Points SmallestSize,
        Points SmallestFloor,
        double Height);

    public static (Layout? Layout, string? Refusal) Lay(
        NutritionPanel panel, FaceMetrics regular, FaceMetrics bold, Rect box, int dpi, PanelGraphicsRules graphics)
    {
        var builder = new Builder(panel, regular, bold, box, dpi, graphics, fullWidthHeading: true);
        (Layout? layout, string? refusal) = builder.Build();
        if (layout is not null && layout.Height > box.Height + 0.01 && builder.HeadingWasWidened)
        {
            // "Unless impractical": a heading set full width that leaves no room for the rest is.
            (layout, refusal) = new Builder(panel, regular, bold, box, dpi, graphics, fullWidthHeading: false).Build();
        }

        if (layout is not null && layout.Height > box.Height + 0.01)
        {
            return (null,
                $"the Nutrition Facts panel needs {layout.Height / 96:0.000}\" of height at its smallest lawful type, " +
                $"and the element is {box.Height / 96:0.000}\"; make the element taller or wider");
        }

        return (layout, refusal);
    }

    private sealed class Builder(
        NutritionPanel panel, FaceMetrics regular, FaceMetrics bold, Rect box, int dpi, PanelGraphicsRules graphics, bool fullWidthHeading)
    {
        private readonly StandardDisplayRules _law = RulePack.UsFda.NutritionFacts.Standard;
        private readonly Dictionary<(FaceMetrics, LetterCase), double> _floors = [];
        private readonly Dictionary<(Typeface, double), (double Above, double Below)> _ink = [];
        private readonly List<(FormattedText, Point)> _texts = [];
        private readonly List<Rect> _rules = [];
        private double _smallest = double.MaxValue;
        private double _smallestFloor;

        // Where the flow is: the last line's baseline and the bottom of its ink, or the bottom of the last rule.
        private double _baseline;
        private double _inkBottom;
        private double _ruleBottom = double.NaN;

        public bool HeadingWasWidened { get; private set; }

        private double Left => box.X + Snap(graphics.BoxPoints.Value) + Pt(graphics.BoxClearancePoints.Value);

        private double Width => box.Width - (2 * (Snap(graphics.BoxPoints.Value) + Pt(graphics.BoxClearancePoints.Value)));

        private double Right => Left + Width;

        public (Layout? Layout, string? Refusal) Build()
        {
            // ---- the sizes ----
            FaceMetrics F(string part) => _law.IsBold(part) ? bold : regular;

            double servings = panel.Servings is { } s ? Size(_law.ServingsPerContainerPoints.Value, (regular, s)) : 0;
            (FaceMetrics, string)[] servingSizeTexts = [(F("servingSize"), panel.ServingSize!.Label!), (F("servingSize"), panel.ServingSize.Amount!)];
            double servingSize = Size(_law.ServingSizePoints.Value, servingSizeTexts);
            double amountPerServing = Size(_law.AmountPerServingPoints.Value, (F("amountPerServing"), panel.AmountPerServing!));
            double calories = Size(_law.CaloriesPoints.Value, (F("calories"), panel.Calories!.Label!));
            double caloriesAmount = Size(_law.CaloriesAmountPoints.Value, (F("caloriesAmount"), panel.Calories.Amount!));
            double dailyValueHeading = Size(_law.DailyValueHeadingPoints.Value, (F("dailyValueHeading"), panel.DailyValueHeading!));

            var nutrientTexts = new List<(FaceMetrics, string)>();
            foreach (PanelRow row in panel.Nutrients)
            {
                nutrientTexts.Add((row.Level == 0 ? F("unindentedNutrientNames") : regular, row.Name!));
                nutrientTexts.Add((regular, row.Amount ?? string.Empty));
                nutrientTexts.Add((F("nutrientDailyValues"), row.DailyValue ?? string.Empty));
            }

            foreach (PanelRow row in panel.VitaminsAndMinerals)
            {
                nutrientTexts.AddRange([(regular, row.Name!), (regular, row.Amount ?? string.Empty), (regular, row.DailyValue ?? string.Empty)]);
            }

            double nutrient = Size(_law.NutrientPoints.Value, [.. nutrientTexts]);
            double footnote = panel.Footnote is { } f ? Size(_law.FootnotePoints.Value, (regular, f)) : 0;
            double caloriesPerGram = panel.CaloriesPerGram is { } c ? Size(_law.CaloriesPerGramPoints.Value, (regular, c)) : 0;

            // 101.9(d)(2): no smaller than all other print but the calories figure.
            double headingLeast = Size(
                new[] { servings, servingSize, amountPerServing, calories, dailyValueHeading, nutrient, footnote, caloriesPerGram }.Max(),
                (F("heading"), panel.Heading!));
            FormattedText headingAtLeast = Text(panel.Heading!, F("heading"), headingLeast);
            if (headingAtLeast.Width > Width + 0.01)
            {
                return Refuse($"\"{panel.Heading}\" needs {headingAtLeast.Width / 96:0.000}\" of width at {P(headingLeast)}, " +
                    $"no smaller than the panel's other type, and the panel has {Width / 96:0.000}\" inside its box; make the element wider");
            }

            double heading = headingLeast;
            if (fullWidthHeading)
            {
                // Full width, in whole dots, never past the panel's measure.
                double full = Math.Floor(headingLeast * (Width / headingAtLeast.Width) * dpi / 72.0) * 72.0 / dpi;
                while (full > headingLeast && Text(panel.Heading!, F("heading"), full).Width > Width + 0.01)
                {
                    full -= 72.0 / dpi;
                }

                if (full > headingLeast)
                {
                    heading = full;
                    HeadingWasWidened = true;
                }
            }

            // ---- the flow, top to bottom ----
            double top = box.Y + Snap(graphics.BoxPoints.Value) + Pt(graphics.BoxClearancePoints.Value);
            double clearance = Pt(graphics.RuleClearancePoints.Value);
            double footClearance = Pt(graphics.FootnoteRuleClearancePoints.Value);
            double leading = Pt(_law.LeadingPoints.Value);
            double nutrientLeading = Pt(_law.NutrientLeadingPoints.Value);

            FormattedText headingText = Text(panel.Heading!, F("heading"), heading);
            First(headingText, heading, Left, top);

            if (servings > 0)
            {
                FormattedText text = Text(panel.Servings!, regular, servings);
                if (TooWide(text.Width) is { } wide)
                {
                    return Refuse($"\"{panel.Servings}\" {wide}");
                }

                AfterHairline([(text, Left)], servings, leading, clearance, Left);
            }

            // 101.9(d)(3)(ii): 8 point where the serving size does not fit at 10.
            FormattedText servingLabel = Text(panel.ServingSize.Label!, F("servingSize"), servingSize);
            FormattedText servingAmount = Text(panel.ServingSize.Amount!, F("servingSize"), servingSize);
            if (!Fits(servingLabel.Width, servingAmount.Width, servingSize))
            {
                double smaller = Size(_law.ServingSizeIfItDoesNotFitPoints.Value, servingSizeTexts);
                servingLabel = Text(panel.ServingSize.Label!, F("servingSize"), smaller);
                servingAmount = Text(panel.ServingSize.Amount!, F("servingSize"), smaller);
                if (!Fits(servingLabel.Width, servingAmount.Width, smaller))
                {
                    return Refuse($"\"{panel.ServingSize.Label} {panel.ServingSize.Amount}\" needs " +
                        $"{(servingLabel.Width + servingAmount.Width + Gap(smaller)) / 96:0.000}\" of width at {P(smaller)}, " +
                        $"and the panel has {Width / 96:0.000}\" inside its box; make the element wider");
                }

                servingSize = smaller;
            }

            (FormattedText, double)[] servingLine = [(servingLabel, Left), (servingAmount, Right - servingAmount.Width)];
            if (servings > 0)
            {
                Line(servingLine, servingSize, leading);
            }
            else
            {
                AfterHairline(servingLine, servingSize, leading, clearance, Left);
            }

            Bar(graphics.ThickBarPoints.Value, clearance);

            FormattedText perServing = Text(panel.AmountPerServing!, F("amountPerServing"), amountPerServing);
            if (TooWide(perServing.Width) is { } tooWide)
            {
                return Refuse($"\"{panel.AmountPerServing}\" {tooWide}");
            }

            AfterRule([(perServing, Left)], amountPerServing, clearance);

            FormattedText caloriesLabel = Text(panel.Calories.Label!, F("calories"), calories);
            FormattedText caloriesFigure = Text(panel.Calories.Amount!, F("caloriesAmount"), caloriesAmount);
            if (caloriesLabel.Width + Gap(calories) + caloriesFigure.Width > Width + 0.01)
            {
                return Refuse($"\"{panel.Calories.Label} {panel.Calories.Amount}\" needs " +
                    $"{(caloriesLabel.Width + Gap(calories) + caloriesFigure.Width) / 96:0.000}\" of width at {P(calories)} and {P(caloriesAmount)}, " +
                    $"and the panel has {Width / 96:0.000}\" inside its box; make the element wider");
            }

            Line([(caloriesLabel, Left), (caloriesFigure, Right - caloriesFigure.Width)], Math.Max(calories, caloriesAmount), leading);
            Bar(graphics.ThinBarPoints.Value, clearance);

            FormattedText dvHeading = Text(panel.DailyValueHeading!, F("dailyValueHeading"), dailyValueHeading);
            if (TooWide(dvHeading.Width) is { } dvWide)
            {
                return Refuse($"\"{panel.DailyValueHeading}\" {dvWide}");
            }

            AfterRule([(dvHeading, Right - dvHeading.Width)], dailyValueHeading, clearance);

            foreach (PanelRow row in panel.Nutrients)
            {
                Typeface name = (row.Level == 0 ? F("unindentedNutrientNames") : regular).Face.Typeface;
                if (Row(row, name, F("nutrientDailyValues").Face.Typeface, nutrient, nutrientLeading, clearance) is { } problem)
                {
                    return Refuse(problem);
                }
            }

            Bar(graphics.ThickBarPoints.Value, clearance);

            bool first = true;
            foreach (PanelRow row in panel.VitaminsAndMinerals)
            {
                if (Row(row, regular.Face.Typeface, regular.Face.Typeface, nutrient, nutrientLeading, clearance, afterRule: first) is { } problem)
                {
                    return Refuse(problem);
                }

                first = false;
            }

            if (panel.Footnote is { } note)
            {
                if (panel.VitaminsAndMinerals.Count > 0)
                {
                    Bar(graphics.FootnoteBarPoints.Value, clearance);
                }

                FormattedText text = Text(note, regular, footnote);
                text.MaxTextWidth = Width;
                if (Text("Hg", regular, footnote).Height < Pt(footnote) + leading)
                {
                    text.LineHeight = Pt(footnote) + leading;
                }

                Block(text, footnote, footClearance);
            }

            if (panel.CaloriesPerGram is { } perGram)
            {
                FormattedText text = Text(perGram, regular, caloriesPerGram);
                if (TooWide(text.Width) is { } perGramWide)
                {
                    return Refuse($"\"{perGram}\" {perGramWide}");
                }

                AfterHairline([(text, Left)], caloriesPerGram, leading, footClearance, Left);
            }

            // ---- the box ----
            double boxThickness = Snap(graphics.BoxPoints.Value);
            double bottom = SnapY(_inkBottom + Pt(graphics.BoxClearancePoints.Value) + boxThickness);
            double boxLeft = SnapY(box.X);
            double boxRight = SnapY(box.Right);
            double boxTop = SnapY(box.Y);
            _rules.Add(new Rect(boxLeft, boxTop, boxRight - boxLeft, boxThickness));
            _rules.Add(new Rect(boxLeft, bottom - boxThickness, boxRight - boxLeft, boxThickness));
            _rules.Add(new Rect(boxLeft, boxTop, boxThickness, bottom - boxTop));
            _rules.Add(new Rect(boxRight - boxThickness, boxTop, boxThickness, bottom - boxTop));

            return (new Layout(_texts, _rules, new Points(_smallest), new Points(_smallestFloor), bottom - box.Y), null);
        }

        /// <summary>A nutrient's line, under a hairline centred between it and the line above (101.9(d)(1)(v)).</summary>
        private string? Row(PanelRow row, Typeface nameFace, Typeface dailyValueFace, double size, double leading, double clearance, bool afterRule = false)
        {
            string left = row.Amount is { Length: > 0 } amount ? $"{row.Name} {amount}" : row.Name!;
            FormattedText text = Text(left, regular, size);
            text.SetFontTypeface(nameFace, 0, row.Name!.Length);
            double indent = row.Level * graphics.IndentEms.Value * Pt(size);
            FormattedText? dv = row.DailyValue is { Length: > 0 } d ? Text(d, dailyValueFace, size) : null;
            double need = indent + text.Width + (dv is null ? 0 : Gap(size) + dv.Width);
            if (need > Width + 0.01)
            {
                return $"\"{left}{(dv is null ? string.Empty : "  " + row.DailyValue)}\" needs {need / 96:0.000}\" of width at {P(size)}, " +
                    $"and the panel has {Width / 96:0.000}\" inside its box; make the element wider";
            }

            List<(FormattedText, double)> parts = [(text, Left + indent)];
            if (dv is not null)
            {
                parts.Add((dv, Right - dv.Width));
            }

            if (afterRule)
            {
                AfterRule([.. parts], size, clearance);
            }
            else
            {
                // Appendix B shortens the rule above Added Sugars, the deepest indent, to start at it.
                AfterHairline([.. parts], size, leading, clearance, row.Level >= PanelRow.DeepestLevel ? Left + indent : Left);
            }

            return null;
        }

        private void First(FormattedText text, double size, double x, double top)
        {
            (double above, double below) = Ink(size);
            Place([(text, x)], top + above, below);
        }

        /// <summary>The next line, at least its size plus the leading below the last, and its ink clear of the last's by the leading.</summary>
        private void Line((FormattedText Text, double X)[] parts, double size, double leading)
        {
            (double above, double below) = Ink(size);
            double baseline = Math.Max(_baseline + Pt(size) + leading, _inkBottom + leading + above);
            Place(parts, baseline, below);
        }

        private void AfterRule((FormattedText Text, double X)[] parts, double size, double clearance)
        {
            (double above, double below) = Ink(size);
            Place(parts, _ruleBottom + clearance + above, below);
        }

        /// <summary>The next line, with a hairline centred between its type and the last line's.</summary>
        private void AfterHairline((FormattedText Text, double X)[] parts, double size, double leading, double clearance, double ruleLeft)
        {
            (double above, double below) = Ink(size);
            double hairline = Snap(graphics.HairlinePoints.Value);
            double baseline = Math.Max(_baseline + Pt(size) + leading, _inkBottom + clearance + hairline + clearance + above);
            double gap = baseline - above - _inkBottom;
            AddRule(_inkBottom + ((gap - hairline) / 2), hairline, ruleLeft);
            Place(parts, baseline, below);
        }

        private void Bar(double points, double clearance)
        {
            double thickness = Snap(points);
            AddRule(_inkBottom + clearance, thickness, Left);
            _ruleBottom = _rules[^1].Bottom;
            _inkBottom = _ruleBottom;
        }

        /// <summary>A wrapped block, the footnote, after a bar.</summary>
        private void Block(FormattedText text, double size, double clearance)
        {
            (double above, double below) = Ink(size);
            double baseline = (double.IsNaN(_ruleBottom) ? _inkBottom : Math.Max(_ruleBottom, _inkBottom)) + clearance + above;
            var origin = new Point(Left, baseline - text.Baseline);
            _texts.Add((text, origin));
            _inkBottom = Math.Max(origin.Y + text.Height + text.OverhangAfter, origin.Y + text.Baseline);
            _baseline = _inkBottom - below;
        }

        private void Place((FormattedText Text, double X)[] parts, double baseline, double below)
        {
            foreach ((FormattedText text, double x) in parts)
            {
                _texts.Add((text, new Point(x, baseline - text.Baseline)));
            }

            _baseline = baseline;
            _inkBottom = baseline + below;
        }

        private void AddRule(double y, double thickness, double left)
        {
            double top = SnapY(y);
            double l = SnapY(left);
            _rules.Add(new Rect(l, top, SnapY(Right) - l, thickness));
            _ruleBottom = top + thickness;
        }

        // ---- sizes and measures ----

        /// <summary>
        /// The size for a part: the law's minimum, raised to the 1/16" floor of each text in its
        /// face, in whole printer dots.
        /// </summary>
        private double Size(double minimum, params (FaceMetrics Face, string Text)[] texts)
        {
            double floor = 0;
            foreach ((FaceMetrics face, string text) in texts)
            {
                if (!string.IsNullOrWhiteSpace(text))
                {
                    floor = Math.Max(floor, Floor(face, ComplianceRule.LetterCaseOf(text)));
                }
            }

            double size = Math.Ceiling((Math.Max(minimum, floor) * dpi / 72.0) - 1e-9) * 72.0 / dpi;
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
                Points height = ComplianceRule.LetterHeightAsDrawn(face, letterCase, ComplianceRule.MinimumLetterHeight, dpi);
                floor = ComplianceRule.MinimumPointSize(face, letterCase, height).Value;
                _floors[(face, letterCase)] = floor;
            }

            return floor;
        }

        private FormattedText Text(string text, FaceMetrics face, double points) => Text(text, face.Face.Typeface, points);

        private static FormattedText Text(string text, Typeface face, double points) =>
            new(text, Culture, FlowDirection.LeftToRight, face, Pt(points), Brushes.Black, 1.0) { Trimming = TextTrimming.None };

        /// <summary>How far either face's letters reach above the baseline and below it, at this size.</summary>
        private (double Above, double Below) Ink(double size)
        {
            (double a1, double b1) = Ink(regular.Face.Typeface, size);
            (double a2, double b2) = Ink(bold.Face.Typeface, size);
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

        private bool Fits(double left, double right, double size) => left + Gap(size) + right <= Width + 0.01;

        private string? TooWide(double width) =>
            width <= Width + 0.01 ? null : $"needs {width / 96:0.000}\" of width, and the panel has {Width / 96:0.000}\" inside its box; make the element wider";

        /// <summary>The least space between a line's left and right parts: half an em.</summary>
        private static double Gap(double size) => Pt(size) / 2;

        private (Layout?, string?) Refuse(string reason) => (null, reason);

        private static double Pt(double points) => points * DiuPerPoint;

        private static string P(double points) => new Points(points).ToString();

        /// <summary>A thickness in whole printer dots, at least one, as DIU.</summary>
        private double Snap(double points) => Math.Max(1, Math.Round(points * dpi / 72.0)) * 96.0 / dpi;

        /// <summary>A position on the printer's dot grid, as DIU.</summary>
        private double SnapY(double diu) => Math.Round(diu * dpi / 96.0) * 96.0 / dpi;
    }
}
