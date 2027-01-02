using System.Text.Json.Serialization;
using Gumption.Typography;

namespace Gumption.Configuration;

/// <summary>
/// The whole application configuration: the label stocks, the designs printed on them,
/// and how each station prints.
/// </summary>
/// <remarks>
/// <para>
/// <b>Everything that varies is here, not in code.</b> A new label size is a new
/// <see cref="StockSpec"/>, a new design a new <see cref="TemplateSpec"/>, a new printer a
/// change to a <see cref="PrinterProfile"/> -- and none of them needs a build.
/// </para>
/// <para>
/// Stocks and templates live one per file under <see cref="DesignFolder"/>, which is
/// what the Design screen writes. Stations, data sources and printers stay in the main,
/// hand-edited configuration file, so a design save never rewrites anyone's comments.
/// </para>
/// <para>
/// What is <b>not</b> configurable is the regulated type-size floor. A zone marked
/// <see cref="ZoneSpec.Regulated"/> is fitted by <see cref="Typography.TextFitter"/>
/// from the 1/16" floor up, and refuses rather than shrinks. A design can move that
/// zone, resize it, change its face -- it cannot lower the floor.
/// </para>
/// </remarks>
public sealed class LabelConfig
{
    /// <summary>
    /// Folder of design files, relative to the configuration file: <c>stocks/*.json</c>
    /// and <c>templates/*.json</c>, one stock or template per file.
    /// </summary>
    public string? DesignFolder { get; set; }

    /// <summary>Label stocks: physical sizes, and the artwork already printed on them.</summary>
    public List<StockSpec> Stocks { get; set; } = [];

    public List<TemplateSpec> Templates { get; set; } = [];

    public List<StationProfile> Stations { get; set; } = [];

    /// <summary>The station to run as when none is named on the command line.</summary>
    public string? DefaultStation { get; set; }

    /// <summary>
    /// Digits asked for before the station app's settings screen opens, so printer setup
    /// is not changed by accident at the counter. Null for no PIN.
    /// </summary>
    public string? SettingsPin { get; set; }

    /// <summary>A site's own look. Gumption carries no site's branding; this is where it goes.</summary>
    public BrandingSpec? Branding { get; set; }

    /// <summary>
    /// How a station that follows this site from a shared location treats its copy of it
    /// (D8). Set by whoever publishes the site, for every station that follows it.
    /// </summary>
    public SiteCopySpec SiteCopy { get; set; } = new();

    /// <summary>Whether and where Gumption looks for a newer version of itself (D11).</summary>
    public UpdatesSpec Updates { get; set; } = new();

    /// <summary>
    /// The directory relative paths in this configuration resolve against. Set by
    /// the loader to the configuration file's own directory; not read from JSON.
    /// </summary>
    [JsonIgnore]
    public string BaseDirectory { get; set; } = Environment.CurrentDirectory;

    /// <summary>
    /// Where relative paths to what a station writes resolve: pictures and files it
    /// prints to, its print log, its offline copies of the facts. Null for
    /// <see cref="BaseDirectory"/>. A station following a shared site sets it to its own
    /// machine folder, because the copy it prints from is never written into (D8).
    /// </summary>
    [JsonIgnore]
    public string? RuntimeDirectory { get; set; }

    /// <summary>The configuration file this was loaded from, if any.</summary>
    [JsonIgnore]
    public string? SourceFile { get; set; }

    /// <summary>The site's own fonts, in <c>fonts</c> in its folder (D49).</summary>
    [JsonIgnore]
    public SiteFonts SiteFonts => new(BaseDirectory);

    public TemplateSpec? FindTemplate(string id) =>
        Templates.FirstOrDefault(t => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase));

    public StockSpec? FindStock(string id) =>
        Stocks.FirstOrDefault(s => string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase));

    public StationProfile? FindStation(string id) =>
        Stations.FirstOrDefault(s => string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase));

    public string ResolvePath(string path) =>
        Path.IsPathRooted(path) ? path : Path.GetFullPath(Path.Combine(BaseDirectory, path));

    /// <summary>A path to something a station writes, resolved against <see cref="RuntimeDirectory"/>.</summary>
    public string ResolveRuntimePath(string path) =>
        Path.IsPathRooted(path) ? path : Path.GetFullPath(Path.Combine(RuntimeDirectory ?? BaseDirectory, path));

    /// <summary>The design folder as an absolute path, or null if none is configured.</summary>
    public string? DesignFolderPath => DesignFolder is null ? null : ResolvePath(DesignFolder);

    /// <summary>
    /// Point every template at its stock. Called by the loader, and by anything that
    /// changes a template's stock or the stock list. A template whose stock is missing
    /// keeps a placeholder, and validation reports it.
    /// </summary>
    public void ResolveStocks()
    {
        foreach (TemplateSpec template in Templates)
        {
            template.Stock = FindStock(template.StockId) ?? StockSpec.Missing(template.StockId);
        }
    }
}

/// <summary>How the station app presents itself at a site.</summary>
public sealed class BrandingSpec
{
    /// <summary>Shown in the station's header, e.g. the business's name. Defaults to "Gumption".</summary>
    public string? Name { get; set; }

    /// <summary>An image shown in the header, relative to the configuration file.</summary>
    public string? Logo { get; set; }

    /// <summary>The accent colour for selections and highlights, as <c>#RRGGBB</c>.</summary>
    public string? Accent { get; set; }

    /// <summary>
    /// <paramref name="text"/> as a colour: <c>#RRGGBB</c>, or anything else WPF reads as
    /// one, such as <c>#AARRGGBB</c> or a named colour. False for anything else, and for none.
    /// </summary>
    public static bool TryParseAccent(string? text, out System.Windows.Media.Color colour)
    {
        colour = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        try
        {
            if (System.Windows.Media.ColorConverter.ConvertFromString(text.Trim()) is System.Windows.Media.Color parsed)
            {
                colour = parsed;
                return true;
            }
        }
        catch (Exception ex) when (ex is FormatException or NotSupportedException)
        {
        }

        return false;
    }
}

/// <summary>A label stock: its size, and what is already printed on it.</summary>
public sealed class StockSpec
{
    public required string Id { get; set; }

    public string? Name { get; set; }

    public required Length Width { get; set; }

    public required Length Height { get; set; }

