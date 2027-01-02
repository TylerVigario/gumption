using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Gumption.Data;
using Gumption.Rendering;
using Gumption.Typography;
using Gumption.Typography.Rules;

namespace Gumption.Configuration;

public enum IssueSeverity
{
    Warning,
    Error,
}

/// <summary>A problem found in configuration, with where it is.</summary>
public sealed record ConfigIssue(IssueSeverity Severity, string Where, string Message)
{
    public override string ToString() => $"{Severity}: {Where}: {Message}";
}

public sealed record LoadResult(LabelConfig? Config, IReadOnlyList<ConfigIssue> Issues)
{
    public bool Ok => Config is not null && Issues.All(i => i.Severity != IssueSeverity.Error);
}

/// <summary>
/// Reads and validates configuration. Validation is the point: a mistake here prints
/// on stock, so the loader says what is wrong before anything renders.
/// </summary>
public static class ConfigLoader
{
    public static JsonSerializerOptions JsonOptions { get; } = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { UnknownSettings.Keep, NullSettings.Refuse } },
    };

    /// <param name="path">The configuration file.</param>
    /// <param name="runtimeDirectory">Where what a station writes goes, if not beside the configuration: see <see cref="LabelConfig.RuntimeDirectory"/>.</param>
    public static LoadResult Load(string path, string? runtimeDirectory = null)
    {
        string full = Path.GetFullPath(path);
        if (!File.Exists(full))
        {
            return new LoadResult(null, [new ConfigIssue(IssueSeverity.Error, full, "configuration file not found")]);
        }

        return Parse(File.ReadAllText(full), Path.GetDirectoryName(full)!, full, runtimeDirectory);
    }

    public static LoadResult Parse(string json, string baseDirectory, string source = "configuration", string? runtimeDirectory = null)
    {
        LabelConfig? config;
        try
        {
            config = JsonSerializer.Deserialize<LabelConfig>(json, JsonOptions);
        }
        catch (JsonException ex)
        {
            string where = ex.Path is null ? source : $"{source} {ex.Path}";
            string message = ex.InnerException?.Message ?? ex.Message;
            return new LoadResult(null, [new ConfigIssue(IssueSeverity.Error, where, message)]);
        }

        if (config is null)
        {
            return new LoadResult(null, [new ConfigIssue(IssueSeverity.Error, source, "configuration is empty")]);
        }

        config.BaseDirectory = baseDirectory;
        config.RuntimeDirectory = runtimeDirectory;
        config.SourceFile = File.Exists(source) ? source : null;

        var issues = new List<ConfigIssue>();
        DesignStore.LoadInto(config, issues);
        StationStore.LoadInto(config, issues);
        config.ResolveStocks();
        issues.AddRange(Validate(config));
        return new LoadResult(config, issues);
    }

    /// <summary>
    /// What is wrong with one station, as the whole configuration's check finds it: for a
    /// screen that edits it and says which of its parts each problem is in (D18).
    /// </summary>
    /// <param name="isThere">Whether a file a station reads is there; <see cref="File.Exists"/> if null. A screen does not look for one on another computer, which takes 21 seconds when that computer is off.</param>
    public static IReadOnlyList<ConfigIssue> ValidateStation(LabelConfig config, StationProfile station, Func<string, bool>? isThere = null)
    {
        var issues = new List<ConfigIssue>();
        ValidateStation(
            config,
            station,
            (where, message) => issues.Add(new(IssueSeverity.Error, where, message)),
            (where, message) => issues.Add(new(IssueSeverity.Warning, where, message)),
            isThere ?? File.Exists);
        return issues;
    }

    public static IReadOnlyList<ConfigIssue> Validate(LabelConfig config)
    {
        var issues = new List<ConfigIssue>();

        void Error(string where, string message) => issues.Add(new(IssueSeverity.Error, where, message));
        void Warn(string where, string message) => issues.Add(new(IssueSeverity.Warning, where, message));

        if (config.Templates.Count == 0)
        {
            Error("templates", "no templates are defined");
        }

        if (config.Stations.Count == 0)
        {
            Error("stations", "no stations are defined");
        }

        WarnOfUnknown(config, string.Empty, Warn, "stations", "templates", "stocks");

        // A site's look: never a reason not to print, so a wrong value costs only itself.
        if (config.Branding?.Logo is { } logo && ImageFile.Problem(config.ResolvePath(logo)) is { } logoProblem)
        {
            Warn("branding.logo", $"{logoProblem}; the station shows no logo");
        }

        if (config.Branding?.Accent is { } accent && !BrandingSpec.TryParseAccent(accent, out _))
        {
            Warn("branding.accent", $"\"{accent}\" is not a colour (#RRGGBB); the station keeps its own accent");
        }

        foreach (var dup in config.Templates.GroupBy(t => t.Id, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
        {
            Error($"templates[{dup.Key}]", "template id is defined more than once");
        }

        foreach (var dup in config.Stocks.GroupBy(s => s.Id, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
        {
            Error($"stocks[{dup.Key}]", "stock id is defined more than once");
        }

        foreach (StockSpec stock in config.Stocks)
        {
            WarnOfUnknown(stock, $"stocks[{stock.Id}]", Warn);
            if (stock.Width <= Length.Zero || stock.Height <= Length.Zero)
            {
                Error($"stocks[{stock.Id}]", "width and height must both be positive");
            }

            if (stock.PreviewBackground is { } art && ImageFile.Problem(config.ResolvePath(art)) is { } artProblem)
            {
                Warn($"stocks[{stock.Id}].previewBackground", $"{artProblem}; previews will show plain stock");
            }
        }

        foreach (var dup in config.Stations.GroupBy(s => s.Id, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
        {
            // Name every place, so whoever fixes it can see which to keep (D14).
            string places = string.Join(", ", dup.Select(s => s.SourceFile is { } file ? StationStore.Shown(config, file) : SiteFolder.ConfigFileName));
            Error($"stations[{dup.Key}]", $"station id is defined more than once: in {places}");
        }

        if (config.DefaultStation is not null && config.FindStation(config.DefaultStation) is null)
        {
            Error("defaultStation", $"no station has id \"{config.DefaultStation}\"");
        }

        foreach (StationProfile station in config.Stations)
        {
            ValidateStation(config, station, Error, Warn, File.Exists);
        }

        foreach (TemplateSpec template in config.Templates)
        {
            ValidateTemplate(config, template, Error, Warn);
        }

        ValidateSiteCopy(config.SiteCopy, Error);
        ValidateUpdates(config.Updates, Error);
        return issues;
    }

    /// <summary>
    /// A setting this Gumption does not know does nothing here, so it is said (D23): a warning,
    /// since a slip in a colour's name is no reason not to print, and a newer Gumption's
    /// setting on a shared site none to refuse the rest of it.
    /// </summary>
    private static void WarnOfUnknown(object settings, string at, Action<string, string> warn, params string[] except)
    {
        foreach (UnknownSettings.Unknown unknown in UnknownSettings.In(settings, except))
        {
            warn($"{at}{unknown.Where}".TrimStart('.'), unknown.Meant.Length > 0
                ? $"this Gumption knows no such setting, so it does nothing here; \"{unknown.Meant}\" is the nearest it knows"
                : "this Gumption knows no such setting, so it does nothing here; if a newer Gumption wrote it, update this one");
        }
    }

    private static void ValidateUpdates(UpdatesSpec updates, Action<string, string> error)
    {
        // A relative folder would mean a different place depending on where Gumption was
        // started from, so the source is a full path or a web address.
        if (updates.Source is { } source && !IsUpdateSource(source))
        {
            error("updates.source", "must be a web address (http or https) or a folder's full path, or null for Gumption's own releases");
        }
        else if (updates.Source is { } plain && !updates.AllowUnencrypted
            && Uri.TryCreate(plain, UriKind.Absolute, out Uri? uri) && uri.Scheme == Uri.UriSchemeHttp)
        {
            error("updates.source", "http:// is not encrypted, and releases are not signed, so anyone on the network between could hand this station a program of their own as an update; use https:// or a folder, or set updates.allowUnencrypted to true for a network you trust");
        }

        if (updates.CheckHours is < 1 or > 168 || double.IsNaN(updates.CheckHours))
        {
            error("updates.checkHours", "must be from 1 to 168 hours (a week); to never look, set updates.check to false");
        }
    }

    /// <summary>A web address, or a folder's full path, including a share's (<c>\\server\share</c>).</summary>
    public static bool IsUpdateSource(string source) =>
        Uri.TryCreate(source, UriKind.Absolute, out Uri? uri) &&
        (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp || (uri.IsFile && Path.IsPathFullyQualified(source)));

    private static void ValidateOrders(LabelConfig config, StationProfile station, OrderSpec orders, string at, Action<string, string> error, Action<string, string> warn)
    {
        ValidateEncoding(orders.Encoding, $"{at}.encoding", error);
        if (ListDelimiters.Find(orders.Delimiter) is null)
        {
            error($"{at}.delimiter", $"\"{orders.Delimiter}\" is not a separator Gumption reads; use {ListDelimiters.Names}");
        }

        if (string.IsNullOrWhiteSpace(orders.Folder))
        {
            error($"{at}.folder", "names no folder; name the one orders are left in, or take \"orders\" out");
            return;
        }

        string folder = Path.TrimEndingDirectorySeparator(config.ResolveRuntimePath(orders.Folder));
        if (!Directory.Exists(folder))
        {
            warn($"{at}.folder", $"\"{folder}\" is not there, or cannot be reached from this computer; no order can be read until it is");
        }

        if (config.Stations.FirstOrDefault(s => s != station && s.Orders?.Folder is { Length: > 0 } other &&
            Path.TrimEndingDirectorySeparator(config.ResolveRuntimePath(other)).Equals(folder, StringComparison.OrdinalIgnoreCase)) is { } shares)
        {
            warn($"{at}.folder", $"is {shares.Name}'s as well: both would show, and could print, the same orders. Give each station a folder of its own");
        }
    }

    private static void ValidateEncoding(string? name, string at, Action<string, string> error)
    {
        if (TextEncodings.Find(name) is null)
        {
            error(at, $"\"{name}\" is not an encoding this computer knows; use \"utf-8\", or the one the file was saved in, e.g. \"windows-1252\"");
        }
    }

    private static void ValidateSiteCopy(SiteCopySpec copy, Action<string, string> error)
    {
        if (copy.CheckMinutes is < 1 or > 1440 || double.IsNaN(copy.CheckMinutes))
        {
            error("siteCopy.checkMinutes", "must be from 1 to 1440 minutes");
        }

        if (copy.WarnAfterHours is <= 0)
        {
            error("siteCopy.warnAfterHours", "must be more than 0, or null to never warn");
        }

        if (copy.RefuseAfterDays is <= 0)
        {
            error("siteCopy.refuseAfterDays", "must be more than 0, or null to never hold labels");
        }
    }

    private static void ValidateStation(
        LabelConfig config,
        StationProfile station,
        Action<string, string> error,
        Action<string, string> warn,
        Func<string, bool> isThere)
    {
        string at = StationStore.Where(config, station);
        WarnOfUnknown(station, at, warn);

        if (config.FindTemplate(station.Template) is null)
        {
            error($"{at}.template", $"no template has id \"{station.Template}\"");
        }

        foreach ((string code, string id) in station.TemplateCodes)
        {
            if (config.FindTemplate(id) is null)
            {
                error($"{at}.templateCodes[{code}]", $"no template has id \"{id}\"");
            }
        }

        // An empty line hides itself, so a regulated one naming a value this station leaves
        // empty, such as its packer line, would print without its statement, unsaid.
        foreach ((TemplateSpec template, ZoneSpec zone, string key) in StationSetup.EmptyRegulatedValues(config, station))
        {
            warn($"{at}.values", $"no {key}, which design \"{template.Id}\" prints in its regulated line \"{zone.Id}\", so its labels print without that line");
        }

        string known = string.Join(" and ", DateLabelRules.UsStates.States.Select(s => $"\"{s.Id}\" ({s.Name})"));
        foreach (string id in (station.DateLabelLaws ?? []).Where(id => id is null || DateLabelRules.UsStates.Find(id) is null))
        {
            error($"{at}.dateLabelLaws", $"\"{id}\" is not a state whose date-label law Gumption holds: {known}");
        }

        foreach ((string name, int days) in new[] { ("packDaysBack", station.PackDaysBack), ("packDaysAhead", station.PackDaysAhead) })
        {
            if (days is < 0 or > StationProfile.MaxPackDays)
            {
                error($"{at}.{name}", $"{days} is not a number of days from 0 to {StationProfile.MaxPackDays}");
            }
        }

        // Which law applies follows where the food is sold, so it is asked, not taken from the station's address.
        if (station.DateLabelLaws is null)
        {
            foreach (TemplateSpec template in StationSetup.PrintedDesigns(config, station))
            {
                if (template.Zones.FirstOrDefault(z => z.Type == ZoneType.Text && Fields.DateLabelWords.IsDateLabel(z.Text)) is { } dated)
                {
                    warn($"{at}.dateLabelLaws",
                        $"design \"{template.Id}\" prints a date label in \"{dated.Id}\", and the station does not say which date-label laws its food is sold under, " +
                        $"so the words are not checked: {known}, whichever apply, or [] for neither");
                }
            }
        }

        PrinterProfile p = station.Printer;
        if (p.Dpi is < 100 or > 1200)
        {
            error($"{at}.printer.dpi", $"{p.Dpi} is not a plausible printer resolution");
        }

        if (p.Rotation is not (0 or 180))
        {
            error($"{at}.printer.rotation", $"{p.Rotation} is not supported; use 0 or 180");
        }

        foreach ((string stockId, Calibration calibration) in p.Calibration)
        {
            if (config.FindStock(stockId) is null)
            {
                warn($"{at}.printer.calibration[{stockId}]", "no stock has this id, so this calibration is never used");
            }

            if (calibration.Rotation is { } r && r is not (0 or 180))
            {
                error($"{at}.printer.calibration[{stockId}].rotation", $"{r} is not supported; use 0 or 180");
            }
        }

        foreach (StockSpec stock in config.Stocks.Where(s => s.Width.ToDots(p.Dpi) > p.MaxWidthDots))
        {
            warn($"{at}.printer",
                $"stock \"{stock.Id}\" is {stock.Width.ToDots(p.Dpi)} dots wide at {p.Dpi} dpi; this printer takes {p.MaxWidthDots}. " +
                "Designs on it cannot print at this station.");
        }

        if (p.Language != PrinterLanguage.Auto && Printing.LabelEncoders.TryGet(p.Language, out Printing.ILabelEncoder? language) && language!.MaxWidthDots is { } most)
        {
            foreach (StockSpec stock in config.Stocks.Where(s => s.Width.ToDots(p.Dpi) > most))
            {
                warn($"{at}.printer.language",
                    $"stock \"{stock.Id}\" is {stock.Width.ToDots(p.Dpi)} dots wide at {p.Dpi} dpi; {language.Language.Name()} carries at most {most}. " +
                    "Designs on it cannot print in it at this station; output \"driver\" prints them through the Windows driver.");
            }
        }

        ValidatePrinter(p, $"{at}.printer", error, warn);

        // A warning, not an error: one configuration serves every station, and each
        // station's product list is often only on that station, or set by its own settings.
        // A station whose own list is missing prints from its offline copy of it, and with
        // none is refused when it loads its products.
        if (station.Products.Kind == ProductSourceKind.Odbc)
        {
            ValidateOdbc(station.Products.Odbc, $"{at}.products.odbc", error, warn);
        }
        else if (string.IsNullOrWhiteSpace(station.Products.Path))
        {
            warn($"{at}.products.path", "no product list yet; the station's guided setup asks for one before it prints");
        }
        else if (station.Products.Kind == ProductSourceKind.Csv && ExcelWorkbook.IsNamed(station.Products.Path))
        {
            error($"{at}.products.kind", $"\"{station.Products.Path}\" is an Excel workbook: set \"kind\" to \"excel\"");
        }
        else if (station.Products.Kind == ProductSourceKind.Excel && !ExcelWorkbook.IsNamed(station.Products.Path))
        {
            error($"{at}.products.kind", $"\"{station.Products.Path}\" is not an Excel workbook (.xlsx or .xlsm): for a file of text, set \"kind\" to \"csv\"");
        }
        else if (config.ResolvePath(station.Products.Path) is var products && !isThere(products))
        {
            warn($"{at}.products.path", $"\"{products}\" cannot be found on this computer; the station prints from its offline copy of the list if it has one, and nothing until it can read the list if not");
        }

        ValidatePatterns(station.Products.Include, $"{at}.products.include", error);
        ValidatePatterns(station.Products.IncludeAny, $"{at}.products.includeAny", error);
        ValidatePatterns(station.Products.Exclude, $"{at}.products.exclude", error);
        ItemRuleCheck.Validate(station.Products, $"{at}.products", error);
        ValidateApproval(station.Products, $"{at}.products", error, warn);
        if (station.Products.AlsoShow.Count > ProductSourceSpec.MostAlsoShown)
        {
            warn($"{at}.products.alsoShow", $"names {station.Products.AlsoShow.Count} columns, and the list shows the first {ProductSourceSpec.MostAlsoShown}");
        }

        // A warning, not an error: the station holds its products until the file can be read.
        if (!string.IsNullOrWhiteSpace(station.Products.ItemValues) && !isThere(config.ResolvePath(station.Products.ItemValues)))
        {
            warn($"{at}.products.itemValues", $"\"{config.ResolvePath(station.Products.ItemValues)}\" cannot be found; every product is held until it can be read, since what it corrects is not known");
        }

        if (!string.IsNullOrWhiteSpace(station.Products.ItemValuesSheet) && !ExcelWorkbook.IsNamed(station.Products.ItemValues))
        {
            warn($"{at}.products.itemValuesSheet", $"names the sheet \"{station.Products.ItemValuesSheet}\", and \"itemValues\" is not an Excel workbook (.xlsx or .xlsm), so it is not used");
        }

        if (station.Products.ItemValuesColumns.Count > 0)
        {
            string columns = $"{at}.products.itemValuesColumns";
            if (string.IsNullOrWhiteSpace(station.Products.ItemValues))
            {
                warn(columns, "names columns of the item values, and \"itemValues\" names no file, so it is not used");
            }
            else if (!station.Products.ItemValuesColumns.Any(c => c.Key.Equals("itemNumber", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(c.Value)))
            {
                warn(columns, "does not say which column holds the \"itemNumber\"; every product is held until it does");
            }
            else if (!station.Products.ItemValuesColumns.Any(c => !c.Key.Equals("itemNumber", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(c.Value)))
            {
                warn(columns, "names no column but the item number's, so the item values give nothing");
            }
        }

        ValidateEncoding(station.Products.Encoding, $"{at}.products.encoding", error);
        if (ListDelimiters.Find(station.Products.Delimiter) is null)
        {
            error($"{at}.products.delimiter", $"\"{station.Products.Delimiter}\" is not a separator Gumption reads; use {ListDelimiters.Names}");
        }

        foreach ((string field, string from) in station.Products.Facts is null ? station.Products.Columns : [])
        {
            if (from.Contains("facts.", StringComparison.OrdinalIgnoreCase))
            {
                warn($"{at}.products.columns[{field}]", $"names a column of the facts table (\"{from}\"), and the station has none");
            }
        }

        if (station.Products.Facts is { IsLarder: true } larder)
        {
            ValidateLarder(station.Products, larder, $"{at}.products", error, warn);
            if (!isThere(config.ResolvePath(larder.Table)))
            {
                warn($"{at}.products.facts.table", $"\"{config.ResolvePath(larder.Table)}\" cannot be read now; the station prints from its offline copy of the facts if it has one");
            }
        }
        else if (station.Products.Facts is { } facts)
        {
            ValidateEncoding(facts.Encoding, $"{at}.products.facts.encoding", error);
            ValidatePatterns(facts.Include, $"{at}.products.facts.include", error);
            ValidatePatterns(facts.Expect, $"{at}.products.facts.expect", error);
            foreach (string unknown in facts.KeysColumns.Keys.Where(k => !FactsSpec.KeysFields.Contains(k, StringComparer.OrdinalIgnoreCase)))
            {
                error($"{at}.products.facts.keysColumns[{unknown}]", $"is not one a keys file is read for; those are {string.Join(", ", FactsSpec.KeysFields)}");
            }

            foreach ((string name, string? path, string? sheet, string setting) in new[] { ("table", facts.Table, facts.Sheet, "sheet"), ("keys", facts.Keys, facts.KeysSheet, "keysSheet") })
            {
                if (!string.IsNullOrWhiteSpace(sheet) && !ExcelWorkbook.IsNamed(path))
                {
                    warn($"{at}.products.facts.{setting}", $"names the sheet \"{sheet}\", and \"{name}\" is not an Excel workbook (.xlsx or .xlsm), so it is not used");
                }

                // A warning, not an error: a facts table on a share that cannot be reached
                // now is what the station's offline copy is for.
                if (path is not null && !isThere(config.ResolvePath(path)))
                {
                    warn($"{at}.products.facts.{name}", $"\"{config.ResolvePath(path)}\" cannot be read now; the station prints from its offline copy of the facts if it has one");
                }
            }

            if (facts.Keys is not null && string.IsNullOrWhiteSpace(facts.Site))
            {
                error($"{at}.products.facts.site", "a keys file needs this station's store as its site column names it");
            }

            // Ignored now, and said while it is set: a setting the loader skipped without a
            // word would change what the station prints and leave no trace why.
            if (!string.IsNullOrWhiteSpace(facts.FallbackSite))
            {
                warn($"{at}.products.facts.fallbackSite",
                    $"{facts.FallbackSite}'s keys are no longer lent for codes {facts.Site ?? "this store"} does not list, since the same code can be another product there; " +
                    $"give {facts.Site ?? "this store"} a row of its own for each, and remove this setting. The preflight's --propose-keys {facts.FallbackSite} lists {facts.FallbackSite}'s rows for them, to check");
            }
        }

        OfflineSpec offline = station.Products.Offline;
        if (offline.CheckMinutes is < 1 or > OfflineSpec.MostCheckMinutes || double.IsNaN(offline.CheckMinutes))
        {
            error($"{at}.products.offline.checkMinutes", "must be from 1 to 1440 minutes");
        }

        if (offline.WarnAfterHours is <= 0 or > OfflineSpec.MostDays * 24)
        {
            error($"{at}.products.offline.warnAfterHours", $"must be more than 0, and {OfflineSpec.MostDays * 24:0} at most, or null to never warn");
        }

        if (offline.RefuseAfterDays is <= 0 or > OfflineSpec.MostDays)
        {
            error($"{at}.products.offline.refuseAfterDays", $"must be more than 0, and {OfflineSpec.MostDays:0} at most, or null to never hold labels");
        }

        if (offline is { WarnAfterHours: { } warnHours, RefuseAfterDays: { } refuseDays } && warnHours > refuseDays * 24)
        {
            warn($"{at}.products.offline", "the warning comes after labels are already held");
        }

        if (station.PrintLog is { } log && Path.GetDirectoryName(config.ResolveRuntimePath(log)) is { } logDir && !Directory.Exists(logDir))
        {
            warn($"{at}.printLog", $"\"{logDir}\" does not exist yet; it will be created on the first print");
        }

        if (station.Orders is { } orders)
        {
            ValidateOrders(config, station, orders, $"{at}.orders", error, warn);
        }

        // Said only of a list there is: one not chosen yet is the setup's question, and a
        // column headed with the field's own name is used when none is named. A database is
        // not queried for this (StationSetup.HasColumn); its load reports a column it lacks.
        if (station.Products.HasList)
        {
            foreach (string required in new[] { "itemNumber", "name" })
            {
                if (!StationSetup.HasColumn(config, station.Products, required))
                {
                    warn($"{at}.products.columns", $"no column is mapped to \"{required}\", and the list has none headed \"{required}\"");
                }
            }
        }
    }

    /// <summary>
    /// A database list's settings. Errors for what cannot work anywhere -- no connection, a
    /// password in it, a query that is not one SELECT -- and a warning for a driver or data
    /// source this computer lacks, since the computer checking may not be the station.
    /// </summary>
    private static void ValidateOdbc(OdbcSpec? odbc, string at, Action<string, string> error, Action<string, string> warn)
    {
        if (odbc is null)
        {
            error(at, "a database list needs its connection and query here");
            return;
        }

        if (Data.OdbcChecks.Connection(odbc.Connection) is { } connection)
        {
            error($"{at}.connection", connection);
        }
        else if (Data.OdbcChecks.Missing(odbc.Connection) is { } missing)
        {
            warn($"{at}.connection", $"{missing}; the station prints from its offline copy of the list if it has one");
        }

        if (Data.OdbcChecks.Query(odbc.Query) is { } query)
        {
            error($"{at}.query", query);
        }

        if (odbc.TimeoutSeconds is < 1 or > 600)
        {
            error($"{at}.timeoutSeconds", "must be from 1 to 600 seconds");
        }
    }

    /// <summary>Check a printer profile on its own -- for the settings screen, before it is saved.</summary>
    public static IReadOnlyList<ConfigIssue> ValidatePrinter(PrinterProfile printer)
    {
        var issues = new List<ConfigIssue>();
        ValidatePrinter(
            printer,
            "printer",
            (w, m) => issues.Add(new ConfigIssue(IssueSeverity.Error, w, m)),
            (w, m) => issues.Add(new ConfigIssue(IssueSeverity.Warning, w, m)));
        return issues;
    }

    /// <summary>Each value must be a pattern a station can run (<see cref="SitePattern"/>), or loading the products would throw at the station.</summary>
    private static void ValidatePatterns(Dictionary<string, string> patterns, string at, Action<string, string> error)
    {
        foreach ((string column, string pattern) in patterns)
        {
            if (SitePattern.Problem(pattern) is { } problem)
            {
                error($"{at}[{column}]", problem);
            }
        }
    }

    /// <summary>
    /// A station whose facts are Larder's file (D84): it says which store it is at, and maps no
    /// column of a facts table, which the file has none of, nor an approval, since the file has
    /// only what somebody approved.
    /// </summary>
    private static void ValidateLarder(ProductSourceSpec products, FactsSpec facts, string at, Action<string, string> error, Action<string, string> warn)
    {
        if (string.IsNullOrWhiteSpace(facts.Site))
        {
            error($"{at}.facts.site", "does not say which store this station is at, by the id in the file's own site; Larder's file is for one store, and the same item number can be another product at another");
        }

        foreach ((string setting, Dictionary<string, string> columns) in new[] { ("columns", products.Columns), ("itemValuesColumns", products.ItemValuesColumns) })
        {
            if (!string.IsNullOrWhiteSpace(columns.GetValueOrDefault(ProductApprovals.Field)))
            {
                error($"{at}.{setting}[{ProductApprovals.Field}]", "asks which rows are approved, and Larder's file has only what was approved there: take it out");
            }
        }

        foreach ((string field, string from) in products.Columns)
        {
            if (from.Contains("facts.", StringComparison.OrdinalIgnoreCase))
            {
                error($"{at}.columns[{field}]", $"names a column of a facts table (\"{from}\"), and Larder's file has none: its words print by themselves, so take it out");
            }
            else if (Fields.LarderLabel.Gives.Contains(field, StringComparer.OrdinalIgnoreCase) && from.Length > 0)
            {
                warn($"{at}.columns[{field}]", "is not used at this station, whose labels say what Larder's file has");
            }
        }

        var unset = new FactsSpec { Table = facts.Table };
        string[] unused =
        [
            .. new (string Name, bool IsSet)[]
            {
                ("sheet", !string.IsNullOrWhiteSpace(facts.Sheet)),
                ("keyColumn", facts.KeyColumn != unset.KeyColumn),
                ("statusColumn", facts.StatusColumn is not null && facts.StatusColumn != unset.StatusColumn),
                ("currentStatus", facts.CurrentStatus != unset.CurrentStatus),
                ("include", facts.Include.Count > 0),
                ("expect", facts.Expect.Count > 0),
                ("keys", !string.IsNullOrWhiteSpace(facts.Keys)),
                ("keysSheet", !string.IsNullOrWhiteSpace(facts.KeysSheet)),
                ("keysColumns", facts.KeysColumns.Count > 0),
                ("encoding", facts.Encoding != unset.Encoding),
                ("fallbackSite", !string.IsNullOrWhiteSpace(facts.FallbackSite)),
                ("productColumn", facts.ProductColumn is not null && facts.ProductColumn != unset.ProductColumn),
            }.Where(s => s.IsSet).Select(s => s.Name),
        ];
        if (unused.Length > 0)
        {
            warn($"{at}.facts", $"{string.Join(", ", unused)} {(unused.Length == 1 ? "is" : "are")} for a table, and not used with Larder's file");
        }
    }

    /// <summary>A station that asks for approval must say what approved is, and not be thought to ask when it does not (D81).</summary>
    private static void ValidateApproval(ProductSourceSpec products, string at, Action<string, string> error, Action<string, string> warn)
    {
        foreach ((string setting, Dictionary<string, string> columns) in new[] { ("columns", products.Columns), ("itemValuesColumns", products.ItemValuesColumns) })
        {
            if (columns.TryGetValue(ProductApprovals.Field, out string? column) && column.Replace("|", string.Empty, StringComparison.Ordinal).Trim().Length == 0)
            {
                error($"{at}.{setting}[{ProductApprovals.Field}]", "names no column, so nothing would be asked; name the one that says which rows are approved, or take it out");
            }
        }

        if (string.IsNullOrWhiteSpace(products.Approved))
        {
            error($"{at}.approved", "is blank; say what a row's approval says when it is approved, such as \"approved\", or \".+\" for anything written");
        }
        else if ((SitePattern.Problem(products.Approved) ?? SitePattern.Problem(ProductApprovals.Whole(products.Approved))) is { } problem)
        {
            error($"{at}.approved", problem);
        }

        if (!ProductApprovals.AreAsked(products))
        {
            string nothing = $"does nothing until the \"{ProductApprovals.Field}\" field is mapped to the column that says which rows are approved";
            if (products.Approved != new ProductSourceSpec().Approved)
            {
                warn($"{at}.approved", nothing);
            }

            if (products.Columns.ContainsKey(ProductApprovals.NoteField) || products.ItemValuesColumns.ContainsKey(ProductApprovals.NoteField))
            {
                warn($"{at}.columns[{ProductApprovals.NoteField}]", nothing);
            }
        }
    }

    private static void ValidatePrinter(PrinterProfile p, string at, Action<string, string> error, Action<string, string> warn)
    {
        bool needsQueue = p.Output is PrinterOutput.Spooler or PrinterOutput.Driver;
        if (needsQueue && string.IsNullOrWhiteSpace(p.Queue))
        {
            error($"{at}.queue", $"output \"{p.Output}\" needs the Windows print queue name");
        }

        if (p.Output is PrinterOutput.File or PrinterOutput.Tcp && p.Language == PrinterLanguage.Auto)
        {
            error($"{at}.language", $"output \"{p.Output}\" cannot detect the printer's language; set it (sbpl, zpl, ...)");
        }

        if (p.Output == PrinterOutput.Tcp && string.IsNullOrWhiteSpace(p.Host))
        {
            error($"{at}.host", "output \"tcp\" needs the printer's host name or address");
        }

        if (p.Port is < 1 or > 65535)
        {
            error($"{at}.port", $"{p.Port} is not a port number");
        }

        if (p.Language != PrinterLanguage.Auto && !Printing.LabelEncoders.TryGet(p.Language, out _))
        {
            error($"{at}.language", $"{p.Language.Name()} is not implemented yet; use output \"driver\" to print through the Windows driver");
        }

        if (p.Darkness is null && p.Speed is null)
        {
            return;
        }

        if (p.Language == PrinterLanguage.Auto || !Printing.LabelEncoders.TryGet(p.Language, out Printing.ILabelEncoder? encoder))
        {
            warn(at, "darkness and speed are only sent in a printer language; set the language so their ranges can be checked");
            return;
        }

        if (p.Darkness is { } d && encoder!.DarknessRange is { } dr && (d < dr.Min || d > dr.Max))
        {
            error($"{at}.darkness", $"{d} is outside {encoder.Language.Name()}'s {dr.Min} to {dr.Max}; the printer would reject it");
        }

        if (p.Speed is { } s && encoder!.SpeedRange is { } sr && (s < sr.Min || s > sr.Max))
        {
            error($"{at}.speed", $"{s} is outside {encoder.Language.Name()}'s {sr.Min} to {sr.Max}; the printer would reject it");
        }

        warn(at, "darkness and speed may be stored by the printer: sending them in every job changes its saved settings");
    }

    private static void ValidateTemplate(
        LabelConfig config,
        TemplateSpec template,
        Action<string, string> error,
        Action<string, string> warn)
    {
        string at = $"templates[{template.Id}]";
        WarnOfUnknown(template, at, warn);

        if (template.Stock.IsMissing)
        {
            error($"{at}.stock", $"no stock has id \"{template.StockId}\"");
            return;
        }

        if (template.PreviewBackground is { } bg && ImageFile.Problem(config.ResolvePath(bg)) is { } bgProblem)
        {
            warn($"{at}.previewBackground", $"{bgProblem}; the preview will show plain stock");
        }

        foreach (var dup in template.Zones.GroupBy(z => z.Id, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
        {
            error($"{at}.zones[{dup.Key}]", "zone id is used more than once");
        }

        // A package's front sets the net quantity's letters and nothing else, so one that no
        // element reads would be taken for a check that is not made.
        if (template.PackageFront is not null && !Fields.LetterMinimum.ReadsFront(template))
        {
            warn($"{at}.packageFront", "the package's front sets how tall a net quantity's letters are, and no regulated element of this design prints one, so it does nothing");
        }

        // So do the sizes a Nutrition Facts panel's layout rests on, in a design that has none (D85).
        if (!Nutrition.PanelPackage.IsRead(template))
        {
            foreach ((string name, object? given) in new[] { ("packageSurface", (object?)template.PackageSurface), ("panelSpace", template.PanelSpace) })
            {
                if (given is not null)
                {
                    warn($"{at}.{name}", "this says which layouts the package's Nutrition Facts panel may have, and this design has none, so it does nothing");
                }
            }
        }

        // The net quantity's form is the design's: an option Gumption does not know is an
        // error; a token that does not say its letters is refused at print, so say so now.
        IEnumerable<(string Where, string? Text)> texts = template.WeightFormats
            .Select(kv => ($"{at}.weightFormats[{kv.Key}]", (string?)kv.Value))
            .Concat(template.Zones.Select(z => ($"{at}.zones[{z.Id}].text", z.Text)));
        foreach ((string where, string? text) in texts)
        {
            foreach ((string token, Fields.NetQuantityForm? form, string? problem) in Fields.NetQuantity.Tokens(text))
            {
                if (form is null)
                {
                    error(where, problem!);
                }
                else if (form.Letters is null)
                {
                    warn(where, $"{token} does not say its letters, so every statement it prints is refused; a token says {Fields.NetQuantityForm.Options}");
                }
            }
        }

        // A weight format that holds {weight} would write itself without end, and a number
        // format that writes no number refuses its zone wherever the field holds a number.
        foreach ((string uom, string format) in template.WeightFormats)
        {
            if (Fields.FieldFormatter.Placeholders(format).Any(p => p.Name.Equals("weight", StringComparison.OrdinalIgnoreCase)))
            {
                error($"{at}.weightFormats[{uom}]", "a weight format cannot hold {weight}: it would write itself without end");
            }

            if (Fields.FieldFormatter.Placeholders(format).Any(p => Fields.CounterQuestions.IsAsk(p.Name)))
            {
                error($"{at}.weightFormats[{uom}]", "a weight format cannot hold {ask:...}: ask in an element's own text");
            }
        }

        foreach ((string where, string? text) in texts.Concat(template.Zones.Select(z => ($"{at}.zones[{z.Id}].when", z.When))))
        {
            foreach ((string name, string? format) in Fields.FieldFormatter.Placeholders(text ?? string.Empty))
            {
                if (Fields.CounterQuestions.IsAsk(name) && Fields.CounterQuestions.Parse(format) is null)
                {
                    error(where, "{ask} does not say what to ask staff for; write it after a colon, such as {ask:Lot code}, or {ask:Lot code (optional)} for one that may be left empty");
                }

                if (name.Equals(Fields.BarcodePrice.Field, StringComparison.OrdinalIgnoreCase) && Fields.BarcodePrice.FormatProblem(format) is { } unsaid)
                {
                    error(where, unsaid);
                }

                if (name.Equals(Fields.StatementPlace.One, StringComparison.OrdinalIgnoreCase) && Fields.StatementPlace.Problem(format) is { } which)
                {
                    error(where, which);
                }

                if (name.Equals(Fields.LabelNumbers.NumberField, StringComparison.OrdinalIgnoreCase) && text!.Contains($"(21){{{name}", StringComparison.Ordinal))
                {
                    warn(where, $"(21) is a serial number, which GS1 says is never on two of the same item; {{{name}}} starts again at 1 with every print");
                }

                if (name.Equals(Fields.Gs1Barcode.Field, StringComparison.OrdinalIgnoreCase) && Fields.Gs1Barcode.FormatProblem(format) is { } noField)
                {
                    error(where, noField);
                }

                if (format is not null && IsNumberPlaceholder(name) && Fields.FieldFormatter.FormatProblem(format) is { } problem)
                {
                    warn(where, $"{{{name}:{format}}}: {problem}; a label whose {name} is a number is refused");
                }
            }
        }

        foreach (ZoneSpec zone in template.Zones)
        {
            ValidateZone(config, template, zone, $"{at}.zones[{zone.Id}]", error, warn);
        }
    }

    /// <summary>A placeholder whose format is a number format: a product field, not a date, the net quantity, a barcode's price, digits or text, a statement, a station value or the weight.</summary>
    private static bool IsNumberPlaceholder(string name) =>
        !name.StartsWith("station.", StringComparison.OrdinalIgnoreCase) &&
        !name.Equals("packDate", StringComparison.OrdinalIgnoreCase) &&
        !name.Equals("bestBy", StringComparison.OrdinalIgnoreCase) &&
        !name.Equals("weight", StringComparison.OrdinalIgnoreCase) &&
        !Fields.CounterQuestions.IsAsk(name) &&
        !name.Equals(Fields.BarcodePrice.Field, StringComparison.OrdinalIgnoreCase) &&
        !name.Equals(Fields.BarcodePrice.DigitsField, StringComparison.OrdinalIgnoreCase) &&
        !name.Equals(Fields.Gs1Barcode.Field, StringComparison.OrdinalIgnoreCase) &&
        !name.Equals(Fields.StatementPlace.One, StringComparison.OrdinalIgnoreCase) &&
        !name.Equals(Fields.NetQuantity.Field, StringComparison.OrdinalIgnoreCase);

    private static void ValidateZone(
        LabelConfig config,
        TemplateSpec template,
        ZoneSpec zone,
        string at,
        Action<string, string> error,
        Action<string, string> warn)
    {
        if (zone.Width <= Length.Zero || zone.Height <= Length.Zero)
        {
            error(at, "width and height must both be positive");
        }

        // A small tolerance: geometry written in DIU and stock written in inches can
        // disagree in the last decimal without meaning anything.
        var tolerance = Length.FromInches(0.0005);
        if (zone.X < Length.Zero || zone.Y < Length.Zero ||
            zone.X + zone.Width > template.Stock.Width + tolerance ||
            zone.Y + zone.Height > template.Stock.Height + tolerance)
        {
            error(at, $"zone extends past the {template.Stock.Width} x {template.Stock.Height} stock");
        }

        if (zone.Type is ZoneType.Text or ZoneType.Barcode)
        {
            if (zone.Rotate is not (0 or 90 or 270))
            {
                error($"{at}.rotate", $"{zone.Rotate} is not supported; use 0, 90 or 270");
            }
        }
        else if (zone.Rotate != 0)
        {
            warn($"{at}.rotate", "only text and barcodes turn, so this is ignored and the element prints upright");
        }

        switch (zone.Type)
        {
            case ZoneType.Text:
                ValidateTextZone(zone, config.SiteFonts, at, error, warn);
                break;

            case ZoneType.Image:
                if (string.IsNullOrWhiteSpace(zone.Image))
                {
                    error($"{at}.image", "an image zone needs an image path");
                }
                else if (ImageFile.Problem(config.ResolvePath(zone.Image)) is { } message)
                {
                    if (zone.ImageRequired)
                    {
                        error($"{at}.image", message);
                    }
                    else
                    {
                        warn($"{at}.image", message + "; the zone will print blank");
                    }
                }

                break;

            case ZoneType.Barcode:
                if (string.IsNullOrWhiteSpace(zone.Text))
                {
                    error($"{at}.text", "a barcode zone needs the data to encode, e.g. \"{upc}\"");
                }
                else if (Fields.Gs1Barcode.Is(zone) && Fields.Gs1Barcode.Problem(zone.Text) is { } notGs1)
                {
                    error($"{at}.text", notGs1);
                }

                if (zone.NarrowBar is null || zone.NarrowBar <= Length.Zero)
                {
                    error($"{at}.narrowBar", "a barcode zone needs a narrow bar (or module) width, e.g. \"0.01in\"");
                }

                if (zone.Symbology == BarcodeSymbology.Code39 && zone.WideRatio is < 2.0 or > 3.0)
                {
                    error($"{at}.wideRatio", $"{zone.WideRatio} is outside Code 39's 2.0-3.0");
                }

                if (zone.QuietZone is < 0)
                {
                    error($"{at}.quietZone", "a quiet zone cannot be negative");
                }

                break;

            case ZoneType.Box:
                if (zone.Stroke is { } stroke && stroke <= Length.Zero)
                {
                    error($"{at}.stroke", "an outline needs a positive thickness; leave stroke out to fill the box");
                }

                break;

            case ZoneType.NutritionFacts:
                ValidatePanelZone(zone, config.SiteFonts, at, error, warn);
                break;
        }
    }

    /// <summary>
    /// A Nutrition Facts element (D22): the field its panel comes from, the graphics it is drawn
    /// with, and a face and its bold, each held to what a regulated zone's face is held to.
    /// </summary>
    private static void ValidatePanelZone(ZoneSpec zone, SiteFonts fonts, string at, Action<string, string> error, Action<string, string> warn)
    {
        if (string.IsNullOrWhiteSpace(zone.Panel))
        {
            error($"{at}.panel", "a Nutrition Facts element needs the product field holding its panel, e.g. \"facts.panel\"");
        }

        if (zone.PanelGraphics is null)
        {
            warn($"{at}.panelGraphics",
                "the element names no graphics for the panel's bars, hairlines and box, whose thickness the law leaves to the design, " +
                $"so a label with it is refused: name \"{PanelGraphicsNames.AppendixB}\", the ones Appendix B to Part 101 recommends");
        }
        else if (!PanelGraphicsNames.All.Contains(zone.PanelGraphics, StringComparer.Ordinal))
        {
            error($"{at}.panelGraphics", $"\"{zone.PanelGraphics}\" is not graphics Gumption draws a panel with; use {string.Join(" or ", PanelGraphicsNames.All.Select(n => $"\"{n}\""))}");
        }

        foreach ((string name, string path, FaceConfig? config) in new[] { ("face", $"{at}.face", zone.Face), ("bold face", $"{at}.boldFace", zone.BoldFace) })
        {
            if (config is null)
            {
                error(path, $"a Nutrition Facts element needs a {name}: 21 CFR 101.9(d)(1)(iv) prints its headings and main nutrients bold");
                continue;
            }

            ResolvedFace? face = FaceResolver.Resolve(config, fonts, out string? problem);
            if (face is null)
            {
                error(path, problem ?? "face could not be built");
            }
            else
            {
                ValidateRegulatedFace(config, face, path, error, warn);
            }
        }

        if (zone.Face is { } regular && zone.BoldFace is { } bold &&
            !string.Equals(regular.Family.Trim(), bold.Family.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            warn($"{at}.boldFace",
                $"the bold face is {bold.Family}, another family than the face's {regular.Family}; 21 CFR 101.9(d)(1)(ii)(A) asks for " +
                "a single type style in the panel, so the bold should be the same type in its bold");
        }
    }

    private static void ValidateTextZone(
        ZoneSpec zone,
        SiteFonts fonts,
        string at,
        Action<string, string> error,
        Action<string, string> warn)
    {
        if (zone.Text is null)
        {
            error($"{at}.text", "a text zone needs text");
        }
        else if (Fields.BoldRuns.Problem(zone.Text) is { } runs)
        {
            error($"{at}.text", runs);
        }

        if (zone.Face is null)
        {
            error($"{at}.face", "a text zone needs a face");
            return;
        }

        ValidateBoldFace(zone, fonts, at, error, warn);

        if (zone.Size is not null && (zone.MinSize is not null || zone.MaxSize is not null))
        {
            error(at, "give either size, or minSize/maxSize for auto-fit -- not both");
        }

        if (zone.Rotate is 90 or 270 && zone.Regulated)
        {
            error($"{at}.rotate", "rotation is supported on unregulated zones only; the regulated fitter works on upright text");
        }

        if (zone.MinSize is { } min && zone.MaxSize is { } max && min > max)
        {
            error(at, $"minSize {min.ToPoints()} is larger than maxSize {max.ToPoints()}");
        }

        ResolvedFace? face = FaceResolver.Resolve(zone.Face, fonts, out string? faceError);
        if (face is null)
        {
            error($"{at}.face", faceError ?? "face could not be built");
            return;
        }

        if (zone.Regulated)
        {
            ValidateRegulated(zone, face, at, error, warn);
            return;
        }

        if (zone.Size is null && zone.MinSize is null)
        {
            error(at, "an unregulated text zone needs a size, or a minSize for auto-fit");
        }

        if (zone.MinLetterHeight is not null || zone.MinLetterHeightField is not null)
        {
            warn(at, "minLetterHeight applies only to regulated zones and is ignored here -- should this zone be regulated?");
        }

        ValidateUnregulatedFace(zone.Face, face, $"{at}.face", warn);
    }

    /// <summary>
    /// A bold face is named only where the text has a bold run, and is held to what the zone's
    /// face is held to (D21). While a run has none, the configuration warns and a label that
    /// prints the run is refused, as with any choice that is the design's.
    /// </summary>
    private static void ValidateBoldFace(ZoneSpec zone, SiteFonts fonts, string at, Action<string, string> error, Action<string, string> warn)
    {
        string path = $"{at}.boldFace";
        bool runs = Fields.BoldRuns.Uses(zone.Text);
        if (zone.BoldFace is null)
        {
            if (runs)
            {
                warn(path, $"the text has a bold run, {Fields.BoldRuns.OpenTag}...{Fields.BoldRuns.CloseTag}, and no face to print it in, " +
                    "so a label that prints it is refused: give boldFace as face is given, usually the same family at weight Bold, with its file");
            }

            return;
        }

        // Larder says which words of a statement are bold, so its fields may need one with no run here (D84).
        if (!runs && !Fields.StatementPlace.MayBeBold(zone.Text))
        {
            warn(path, $"the text has no bold run, {Fields.BoldRuns.OpenTag}...{Fields.BoldRuns.CloseTag}, so boldFace is not used");
            return;
        }

        ResolvedFace? bold = FaceResolver.Resolve(zone.BoldFace, fonts, out string? problem);
        if (bold is null)
        {
            error(path, problem ?? "face could not be built");
        }
        else if (zone.Regulated)
        {
            ValidateRegulatedFace(zone.BoldFace, bold, path, error, warn);
        }
        else
        {
            ValidateUnregulatedFace(zone.BoldFace, bold, path, warn);
        }
    }

    private static void ValidateUnregulatedFace(FaceConfig config, ResolvedFace face, string path, Action<string, string> warn)
    {
        if (!face.Installed)
        {
            warn(path, $"{face.Note}; WPF will substitute a face, and the label will not look as designed");
        }
        else if (face.UsedFallback)
        {
            warn(path, face.Note!);
        }
        else
        {
            if (face.Mismatch is { } mismatch)
            {
                warn(path, $"{mismatch}; the label will not look as designed");
            }

            WarnIfDifferent(config, face, path, warn);
        }
    }

    /// <summary>
    /// A Windows font that is not the file or version the design was made with is noted,
    /// never refused: the face is known by what it says it is, and measured as it is (D16).
    /// </summary>
    private static void WarnIfDifferent(FaceConfig config, ResolvedFace face, string path, Action<string, string> warn)
    {
        if (face.Metrics is not { } metrics || config.Source != FontSource.Windows)
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(config.ExpectFile) &&
            !string.Equals(metrics.FontFile, config.ExpectFile.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            warn($"{path}.expectFile",
                $"this computer's {config.Family} {config.Weight} is {metrics.FontPath}, not {config.ExpectFile.Trim()} as when the design was made; " +
                "it is the same face by what it says it is, and is measured as it is");
        }

        if (!string.IsNullOrWhiteSpace(config.ExpectVersion) &&
            !string.Equals(metrics.FontVersion, config.ExpectVersion.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            warn($"{path}.expectVersion",
                $"this computer's {config.Family} {config.Weight} is {metrics.FontVersion ?? "of no stated version"}, not {config.ExpectVersion.Trim()} as when the design was made; " +
                "it is measured as it is");
        }
    }

    private static void ValidateRegulated(ZoneSpec zone, ResolvedFace face, string at, Action<string, string> error, Action<string, string> warn)
    {
        if (!ValidateRegulatedFace(zone.Face!, face, $"{at}.face", error, warn))
        {
            return;
        }

        FaceMetrics metrics = face.Metrics!;

        if (zone.Size is not null)
        {
            error($"{at}.size", "a regulated zone is fitted from the legal floor up and takes no fixed size; use maxSize to cap it");
        }

        if (zone.MinLetterHeight is { } minHeight &&
            minHeight.ToPoints().Value < ComplianceRule.MinimumLetterHeight.Value - 1e-9)
        {
            error($"{at}.minLetterHeight",
                $"{minHeight} is below 21 CFR 101.2(c)'s 1/16\" (0.0625in); a regulated zone cannot go lower");
        }

        if (zone.MinSize is not null)
        {
            Points floor = ComplianceRule.MinimumPointSize(metrics, LetterCase.Mixed);
            error($"{at}.minSize",
                $"a regulated zone takes no minSize: the floor is computed from the face " +
                $"({floor} for mixed case in this face) and cannot be configured lower");
        }
    }

    /// <summary>A face of a regulated zone: measurable, the face named, and within the aspect rule. False when it cannot be measured.</summary>
    private static bool ValidateRegulatedFace(FaceConfig config, ResolvedFace face, string path, Action<string, string> error, Action<string, string> warn)
    {
        if (config.Fallback is not null)
        {
            error($"{path}.fallback",
                "a regulated zone cannot have a fallback face: a different face has different metrics, " +
                "so a different legal floor. Install the face, or configure the replacement explicitly.");
        }

        if (face.UsedFallback || !face.Measurable)
        {
            error(path, $"{face.Unmeasurable ?? face.Note ?? "face is not installed"} -- regulated text cannot be measured, so it cannot be printed");
            return false;
        }

        if (face.Mismatch is { } mismatch)
        {
            error(path, $"{mismatch} -- regulated text prints only in the face named, as it was designed");
        }

        WarnIfDifferent(config, face, path, warn);

        FaceMetrics metrics = face.Metrics!;
        if (!ComplianceRule.SatisfiesAspectRule(metrics))
        {
            error(path,
                $"height-to-width ratio {metrics.HeightToWidthRatio:0.00} is over FDA's 3.0 cap; " +
                "no size makes regulated text in this face compliant");
        }

        return true;
    }
}
