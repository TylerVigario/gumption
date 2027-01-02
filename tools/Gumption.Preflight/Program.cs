using System.IO;
using System.Windows.Media;
using Gumption.Configuration;
using Gumption.Data;
using Gumption.Fields;
using Gumption.Printing;
using Gumption.Rendering;

namespace Gumption.Preflight;

/// <summary>
/// dotnet run --project tools/Gumption.Preflight -- [--config path] [--settings file] [--station id] [--template id] [--products file] [--out dir] [--render] [--job sbpl|zpl] [--propose-keys store] [--printers]
/// </summary>
/// <remarks>
/// Writes <c>preflight-&lt;station&gt;.csv</c> per station and prints a summary.
/// <c>--template</c> checks every product against that one template instead of its own --
/// how a new layout is tried against the whole catalogue before it goes live.
/// <c>--products</c> checks that list in place of each station's own: a list before a
/// station is pointed at it, or the starter's made-up sample, <c>config/sample/products.csv</c>,
/// since the starter's station has no list until its guided setup gives it one.
/// <c>--settings</c> names a computer's settings file, and checks the station that computer
/// runs as the way it prints there: its printer, the list it reads, and the database password
/// it keeps, which only that computer can read. With
/// <c>--render</c> it also writes a PNG of every printable label in reading orientation
/// (stock artwork not included) so geometry can be checked by eye; with <c>--job &lt;language&gt;</c>,
/// the job for each in that printer language, as it would be sent. <c>--printers</c> lists this
/// machine's printers, the language detected for each, and how each station would print.
/// <c>--propose-keys &lt;store&gt;</c> writes <c>proposed-keys-&lt;station&gt;.csv</c>: for each of the
/// station's codes its own keys rows do not name, that store's row for the code, in the keys
/// file's columns, for a person to check before copying it in (<see cref="KeysProposal"/>).
/// </remarks>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        string configPath = Arg(args, "--config") ?? Path.Combine("config", "gumption.jsonc");
        string? stationId = Arg(args, "--station");
        string? templateId = Arg(args, "--template");
        string outDir = Arg(args, "--out") ?? Path.Combine("out", "preflight");
        bool render = args.Contains("--render");
        string? jobLanguage = Arg(args, "--job");
        ILabelEncoder? jobEncoder = jobLanguage is null
            ? null
            : LabelEncoders.For(Enum.Parse<PrinterLanguage>(jobLanguage, ignoreCase: true));

        LoadResult load = ConfigLoader.Load(configPath);
        foreach (ConfigIssue issue in load.Issues)
        {
            Console.WriteLine(issue);
        }

        if (!load.Ok)
        {
            Console.WriteLine("Configuration has errors; nothing was checked.");
            return 2;
        }

        LabelConfig config = load.Config!;
        if (Arg(args, "--settings") is { } settingsPath)
        {
            if (!File.Exists(settingsPath))
            {
                Console.WriteLine($"No settings file at {Path.GetFullPath(settingsPath)}; nothing was checked.");
                return 2;
            }

            LocalSettings local = LocalSettings.Load(settingsPath, out string? settingsError);
            if (settingsError is not null)
            {
                Console.WriteLine($"{Path.GetFullPath(settingsPath)} is not a settings file Gumption can read; nothing was checked.");
                return 2;
            }

            if (local.Fault is { } fault)
            {
                Console.WriteLine($"{fault.Why}. The copy kept of it was read instead.");
            }

            if (local.ApplyTo(config, stationId) is not { } asPrinted)
            {
                Console.WriteLine($"{Path.GetFullPath(settingsPath)} runs as a station this configuration does not have; nothing was checked.");
                return 2;
            }

            Console.WriteLine($"{asPrinted.Name} is checked as this computer prints it, at {asPrinted.Printer.Dpi} dpi.");
        }

        if (Arg(args, "--products") is { } list)
        {
            foreach (StationProfile s in config.Stations)
            {
                s.Products.ReadFile(Path.GetFullPath(list));
            }
        }

        if (Arg(args, "--print-to") is { } queueName)
        {
            return PrintTo(config, queueName, stationId, templateId, args);
        }

        if (args.Contains("--printers"))
        {
            var catalog = new PrinterCatalog();
            Console.WriteLine("Printers on this machine:");
            foreach (InstalledPrinter printer in catalog.Printers)
            {
                Console.WriteLine($"  {printer.Name}");
                Console.WriteLine($"      driver {printer.Driver}, port {printer.Port}");
                Console.WriteLine($"      language {printer.Language?.Name() ?? "not recognised -- prints through its driver"}" +
                    (printer.Dpi is { } dpi ? $", {dpi} dpi" : string.Empty));
            }

            Console.WriteLine("Stations:");
            foreach (StationProfile station in config.Stations)
            {
                PrintRoute route = LabelSinks.Resolve(config, station, catalog);
                Console.WriteLine($"  {station.Name}: {route.Sink.Description}");
                foreach (string warning in route.Warnings)
                {
                    Console.WriteLine($"      ! {warning}");
                }
            }

            return 0;
        }

        if (args.Contains("--save-designs"))
        {
            // Re-save every stock and template through DesignStore: the canonical format
            // the designer writes, so hand-made or migrated files diff cleanly afterwards.
            // One save, as the Design screen's, so a file named other than its design's id
            // moves to its name without writing over another's.
            foreach (string file in DesignStore.Save(config, config.Stocks, config.Templates, []))
            {
                Console.WriteLine($"  {file}");
            }

            return 0;
        }

        if (Arg(args, "--export-rule") is { } rulePath)
        {
            CapacityRule.Export(config, rulePath);
            Console.WriteLine($"Fit rule written to {Path.GetFullPath(rulePath)}");
            return 0;
        }

        TemplateSpec? onlyTemplate = null;
        if (templateId is not null && (onlyTemplate = config.FindTemplate(templateId)) is null)
        {
            Console.WriteLine($"No template \"{templateId}\" in the configuration.");
            return 2;
        }

        Directory.CreateDirectory(outDir);
        var renderer = new LabelRenderer(config);
        int blocked = 0;

        foreach (StationProfile station in config.Stations.Where(s => stationId is null || s.Id.Equals(stationId, StringComparison.OrdinalIgnoreCase)))
        {
            if (!station.Products.HasList)
            {
                Console.WriteLine($"{station.Name}: {NoList}");
                continue;
            }

            ProductLoadResult products = ProductLoader.Load(config, station);
            IReadOnlyList<string> age = products.Facts?.Copy.MadeAt is { } made ? OfflineFactsSource.Notes(station.Products.Offline, made, DateTimeOffset.UtcNow) : [];
            foreach (string problem in products.Problems.Concat(age))
            {
                Console.WriteLine($"  data: {problem}");
            }

            IReadOnlyList<PreflightRow> rows = Rendering.Preflight.Run(config, station, products.Products, onlyTemplate);
            string csv = Path.Combine(outDir, $"preflight-{station.Id}.csv");
            File.WriteAllText(csv, Rendering.Preflight.ToCsv(rows), new System.Text.UTF8Encoding(true));
            Console.Write(Rendering.Preflight.Summary(rows, station));
            Console.WriteLine($"  report: {Path.GetFullPath(csv)}");

            if (Arg(args, "--propose-keys") is { } there)
            {
                ProposeKeys(config, station, products.Products, there, outDir);
            }

            foreach (PreflightRow row in rows.Where(r => r.Status != PreflightStatus.Ok))
            {
                Console.WriteLine($"    {row.Status,-7} {row.Product.Code,-8} {row.Product.Name}");
                foreach (string finding in row.Findings)
                {
                    Console.WriteLine($"             - {finding}");
                }
            }

            blocked += rows.Count(r => r.Status == PreflightStatus.Blocked);

            if (render || jobEncoder is not null)
            {
                string dir = Path.Combine(outDir, station.Id);
                Directory.CreateDirectory(dir);
                foreach (PreflightRow row in rows.Where(r => r.Status != PreflightStatus.Blocked))
                {
                    LabelRender label = renderer.Render(station, row.Template, row.Product, DateTime.Today, answers: CounterQuestions.StandIns(row.Template, row.Product, DateTime.Today));
                    string stem = Path.Combine(dir, $"{row.Product.Code}-{row.Template.Id}");
                    if (render)
                    {
                        label.Bitmap!.SavePng(stem + ".png", label.Dpi);
                    }

                    if (jobEncoder is not null)
                    {
                        File.WriteAllBytes(stem + jobEncoder.FileExtension, LabelSinks.Job(label, 1, jobEncoder));
                    }
                }

                Console.WriteLine($"  labels: {Path.GetFullPath(dir)}");
            }
        }

        return blocked > 0 ? 1 : 0;
    }

    /// <summary>
    /// Writes the rows <paramref name="there"/>'s keys give for codes <paramref name="station"/>'s
    /// own do not, with both stores' names for each item where the other store's list can be
    /// read, and says what to do with them.
    /// </summary>
    private static void ProposeKeys(LabelConfig config, StationProfile station, IReadOnlyList<Product> products, string there, string outDir)
    {
        if (station.Products.Facts is not { Site: { } here } facts || ProductSources.Keys(config, facts) is not { } keys)
        {
            Console.WriteLine($"  proposed keys: {station.Name} has no keys file, so there is nothing to propose");
            return;
        }

        foreach (string problem in keys.Problems)
        {
            Console.WriteLine($"  keys: {problem}");
        }

        // The other store's names for the items, from its own list where a station of this
        // configuration reads it: what a person compares, since equal codes prove nothing.
        var namesThere = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (StationProfile other in config.Stations.Where(s => s.Products.HasList && string.Equals(s.Products.Facts?.Site, there, StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                foreach (Product item in ProductLoader.Load(config, other).Products)
                {
                    namesThere.TryAdd(item.Code, item.Name);
                }
            }
            catch (Exception e) when (e is InvalidDataException or IOException or InvalidOperationException)
            {
                Console.WriteLine($"  proposed keys: {other.Name}'s list could not be read ({e.Message}), so its names are not shown");
            }
        }

        IReadOnlyList<KeysProposal.Row> rows = KeysProposal.For(keys, here, there, products, namesThere, station.Products.Facts);
        string path = Path.Combine(outDir, $"proposed-keys-{station.Id}.csv");
        File.WriteAllText(path, KeysProposal.ToCsv(keys.Header, here, there, rows, station.Products.Facts), new System.Text.UTF8Encoding(true));
        Console.WriteLine($"  proposed keys: {there}'s rows for {Counted.Of(rows.Count, "code")} of {station.Name}'s that {here}'s rows do not list: {Path.GetFullPath(path)}");
        if (rows.Count > 0)
        {
            Console.WriteLine($"    Check each is the same product at both stores. Copy those that are into the keys file as they are; give each that is not a row of {here}'s own with no product.");
            foreach (KeysProposal.Row row in rows)
            {
                Console.WriteLine($"    {row.Code,-8} {row.NameHere} | {(row.NameThere.Length > 0 ? row.NameThere : "(no name)")} at {there} | {row.Product}");
            }
        }
    }

    /// <summary>
    /// --print-to &lt;queue&gt; [--station id] [--template id | --test-pattern] [--product code] [--copies n] [--dpi n]
    /// One real print, through the same route a station would take to that queue: its
    /// own language if recognised, otherwise its Windows driver.
    /// </summary>
    private static int PrintTo(LabelConfig config, string queue, string? stationId, string? templateId, string[] args)
    {
        StationProfile source = stationId is null ? config.Stations[0] : config.FindStation(stationId)
            ?? throw new ArgumentException($"no station \"{stationId}\"");

        // Start from neutral: rotation, alignment, darkness and language belong to the
        // station's own printer (one feeding labels upside down needs 180 degrees), not to whichever
        // queue is being tried. Each can be given explicitly.
        PrinterProfile printer = DesignStore.Clone(source.Printer);
        printer.Queue = queue;
        printer.Output = args.Contains("--driver") ? PrinterOutput.Driver : PrinterOutput.Spooler;
        printer.Rotation = Arg(args, "--rotation") is { } rotation ? int.Parse(rotation, System.Globalization.CultureInfo.InvariantCulture) : 0;
        printer.Language = Arg(args, "--language") is { } language ? Enum.Parse<PrinterLanguage>(language, ignoreCase: true) : PrinterLanguage.Auto;
        printer.OffsetX = Length.Zero;
        printer.OffsetY = Length.Zero;
        printer.Calibration.Clear();
        printer.Darkness = null;
        printer.Speed = null;
        if (Arg(args, "--dpi") is { } dpi)
        {
            printer.Dpi = int.Parse(dpi, System.Globalization.CultureInfo.InvariantCulture);
        }

        var station = new StationProfile
        {
            Id = source.Id,
            Name = source.Name,
            Template = source.Template,
            TemplateCodes = source.TemplateCodes,
            Products = source.Products,
            Values = source.Values,
            Printer = printer,
        };

        PrintRoute route = LabelSinks.Resolve(config, station);
        Console.WriteLine(route.Sink.Description);
        foreach (string warning in route.Warnings)
        {
            Console.WriteLine($"  ! {warning}");
        }

        if (!station.Products.HasList)
        {
            throw new ArgumentException($"{station.Name}: {NoList}");
        }

        IReadOnlyList<Product> products = ProductLoader.Load(config, station).Products;
        string? code = Arg(args, "--product");
        Product product = (code is null ? products.FirstOrDefault() : products.FirstOrDefault(p => p.Code == code))
            ?? throw new ArgumentException($"no product \"{code}\" at {station.Name}");

        TemplateSpec design = templateId is not null
            ? config.FindTemplate(templateId) ?? throw new ArgumentException($"no template \"{templateId}\"")
            : TemplateSelection.For(config, station, product);
        TemplateSpec template = args.Contains("--test-pattern") ? TestPattern.For(design.Stock, printer.Dpi) : design;

        LabelRender render = new LabelRenderer(config).Render(station, template, product, DateTime.Today, answers: CounterQuestions.StandIns(template, product, DateTime.Today));
        if (!render.Printable)
        {
            foreach (ZoneOutcome problem in render.Problems)
            {
                Console.WriteLine($"  will not print: {problem.ZoneId}: {problem.Detail}");
            }

            return 1;
        }

        string record = Path.Combine("out", "print-to", $"{DateTime.Now:yyyyMMdd-HHmmss}-{template.Id}-{product.Code}.png");
        Directory.CreateDirectory(Path.GetDirectoryName(record)!);
        LabelSinks.AsSent(render).SavePng(record, render.Dpi);
        Console.WriteLine($"  as sent: {Path.GetFullPath(record)}");

        if (args.Contains("--dry-run"))
        {
            return 0;
        }

        int copies = Arg(args, "--copies") is { } c ? int.Parse(c, System.Globalization.CultureInfo.InvariantCulture) : 1;
        Console.WriteLine($"Printing {copies} x {template.Name} for {product.Code} {product.Name} at {printer.Dpi} dpi ({render.Bitmap!.Width} x {render.Bitmap.Height} dots)");
        PrintOutcome outcome = route.Sink.Print(render, copies);
        Console.WriteLine(outcome.Ok ? $"  {outcome.Message}" : $"  FAILED: {outcome.Message}");
        return outcome.Ok ? 0 : 1;
    }

    private const string NoList =
        "no product list yet; its guided setup asks for one. --products <file> checks a list here, such as config/sample/products.csv.";

    private static string? Arg(string[] args, string name)
    {
        int i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }
}