    /// <summary>
    /// The stock's pre-printed artwork, drawn under previews and <b>never printed</b>.
    /// A template can override it.
    /// </summary>
    public string? PreviewBackground { get; set; }

    /// <summary>Where the size came from, who supplies it -- anything a later reader needs.</summary>
    public string? Notes { get; set; }

    /// <summary>The design file this stock was loaded from or will be saved to.</summary>
    [JsonIgnore]
    public string? SourceFile { get; set; }

    /// <summary>True for the placeholder a template gets when its stock id is unknown.</summary>
    [JsonIgnore]
    public bool IsMissing { get; private set; }

    [JsonIgnore]
    public string Display => $"{Name ?? Id} ({Width.Inches:0.###}\" x {Height.Inches:0.###}\")";

    /// <summary>What a list shows, and so what UI Automation, and a screen reader, names the stock.</summary>
    public override string ToString() => Display;

    internal static StockSpec Missing(string id) => new()
    {
        Id = id,
        Width = Length.FromInches(1),
        Height = Length.FromInches(1),
        IsMissing = true,
    };
}

/// <summary>One label design.</summary>
public sealed class TemplateSpec
{
    public required string Id { get; set; }

    public required string Name { get; set; }

    /// <summary>The id of the <see cref="StockSpec"/> this design is printed on.</summary>
    [JsonPropertyName("stock")]
    public required string StockId { get; set; }

    /// <summary>The resolved stock. Set by <see cref="LabelConfig.ResolveStocks"/>.</summary>
    [JsonIgnore]
    public StockSpec Stock { get; set; } = StockSpec.Missing(string.Empty);

    /// <summary>Overrides the stock's preview artwork for this design. Never printed.</summary>
    public string? PreviewBackground { get; set; }

    /// <summary>
    /// The weight line, per unit-of-measure code. Templates reference the result as
    /// <c>{weight}</c>. Keyed by the product's <c>uom</c> field.
    /// </summary>
    public Dictionary<string, string> WeightFormats { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The front of the package this design's label goes on, the largest where it goes on
    /// several: it sets the least height of the net quantity's letters (D79). A product whose
    /// package is another gives its own, in <see cref="PackageFront.Field"/>. Null until
    /// someone has measured one, which the preflight says rather than assume a small one.
    /// </summary>
    public PackageFront? PackageFront { get; set; }

    /// <summary>
    /// How much of the package can carry labeling, where a Nutrition Facts panel's layout rests
    /// on it (D85): one with 40 sq in or less has layouts others may not use. A product whose
    /// package is another gives its own, in <see cref="PackageSurface.Field"/>. Null until
    /// someone has measured one: it is then treated as a larger package, whose layouts any may use.
    /// </summary>
    public PackageSurface? PackageSurface { get; set; }

    /// <summary>
    /// The largest unbroken space the package has for a Nutrition Facts panel (D85): a panel lies
    /// on its side only where no upright one fits it. A product's own is in
    /// <see cref="PanelSpace.Field"/>. Null until someone has measured one: the panel is then upright.
    /// </summary>
    public PanelSpace? PanelSpace { get; set; }

    public List<ZoneSpec> Zones { get; set; } = [];

    /// <summary>Provenance and intent, kept with the design rather than in a comment a save would lose.</summary>
    public string? Notes { get; set; }

    /// <summary>The design file this template was loaded from or will be saved to.</summary>
    [JsonIgnore]
    public string? SourceFile { get; set; }

    /// <summary>The preview artwork to use: this design's own, else its stock's.</summary>
    [JsonIgnore]
    public string? EffectivePreviewBackground => PreviewBackground ?? Stock.PreviewBackground;

    /// <summary>What a list shows, and so what UI Automation, and a screen reader, names the design.</summary>
    public override string ToString() => Name;
}

/// <summary>One store's label station.</summary>
public sealed class StationProfile
{
    public required string Id { get; set; }

    public required string Name { get; set; }

    /// <summary>What a list shows, and so what UI Automation, and a screen reader, names the station.</summary>
    public override string ToString() => Name;

    /// <summary>The template a product uses when it does not name one.</summary>
    public required string Template { get; set; }

    /// <summary>
    /// Product <c>template</c> field value to template id, e.g. the template numbers or
    /// names an earlier label program stored per product. <b>Per station, because such
    /// codes are often per site:</b> the same number can mean different designs at two
    /// stores. The product's template is a default only; staff can switch at the station.
    /// </summary>
    public Dictionary<string, string> TemplateCodes { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public required PrinterProfile Printer { get; set; }

    public required ProductSourceSpec Products { get; set; }

    /// <summary>
    /// Station-level values a template can reference as <c>{station.&lt;key&gt;}</c> --
    /// e.g. the packer line, which names the site.
    /// </summary>
    public Dictionary<string, string> Values { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The states whose law on the words beside a food's date this station's labels keep,
    /// by ISO 3166-2 code: <c>US-CA</c>, <c>US-NY</c> (D24). It follows where the food is
    /// sold, which only the site knows, so there is no default: null is not said yet, and
    /// empty is neither.
    /// </summary>
    public List<string>? DateLabelLaws { get; set; }

    /// <summary>The most days either way a label may be dated: the station lists each one to choose from.</summary>
    public const int MaxPackDays = 365;

    /// <summary>
    /// How many days before today staff may date a label at this station, for food packed
    /// earlier and labeled now (D25). None unless set: labels are dated the day they print.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int PackDaysBack { get; set; }

    /// <summary>How many days after today staff may date a label, for labels printed before the packing (D25). None unless set.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int PackDaysAhead { get; set; }

    /// <summary>
    /// An append-only CSV of every print: time, code, name, template, quantity, outcome.
    /// Null turns the log off.
    /// </summary>
    public string? PrintLog { get; set; }

    /// <summary>The folder other programs leave this station's orders in (D42). Null, as unless set, takes none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public OrderSpec? Orders { get; set; }

    /// <summary>
    /// The station's own file, <c>stations/&lt;id&gt;.json</c>, that it was loaded from or
    /// will be saved to (D14); null for a station still written in <c>gumption.jsonc</c>.
    /// </summary>
    [JsonIgnore]
    public string? SourceFile { get; set; }
}

/// <summary>
/// Orders of labels left as files in a folder by another program (D42): CSV, or an Excel
/// workbook, one row a product. They wait on the station screen, and print nothing by themselves.
/// </summary>
public sealed class OrderSpec
{
    /// <summary>The folder, which is this station's alone: two that shared one would both print what is in it.</summary>
    public required string Folder { get; set; }

    /// <summary>What the files' columns are headed.</summary>
    public OrderColumns Columns { get; set; } = new();

    /// <summary>What separates a CSV's values, as <see cref="ProductSourceSpec.Delimiter"/>.</summary>
    public string Delimiter { get; set; } = Gumption.Data.ListDelimiters.Default;

    /// <summary>What a CSV is saved in, as <see cref="ProductSourceSpec.Encoding"/>.</summary>
    public string Encoding { get; set; } = Gumption.Data.TextEncodings.Default;
}

/// <summary>What an order's columns are headed, whatever their case.</summary>
public sealed class OrderColumns
{
    /// <summary>The item number, as the station's product list has it.</summary>
    public string Item { get; set; } = "item";

    /// <summary>How many labels. A row with none, or 0, asks for nothing.</summary>
    public string Quantity { get; set; } = "quantity";

    /// <summary>A design's id or name. A file without the column, or a row without a value, takes the product's own.</summary>
    public string Design { get; set; } = "design";
}

/// <summary>How a print job reaches the printer.</summary>
public enum PrinterOutput
{
    /// <summary>
    /// Print to <see cref="PrinterProfile.Queue"/> if it is installed on this machine,
    /// otherwise write PNGs and say so. One configuration serves the station and a
    /// development desktop with no printer.
    /// </summary>
    Auto,

    /// <summary>Write a PNG of exactly what would print. The stand-in on a desktop with no printer.</summary>
    Png,

    /// <summary>Write the job in the printer's language to a file, plus the PNG, for inspection.</summary>
    File,

    /// <summary>Send the job raw, in the printer's language, to a Windows print queue.</summary>
    Spooler,

    /// <summary>Send the job raw, in the printer's language, to a network printer (usually port 9100).</summary>
    Tcp,

    /// <summary>
    /// Print through the queue's Windows driver: no printer language involved, so any
    /// printer with a driver works. The driver owns darkness and speed.
    /// </summary>
    Driver,
}

/// <summary>The command language a label printer speaks natively.</summary>
public enum PrinterLanguage
{
    /// <summary>Work it out from the queue's driver name; the Windows driver is used if it cannot be.</summary>
    Auto,

    /// <summary>SATO.</summary>
    Sbpl,

    /// <summary>Zebra ZPL II, and the many printers that emulate it.</summary>
    Zpl,

    /// <summary>Zebra/Eltron EPL2, on older desktop Zebras.</summary>
    Epl,

    /// <summary>TSC TSPL/TSPL2.</summary>
    Tspl,

    /// <summary>Honeywell/Datamax DPL.</summary>
    Dpl,

    /// <summary>GoDEX EZPL.</summary>
    Ezpl,
}

/// <summary>What Gumption calls a printer language on screen and in what it reports.</summary>
public static class PrinterLanguageNames
{
    /// <summary>
    /// The language's name as its maker and the printer's manual write it, in capitals:
    /// SBPL, ZPL, EPL, TSPL, DPL, EZPL. The enum's own names are written as C# names are
    /// ("Sbpl"), which no printer's manual does.
    /// </summary>
    public static string Name(this PrinterLanguage language) => language.ToString().ToUpperInvariant();
}

/// <summary>Alignment of one stock in one printer: an offset, and optionally a rotation.</summary>
public sealed class Calibration
{
    public Length OffsetX { get; set; }

    public Length OffsetY { get; set; }

    /// <summary>Overrides the station's rotation for this stock, e.g. if it feeds the other way.</summary>
    public int? Rotation { get; set; }
}

/// <summary>How a station turns a rendered label into output.</summary>
/// <remarks>
/// Whatever the printer, what is sent is the label as rendered and checked here -- a
/// bitmap -- wrapped in the printer's own language or handed to its driver. So the
/// legal-size check is of exactly what prints, on any make of printer.
/// </remarks>
public sealed class PrinterProfile
{
    public PrinterOutput Output { get; set; } = PrinterOutput.Auto;

    public PrinterLanguage Language { get; set; } = PrinterLanguage.Auto;

    /// <summary>The Windows print queue name, for <see cref="PrinterOutput.Spooler"/>, <see cref="PrinterOutput.Driver"/> and <see cref="PrinterOutput.Auto"/>.</summary>
    public string? Queue { get; set; }

    /// <summary>A network printer's host name or address, for <see cref="PrinterOutput.Tcp"/>.</summary>
    public string? Host { get; set; }

    /// <summary>The raw printing port. 9100 on almost every network label printer.</summary>
    public int Port { get; set; } = 9100;

    /// <summary>Where <see cref="PrinterOutput.Png"/> and <see cref="PrinterOutput.File"/> write.</summary>
    public string? OutputFolder { get; set; }

    /// <summary>
    /// Printer resolution. It must match the printer: label printers come at 203, 300,
    /// 305 and 600 dpi, and a mismatch prints the label the wrong size.
    /// </summary>
    public int Dpi { get; set; } = 305;

    /// <summary>
    /// The widest image the printer takes, in dots: its print-head width. 1248 for the
    /// CL4NX Plus (SATO's programming reference, <c>&lt;A1&gt;</c>); a 4" printer at
    /// 203 dpi is 832. A stock wider than this is flagged.
    /// </summary>
    public int MaxWidthDots { get; set; } = 1248;

    /// <summary>
    /// Rotation applied to the rendered bitmap before it is sent, in degrees: 0 or 180 --
    /// for a printer whose roll feeds the label upside down relative to the design.
    /// </summary>
    public int Rotation { get; set; }

    /// <summary>
    /// The station's alignment, for any stock without its own entry in
    /// <see cref="Calibration"/>. Two printers of the same model rarely place a label at
    /// exactly the same spot; this is the correction.
    /// </summary>
    public Length OffsetX { get; set; }

    public Length OffsetY { get; set; }

    /// <summary>Per-stock alignment, keyed by stock id. Different stocks sit differently in the same printer.</summary>
    public Dictionary<string, Calibration> Calibration { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Print darkness to send with each job, or null to leave the printer's own
    /// setting alone. Null by default on purpose: the printers' current settings are
    /// unread, and overriding them blind would change output nobody has measured.
    /// </summary>
    public int? Darkness { get; set; }

    /// <summary>Print speed to send with each job, or null to leave the printer's setting.</summary>
    public int? Speed { get; set; }

    public SbplOptions Sbpl { get; set; } = new();

    /// <summary>
    /// Send the label's size with each job (ZPL <c>^PW</c>/<c>^LL</c>, TSPL <c>SIZE</c>, EPL
    /// <c>q</c>, EZPL <c>^W</c>). Off leaves the printer's own media setting alone. DPL
    /// sends none either way: its width is the printer's stored configuration.
    /// </summary>
    public bool SendMediaSize { get; set; } = true;

    /// <summary>
    /// Flip black and white in the graphic. For a printer that prints the label as a
    /// negative: the manuals for EPL, TSPL, EZPL and DPL do not state the polarity outright, and
    /// SBPL's is taken from SATO's examples, so the documented reading is the default and
    /// this corrects it in the field.
    /// </summary>
    public bool InvertGraphic { get; set; }

    public (Length X, Length Y) OffsetFor(string stockId) =>
        Calibration.TryGetValue(stockId, out Calibration? c) ? (c.OffsetX, c.OffsetY) : (OffsetX, OffsetY);

    public int RotationFor(string stockId) =>
        Calibration.TryGetValue(stockId, out Calibration? c) && c.Rotation is { } r ? r : Rotation;
}

public enum SbplGraphicEncoding
{
    /// <summary><c>&lt;G&gt;H</c>: two ASCII hex characters per byte. Twice the size, but the job stays printable ASCII.</summary>
    Hex,

    /// <summary><c>&lt;G&gt;B</c>: raw bytes. Half the size; the manual does not say how control bytes inside the data are treated.</summary>
    Binary,
}

/// <summary>
/// SBPL job options. Each is a setting because SATO's CL4NX Plus Programming Reference
/// leaves it open, or because the right value depends on the printer's own
/// configuration, which nobody has read yet.
/// </summary>
public sealed class SbplOptions
{
    /// <summary>
    /// Wrap the job in STX ... ETX. The protocol chapter describes print data as
    /// "STX &lt;A&gt; to &lt;Z&gt; ETX" for Status3/4 (USB defaults to Status4), and Status5
    /// requires it; the command-reference examples omit it. On by default.
    /// </summary>
    public bool StxEtx { get; set; } = true;

    public SbplGraphicEncoding Graphic { get; set; } = SbplGraphicEncoding.Hex;

    /// <summary>Send <c>&lt;A1&gt;</c> with the stock size in dots.</summary>
    public bool SendMediaSize { get; set; } = true;

    /// <summary>
    /// Make the leftmost dot of each 8 the lowest bit of its byte rather than the highest.
    /// SATO's older CT400 manual shows the highest; the CL4NX Plus manual does not say. A
    /// test pattern whose text and barcode are scrambled in strips 8 dots wide, with the
    /// label otherwise in place, is the sign to turn this on. Off by default.
    /// </summary>
    public bool ReverseBitOrder { get; set; }
}

/// <summary>What a station's item list is read from.</summary>
public enum ProductSourceKind
{
    /// <summary>A file of values separated by commas, or by <see cref="ProductSourceSpec.Delimiter"/>, at <see cref="ProductSourceSpec.Path"/>.</summary>
    Csv,

    /// <summary>A database, read through ODBC with one query the site writes (<see cref="ProductSourceSpec.Odbc"/>).</summary>
    Odbc,

    /// <summary>
    /// A sheet of an Excel workbook, at <see cref="ProductSourceSpec.Path"/> (D32). A kind of
    /// its own though its name would tell: a Gumption from before it refuses a kind it does
    /// not know, so a station following a shared site keeps the setup it has, where one told
    /// only of another file would find no products in it.
    /// </summary>
    Excel,
}

/// <summary>Where a station's products come from, and how their columns map to fields.</summary>
/// <remarks>
/// <para>
/// An <b>item list</b> -- the site's own codes, names, prices, weights -- and optionally
/// a <b>facts table</b> joined to it, holding what does not belong in a till system:
/// ingredient and allergen statements, warnings. Each station has its own item list,
/// because two stores selling the same item rarely agree on its name or price.
/// </para>
/// <para>
/// Fact columns are available as <c>facts.&lt;column&gt;</c>. A column mapping may list
/// sources separated by <c>|</c>, first non-empty wins, and the source used is
/// recorded so the preflight report can say where each regulated statement came from.
/// </para>
/// </remarks>
public sealed class ProductSourceSpec
{
    public ProductSourceKind Kind { get; set; } = ProductSourceKind.Csv;

    /// <summary>The site's item list, a file, when <see cref="Kind"/> is <c>csv</c> or <c>excel</c>. Empty until one is chosen.</summary>
    public string Path { get; set; } = string.Empty;

    /// <summary>Reads the list from the file at <paramref name="path"/>, as the kind its name says: a workbook, or text. Another file's sheet is not this one's.</summary>
    public void ReadFile(string path)
    {
        if (!Path.Equals(path, StringComparison.OrdinalIgnoreCase))
        {
            Sheet = null;
        }

        Path = path;
        Kind = Gumption.Data.ExcelWorkbook.IsNamed(path) ? ProductSourceKind.Excel : ProductSourceKind.Csv;
    }

    /// <summary>
    /// The sheet that holds the products, when <see cref="Kind"/> is <c>excel</c>. Null reads the only
    /// sheet with anything on it; a workbook with several is a fault until one is named,
    /// since the first, or the one last looked at, changes as people work in the file.
    /// </summary>
    public string? Sheet { get; set; }

    /// <summary>
    /// What separates the values in the item list's file: "comma" (the default), "tab",
    /// "semicolon" or "pipe" (<see cref="Gumption.Data.ListDelimiters"/>). Never guessed
    /// from the file: a header read as one column holding another separator is a fault,
    /// and the station keeps printing from its copy.
    /// </summary>
    public string Delimiter { get; set; } = Gumption.Data.ListDelimiters.Default;

    /// <summary>The database the item list is read from, when <see cref="Kind"/> is <c>odbc</c>.</summary>
    public OdbcSpec? Odbc { get; set; }

    /// <summary>
    /// Whether an item list is named: a file, or a database's connection and query. Says
    /// nothing of whether it can be read.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool HasList => Kind switch
    {
        ProductSourceKind.Odbc => Odbc is { } odbc && !string.IsNullOrWhiteSpace(odbc.Connection) && !string.IsNullOrWhiteSpace(odbc.Query),
        _ => !string.IsNullOrWhiteSpace(Path),
    };

    /// <summary>
    /// The encoding the item list is saved in: "utf-8" (the default), or another such as
    /// "windows-1252", which many registers export. A byte-order mark in the file
    /// overrides it. A byte that is not text in it is reported, with its line, and a
    /// label holding it is refused; it is never guessed at.
    /// </summary>
    public string Encoding { get; set; } = Gumption.Data.TextEncodings.Default;

    /// <summary>
    /// Field name to source column(s). Every item column is also available under its
    /// own header. Templates and the UI rely on <c>itemNumber</c>, <c>name</c> and
    /// <c>price</c>; the weight line on <c>uom</c> and <c>fixedWeight</c> (ounces).
    /// </summary>
    public Dictionary<string, string> Columns { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// What a row's <c>approval</c> says when somebody has approved it, for a station that maps
    /// that field in <see cref="Columns"/> or <see cref="ItemValuesColumns"/> and so asks (D81): a
    /// regular expression the whole of it must match, whatever its case, such as <c>yes</c>,
    /// <c>AB|CD</c> for two people's initials, or <c>.+</c> for anything written, where the column
    /// is filled in only as a row is approved. Blank is never approved.
    /// </summary>
    public string Approved { get; set; } = "approved";

    /// <summary>
    /// Rows to keep: column to a regular expression its value must match, all of them.
    /// For exports that carry rows the counter should never see -- deleted items, other
    /// makers' goods. E.g. <c>{ "status": "^1 " }</c>. Empty keeps every row.
    /// </summary>
    public Dictionary<string, string> Include { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Rows to keep where any one matches: column to a regular expression, at least one of
    /// which a row must match, besides every <see cref="Include"/>. E.g.
    /// <c>{ "dept": "^Bagged$", "category": "^Gifts$" }</c> reads the bagged and the gifts.
    /// Empty asks nothing.
    /// </summary>
    public Dictionary<string, string> IncludeAny { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Rows to leave out: column to a regular expression, any of which matching drops the
    /// row. Says "not" where <see cref="Include"/> cannot, since a site's patterns have no
    /// lookarounds (<see cref="SitePattern"/>). E.g. <c>{ "status": "^discontinued$" }</c>.
    /// </summary>
    public Dictionary<string, string> Exclude { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The most columns a list shows besides, the station's and a person's own together (D76): a line under a product's name, on the smallest screen.</summary>
    public const int MostAlsoShown = 3;

    /// <summary>
    /// What else every list of the station shows of each product, in this order, besides its name, its
    /// weight or count, its item number and its price (D75): columns of the list, or any other
    /// field, such as a <c>color</c> or a <c>brand</c>. It is said wherever the product is
    /// named, and searched. The first <see cref="MostAlsoShown"/> are; empty shows nothing else.
    /// </summary>
    public List<string> AlsoShow { get; set; } = [];

    /// <summary>
    /// Changes to each product's fields after the columns are mapped, in order (D17): such as
    /// a weight read off the end of the name, for a list that has it nowhere else.
    /// </summary>
    public List<ItemRule> Rules { get; set; } = [];

    /// <summary>Examples the rules must agree with, run when the configuration loads.</summary>
    public List<RuleCase> Cases { get; set; } = [];

    /// <summary>
    /// A file of values for single items, relative to the site: an <c>itemNumber</c>
    /// column, and a column for each field it gives, such as <c>fixedWeight</c> or
    /// <c>name</c>. An empty cell gives nothing. It is read after the rules, for what a list
    /// lacks and no rule can find, such as a weight the name does not carry; a weight it
    /// gives that differs from one a rule found holds the product until they agree. While it
    /// cannot be read, every product is held (D50). In the site's folder, it goes with the site.
    /// </summary>
    /// <remarks>UTF-8 separated by commas, or an Excel workbook (<c>.xlsx</c>, <c>.xlsm</c>) by its name.</remarks>
    public string? ItemValues { get; set; }

    /// <summary>
    /// The sheet of a workbook that holds the item values. Null reads the only sheet with
    /// anything on it; a workbook with several gives nothing until one is named.
    /// </summary>
    public string? ItemValuesSheet { get; set; }

    /// <summary>
    /// Field name to the item values' column that gives it, <c>itemNumber</c> among them: for a
    /// list kept for something else, read as it is, such as a shop's own list beside its
    /// register. One column, or <c>a|b</c> for the first that is not empty. Only the columns
    /// named here give anything, so a price the file also has does not take the place of the
    /// list's. Empty reads every column of the file as the field of its own name.
    /// </summary>
    public Dictionary<string, string> ItemValuesColumns { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public FactsSpec? Facts { get; set; }

    /// <summary>The station's offline copies of its items and its facts, and how old they may be.</summary>
    public OfflineSpec Offline { get; set; } = new();
}

/// <summary>
/// An item list read from a database through ODBC, as a register's back office keeps it.
/// The site writes one <c>SELECT</c>; its result's columns are the list's columns, mapped
/// to fields by <see cref="ProductSourceSpec.Columns"/> as a file's headers are. The driver
/// is the one the database's maker provides, installed on each station that reads it.
/// </summary>
/// <remarks>
/// The query is checked to be one statement that reads: a check against mistakes, not a
/// lock. Connect as a database user that can only read what the query names.
/// </remarks>
public sealed class OdbcSpec
{
    /// <summary>
    /// The ODBC connection string: a data source set up in Windows' ODBC Data Sources
    /// (<c>DSN=Register</c>), or a driver and its settings
    /// (<c>Driver={ODBC Driver 18 for SQL Server};Server=BACKOFFICE;Database=Register;Trusted_Connection=Yes</c>).
    /// It may not hold a password: the site's configuration is kept in plain text, and a
    /// shared site copies it to every station. A database user's name may be here
    /// (<c>UID=reader</c>), and its password in each station computer's settings
    /// (<see cref="ProtectedPassword"/>).
    /// </summary>
    public string Connection { get; set; } = string.Empty;

    /// <summary>
    /// The database user's password, as <see cref="SecretStore"/> keeps it encrypted for this
    /// computer: from this computer's settings (<see cref="LocalSettings.DatabasePassword"/>),
    /// never from the station's file, and never written to one. Decrypted only to connect,
    /// and given to the driver as <c>PWD</c>.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? ProtectedPassword { get; set; }

    /// <summary>
    /// One <c>SELECT</c> (or <c>WITH ... SELECT</c>) returning a row for each item. Name
    /// each column with <c>AS</c> where it is worked out rather than read, so it can be
    /// mapped.
    /// </summary>
    public string Query { get; set; } = string.Empty;

    /// <summary>
    /// How long connecting, and then the query, may each take, in seconds, from 1 to 600.
    /// Default 15, the time ODBC itself gives a connection. A station waits for the
    /// database when it starts or reloads, so one that does not answer holds its screen
    /// until this passes, before it turns to its copy; its checks while running wait in
    /// the background.
    /// </summary>
    public int TimeoutSeconds { get; set; } = 15;
}

/// <summary>
/// The station's offline copies of its item list and of its facts, one policy for both.
/// Every read is kept, but one that is not whole (empty, cut short, a record of the wrong
/// length, a column the station reads missing) does not replace a copy that is. When a
/// source cannot be read, or is not whole, the station prints from its copy and shows its
/// age, measured from the last time the source was read, or, for Larder's file, from when
/// Larder made it (D86). What a station read live ages the same way, and a running station
/// reads both sources again every
/// <see cref="CheckMinutes"/>, so it prints a change without a restart, and a station left
/// running is held as one restarted would be. A copy is used only for the source it was
/// read from. Only the station app keeps copies; the preflight tool and the designer read
/// the sources themselves.
/// </summary>
public sealed class OfflineSpec
{
    /// <summary>
    /// Where the copies are kept, relative to the configuration: the facts' in it, the
    /// items' in its <c>items</c> folder. Default: beside this machine's settings, in
    /// <c>facts\&lt;station id&gt;</c> and <c>items\&lt;station id&gt;</c>.
    /// </summary>
    public string? Folder { get; set; }

    /// <summary>
    /// How often a running station reads its item list and its facts again, in minutes.
    /// Default 10, as for a shared site. A read confirms what is unchanged current, so its
    /// age starts again; a station loads again when either changed, went away or came back.
    /// </summary>
    public double CheckMinutes { get; set; } = 10;

    /// <summary>The most minutes between two reads: a day.</summary>
    public const double MostCheckMinutes = 1440;

    /// <summary>The longest time before a warning or a hold, in days: ten years. Longer is never, which null says.</summary>
    public const double MostDays = 3650;

    /// <summary>Report a copy older than this, in hours. Default 24; null never warns.</summary>
    public double? WarnAfterHours { get; set; } = 24;

    /// <summary>
    /// Hold every label when either copy is older than this, in days. Default 7, a guess
    /// for a site to set (one label vendor's cloud allows 5); null never holds.
    /// </summary>
    public double? RefuseAfterDays { get; set; } = 7;
}

/// <summary>
/// How a station that follows a shared site treats its copy of it (D8). The station
/// prints from its own copy of the latest published snapshot, checks the shared location
/// for a newer one, and keeps printing from its copy when the location cannot be read.
/// The copy's age is measured from the last time the location was read, as the facts'
/// is: designs that have not changed are old but current.
/// </summary>
public sealed class SiteCopySpec
{
    /// <summary>How often a station checks for a newer publish, in minutes. Default 10. One in use checks as a product is picked too (D64).</summary>
    public double CheckMinutes { get; set; } = 10;

    /// <summary>Report a copy not confirmed current for this long, in hours. Default 24; null never warns.</summary>
    public double? WarnAfterHours { get; set; } = 24;

    /// <summary>
    /// Hold every label when the copy has not been confirmed current for this long, in
    /// days. Default 7, the same guess as the facts' copy; null never holds.
    /// </summary>
    public double? RefuseAfterDays { get; set; } = 7;
}

/// <summary>
/// Whether and where Gumption looks for a newer version of itself (D11). A station looks
/// when it starts, and offers what it finds on its Settings screen, behind the PIN; it
/// installs one only when asked, and never in the middle of printing. Only a copy that
/// Gumption's installer installed looks at all.
/// </summary>
public sealed class UpdatesSpec
{
    /// <summary>
    /// Whether Gumption looks for a newer version, when it starts or when asked. Default
    /// true. False never contacts the source.
    /// </summary>
    public bool Check { get; set; } = true;

    /// <summary>
    /// How often a running station looks again, in hours, from 1 to 168. Default 24: a
    /// station may run for weeks without a restart, and looking only at a start would
    /// leave it never seeing a release. A look that fails is tried again in an hour,
    /// whatever this says, so a station started before its network was up does not wait a
    /// whole period. Past a week is in practice not looking; <see cref="Check"/> false
    /// says that plainly.
    /// </summary>
    public double CheckHours { get; set; } = 24;

    /// <summary>
    /// Where it looks: a GitHub repository's address, for that repository's releases; or a
    /// web address or a folder's full path holding releases as Gumption's packaging writes
    /// them. Null for Gumption's own releases, at the repository its About names.
    /// </summary>
    public string? Source { get; set; }

    /// <summary>
    /// Allow an <c>http://</c> source. Off by default: releases are not code-signed, so
    /// the connection is all that vouches for what is installed, and anyone on the network
    /// between could hand a station a program of their own as an update.
    /// </summary>
    public bool AllowUnencrypted { get; set; }
}

/// <summary>
/// The facts join: statements kept in their own table, keyed by a product id, and
/// reached from a site's item codes through a keys file.
/// </summary>
public sealed class FactsSpec
{
    /// <summary>
    /// The facts table: one row per product, or per version of one -- only rows whose
    /// <see cref="StatusColumn"/> is <see cref="CurrentStatus"/> are used.
    /// </summary>
    /// <remarks>
    /// A CSV file, or by its name an Excel workbook (<c>.xlsx</c>, <c>.xlsm</c>, D39) or the file
    /// Larder makes for a store (<c>.json</c>, D84). Of the other settings, Larder's file is read
    /// by <see cref="Site"/> alone.
    /// </remarks>
    public required string Table { get; set; }

    /// <summary>Whether the facts are in Larder's file, which has the words each label prints and not columns to map.</summary>
    [JsonIgnore]
    public bool IsLarder => Gumption.Data.LarderFile.IsNamed(Table);

    /// <summary>
    /// The sheet of a workbook that holds the facts table. Null reads the only sheet with
    /// anything on it; a workbook with several is a fault until one is named.
    /// </summary>
    public string? Sheet { get; set; }

    /// <summary>The facts table's product-id column.</summary>
    public string KeyColumn { get; set; } = "product";

    /// <summary>The column saying which version is current; null uses every row.</summary>
    public string? StatusColumn { get; set; } = "status";

    public string CurrentStatus { get; set; } = "current";

    /// <summary>
    /// Facts rows to keep: column to a regular expression its value must match, as
    /// <see cref="ProductSourceSpec.Include"/> does for items.
    /// </summary>
    public Dictionary<string, string> Include { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Facts-row values to check: column to a regular expression the value should
    /// match. Unlike <see cref="Include"/>, a row that does not match is still used,
    /// and the product is flagged for review -- for a table that also holds rows meant
    /// for other labels or uses, e.g. <c>{ "label": "(?i)^(house)?$" }</c>.
    /// </summary>
    public Dictionary<string, string> Expect { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The keys file, columns <c>site,code,product</c> or those <see cref="KeysColumns"/> names:
    /// which product id each site's item code is. Optional when the item list carries the id
    /// itself (<see cref="ProductColumn"/>).
    /// </summary>
    /// <remarks>A CSV file or a workbook, as <see cref="Table"/> is; it may be the same workbook.</remarks>
    public string? Keys { get; set; }

    /// <summary>The sheet of a workbook that holds the keys, as <see cref="Sheet"/> is the facts table's.</summary>
    public string? KeysSheet { get; set; }

    /// <summary>
    /// What the keys file calls its columns, where it has names of its own, such as
    /// <c>{ "code": "PLU", "product": "Recipe" }</c>: for <c>site</c>, <c>code</c>, <c>product</c>,
    /// and <c>note</c>, which is read by no label (<see cref="Data.KeysProposal"/>). One not named is
    /// called that.
    /// </summary>
    public Dictionary<string, string> KeysColumns { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>What <see cref="KeysColumns"/> may name.</summary>
    public static readonly IReadOnlyList<string> KeysFields = ["site", "code", "product", "note"];

    /// <summary>What the keys file calls one of <see cref="KeysFields"/>.</summary>
    public string KeysColumn(string field) =>
        KeysColumns.TryGetValue(field, out string? column) && !string.IsNullOrWhiteSpace(column) ? column.Trim() : field;

    /// <summary>
    /// This station's store, as the keys file's <c>site</c> column names it, or the <c>id</c> of
    /// the site that Larder's file is for: whose rows, or file, say which product each of its
    /// codes is. A store, not a site in the sense of the whole
    /// configuration: the stores of one site each have their own.
    /// </summary>
    public string? Site { get; set; }

    /// <summary>
    /// The encoding the facts table and the keys file are saved in, as
    /// <see cref="ProductSourceSpec.Encoding"/> is the item list's. Default "utf-8".
    /// </summary>
    public string Encoding { get; set; } = Gumption.Data.TextEncodings.Default;

    /// <summary>
    /// No longer used when a label prints, and read only so the configuration can say so
    /// while it is still set. It named a store whose keys were lent for codes this one did
    /// not list; but registers numbered apart reuse codes, and the same code can be another
    /// product at the other store. Each store's own rows are used instead, and
    /// <see cref="Data.KeysProposal"/> proposes the other store's for a person to check.
    /// </summary>
    public string? FallbackSite { get; set; }

    /// <summary>
    /// An item-list column holding the product id directly. When the item list has it,
    /// it is used instead of the keys file. Matched by exact header, since item lists often
    /// have a differently-cased column for the name. Null reads none: for a list with a column
    /// of that name which holds something else, beside a keys file.
    /// </summary>
    public string? ProductColumn { get; set; } = "product";
}

public enum ZoneType
{
    Text,
    Image,
    Barcode,

    /// <summary>A rectangle: filled, or outlined with <see cref="ZoneSpec.Stroke"/>. A thin filled box is a line.</summary>
    Box,

    /// <summary>
    /// A Nutrition Facts panel, drawn from the finished panel in <see cref="ZoneSpec.Panel"/>'s
    /// field (D22): its type at the sizes 21 CFR 101.9(d) sets and never under 1/16", with the
    /// rules <see cref="ZoneSpec.PanelGraphics"/> names. Refused when it does not fit.
    /// </summary>
    NutritionFacts,
}

public enum HorizontalAlign
{
    Left,
    Center,
    Right,
}

public enum VerticalAlign
{
    Top,
    Center,
    Bottom,
}

public enum ImageStretch
{
    Uniform,
    Fill,
}

public enum BarcodeSymbology
{
    /// <summary>Code 39, drawn by this project's own encoder.</summary>
    Code39,
    Code128,
    UpcA,
    Ean13,
    QrCode,
    DataMatrix,

    /// <summary>GS1-128, for a case: a Code 128 of GS1's fields (<see cref="Fields.Gs1Barcode"/>).</summary>
    Gs1Code128,

    /// <summary>The same fields in a square.</summary>
    Gs1DataMatrix,
}

/// <summary>A rectangle on the label and what goes in it.</summary>
/// <remarks>
/// Positions are from the stock's top-left corner, before the station's calibration.
/// </remarks>
public sealed class ZoneSpec
{
    public required string Id { get; set; }

    public ZoneType Type { get; set; } = ZoneType.Text;

    public required Length X { get; set; }

    public required Length Y { get; set; }

    public required Length Width { get; set; }

    public required Length Height { get; set; }

    /// <summary>
    /// Print this zone only when this expands to something other than empty, 0,
    /// false or no -- e.g. <c>"{fixedWeight}"</c> hides the weight line on products sold
    /// by count.
    /// </summary>
    public string? When { get; set; }

    public string? Notes { get; set; }

    // ---- text ----

    /// <summary>
    /// The text, with <c>{field}</c> and <c>{field:format}</c> placeholders. A line
    /// whose placeholders are all empty is dropped, so optional statements vanish
    /// cleanly. In a text zone, <c>&lt;b&gt;</c> and <c>&lt;/b&gt;</c> mark a run printed in
    /// <see cref="BoldFace"/>, on one line (<see cref="Fields.BoldRuns"/>, D21). For
    /// barcodes, the data to encode.
    /// </summary>
    public string? Text { get; set; }

    public FaceConfig? Face { get; set; }

    /// <summary>
    /// The face <see cref="Text"/>'s bold runs print in, named as <see cref="Face"/> is,
    /// with its own file: usually the same family at weight Bold. No default: a face is the
    /// design's, and a label whose text has a run is refused while none is named. In a
    /// regulated zone it is measured as the face is, and its letters held to the same floor.
    /// </summary>
    public FaceConfig? BoldFace { get; set; }

    /// <summary>A fixed size. Exclusive with <see cref="MinSize"/>/<see cref="MaxSize"/>.</summary>
    public Length? Size { get; set; }

    /// <summary>Smallest size auto-fit may use. Not allowed on regulated zones -- the floor is computed.</summary>
    public Length? MinSize { get; set; }

    public Length? MaxSize { get; set; }

    public bool Wrap { get; set; } = true;

    /// <summary>
    /// Rotation of an unregulated text zone or a barcode, clockwise: 0, 90 or 270. What is in
    /// it is fitted to the rotated box, whose width and height stay the label's.
    /// </summary>
    public int Rotate { get; set; }

    public HorizontalAlign Align { get; set; } = HorizontalAlign.Left;

    public VerticalAlign VAlign { get; set; } = VerticalAlign.Top;

    /// <summary>
    /// Text covered by 21 CFR 101.2(c): the ingredient list, the allergen statement,
    /// the packer line. Fitted from the 1/16" floor up, and the label is refused if it
    /// does not fit. Letter case is read from the text itself, not configured.
    /// </summary>
    public bool Regulated { get; set; }

    /// <summary>
    /// The minimum letter height for this regulated zone. Defaults to 1/16" (21 CFR
    /// 101.2(c)); <b>a value below that is refused</b>. A net quantity's is worked out from
    /// <see cref="TemplateSpec.PackageFront"/>, which this may raise and never lower.
    /// </summary>
    public Length? MinLetterHeight { get; set; }

    /// <summary>
    /// A product field holding this zone's minimum letter height as a length, e.g.
    /// <c>"0.125in"</c>, for a floor that varies by package. Overrides
    /// <see cref="MinLetterHeight"/> when the product has a value; never lowers the 1/16" floor,
    /// nor what the package's front asks of a net quantity.
    /// A product with no value, on a zone with no <see cref="MinLetterHeight"/>, is held to
    /// 1/16" and reported by the preflight (<see cref="Rendering.Preflight.UnsetMinimum"/>).
    /// </summary>
    public string? MinLetterHeightField { get; set; }

    // ---- image ----

    /// <summary>A PNG, relative to the configuration file.</summary>
    public string? Image { get; set; }

    public ImageStretch Stretch { get; set; } = ImageStretch.Uniform;

    /// <summary>
    /// If false, a missing image file is a warning and the zone is left blank. For
    /// assets not yet on this machine; a station's configuration should leave it true.
    /// </summary>
    public bool ImageRequired { get; set; } = true;

    // ---- barcode ----

    public BarcodeSymbology Symbology { get; set; } = BarcodeSymbology.Code39;

    /// <summary>
    /// The narrowest bar, or for 2-D codes the module size. Rounded to whole printer
    /// dots, so every bar of a width is the same number of dots.
    /// </summary>
    public Length? NarrowBar { get; set; }

    /// <summary>Wide-to-narrow ratio. Code 39 only; 2.0 to 3.0.</summary>
    public double WideRatio { get; set; } = 3.0;

    /// <summary>Quiet zone in modules each side; null for the symbology's own minimum.</summary>
    public int? QuietZone { get; set; }

    // ---- box ----

    /// <summary>Outline thickness for a box; null fills it.</summary>
    public Length? Stroke { get; set; }

    // ---- Nutrition Facts ----

    /// <summary>
    /// The product field holding the finished panel, e.g. <c>facts.panel</c>: a
    /// <see cref="Nutrition.NutritionPanel"/> as JSON. A product without one is refused on this
    /// element; hide it with <see cref="When"/> for products that need no panel.
    /// </summary>
    public string? Panel { get; set; }

    /// <summary>
    /// The rules and spacing the panel is drawn with, by name: <c>fda-appendix-b</c>, the bars,
    /// hairlines and box Appendix B to Part 101 recommends. No default: the law sets no
    /// thickness, so the design names one, and a label with the element is refused until it does.
    /// </summary>
    public string? PanelGraphics { get; set; }
}

/// <summary>The graphics a Nutrition Facts element may name (<see cref="ZoneSpec.PanelGraphics"/>).</summary>
public static class PanelGraphicsNames
{
    /// <summary>Appendix B to Part 101's: 7 and 3 point bars, 1/4 point hairlines, a 1/2 point box.</summary>
    public const string AppendixB = "fda-appendix-b";

    public static IReadOnlyList<string> All { get; } = [AppendixB];
}

/// <summary>A face named the unambiguous way: family plus explicit weight and stretch.</summary>
/// <remarks>
/// Not a single family string, because WPF reads trailing words of one as style
/// names: "Franklin Gothic Demi Cond" -- the name Windows displays -- resolves to the
/// wider non-condensed file. The loader checks that what resolves is the family, weight
/// and stretch named, drawn as designed (<see cref="FaceIdentity"/>, D16).
/// </remarks>
public sealed class FaceConfig
{
    public required string Family { get; set; }

    public string Weight { get; set; } = "Normal";

    public string Stretch { get; set; } = "Normal";

    /// <summary>
    /// Where the font comes from: <c>gumption</c>, Gumption's own fonts, the same file on
    /// every computer; <c>site</c>, the site's own, which go with it (D49); or
    /// <c>windows</c>, the default, the fonts installed on this one.
    /// </summary>
    public FontSource Source { get; set; } = FontSource.Windows;

    /// <summary>
    /// For a Windows font, the file it resolved to when the design was made, e.g.
    /// <c>fradmcn.ttf</c>. Optional: a computer whose face comes from another file is
    /// warned, not refused, since a file's name is no part of the face (D16).
    /// </summary>
    public string? ExpectFile { get; set; }

    /// <summary>
    /// For a Windows font, its version when the design was made, as the font states it,
    /// e.g. <c>Version 7.07</c>. Optional: a computer with another version is warned.
    /// </summary>
    public string? ExpectVersion { get; set; }

    /// <summary>
    /// Used when this face is not installed. Allowed on unregulated zones only.
    /// </summary>
    public FaceConfig? Fallback { get; set; }
}
