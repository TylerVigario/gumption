using System.ComponentModel;
using System.Globalization;
using System.Net.Sockets;
using System.Printing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Documents.Serialization;
using System.Windows.Media;
using System.Windows.Xps;
using Gumption.Configuration;
using Gumption.Rendering;

namespace Gumption.Printing;

public sealed record PrintOutcome(bool Ok, string Message, string? Artifact = null);

/// <summary>Where a rendered label goes.</summary>
public interface ILabelSink
{
    /// <summary>Shown on screen so nobody mistakes a test station for a live one.</summary>
    string Description { get; }

    /// <summary>True when a print reaches a printer; false for files and for a route that cannot print.</summary>
    bool IsLive { get; }

    PrintOutcome Print(LabelRender label, int quantity);

    /// <summary>
    /// Prints <paramref name="count"/> labels that differ, one of each (D41). They are drawn as
    /// they are sent, since a station has not the memory for hundreds at once.
    /// </summary>
    PrintOutcome Print(IEnumerable<LabelRender> labels, int count)
    {
        int sent = 0;
        PrintOutcome last = new(false, "there is nothing to print");
        foreach (LabelRender label in labels)
        {
            PrintOutcome outcome = Print(label, 1);
            if (!outcome.Ok)
            {
                return outcome with { Message = LabelSinks.After(sent, count, outcome.Message) };
            }

            last = outcome;
            sent++;
        }

        return sent > 1 ? last with { Message = $"{sent} labels, each with its own number" } : last;
    }
}

/// <summary>A station's resolved route to its printer, and anything worth knowing about it.</summary>
public sealed record PrintRoute(ILabelSink Sink, PrinterLanguage? Language, IReadOnlyList<string> Warnings);

public static class LabelSinks
{
    /// <summary>
    /// Work out how this station prints: which output, which language, which printer --
    /// using the printers actually installed on this machine.
    /// </summary>
    public static PrintRoute Resolve(LabelConfig config, StationProfile station, IPrinterCatalog? catalog = null)
    {
        catalog ??= new PrinterCatalog();
        PrinterProfile p = station.Printer;
        string folder = config.ResolveRuntimePath(p.OutputFolder ?? "output");
        var warnings = new List<string>();

        PrinterOutput output = p.Output;
        InstalledPrinter? installed = p.Queue is { } q ? catalog.Find(q) : null;

        if (output == PrinterOutput.Auto)
        {
            if (installed is null)
            {
                string why = p.Queue is null
                    ? "no printer is configured; "
                    : $"\"{p.Queue}\" is not installed on this machine; ";
                return new PrintRoute(new PngSink(folder, why), null, warnings);
            }

            output = PrinterOutput.Spooler;
        }

        if (installed?.Dpi is { } stated && stated != p.Dpi)
        {
            warnings.Add($"\"{installed.Name}\" says {stated} dpi but the station is configured for {p.Dpi}: labels would print the wrong size.");
        }

        switch (output)
        {
            case PrinterOutput.Png:
                return new PrintRoute(new PngSink(folder, null), null, warnings);

            case PrinterOutput.File:
            case PrinterOutput.Tcp:
            {
                if (p.Language == PrinterLanguage.Auto)
                {
                    return Unavailable($"output \"{output}\" needs the printer's language set; it cannot be detected without a driver", warnings);
                }

                if (!LabelEncoders.TryGet(p.Language, out ILabelEncoder? encoder))
                {
                    return Unavailable($"{p.Language.Name()} is not implemented yet", warnings);
                }

                if (output == PrinterOutput.File)
                {
                    return new PrintRoute(new FileSink(folder, encoder!), p.Language, warnings);
                }

                return string.IsNullOrWhiteSpace(p.Host)
                    ? Unavailable("output \"tcp\" needs the printer's host", warnings)
                    : new PrintRoute(new TcpSink(p.Host, p.Port, encoder!), p.Language, warnings);
            }

            case PrinterOutput.Driver:
                return installed is null
                    ? Unavailable($"\"{p.Queue}\" is not installed on this machine", warnings)
                    : new PrintRoute(new DriverSink(installed.Name), null, warnings);

            case PrinterOutput.Spooler:
            {
                if (installed is null)
                {
                    return Unavailable($"\"{p.Queue}\" is not installed on this machine", warnings);
                }

                PrinterLanguage? language = p.Language != PrinterLanguage.Auto ? p.Language : installed.Language;
                if (language is { } l && LabelEncoders.TryGet(l, out ILabelEncoder? encoder))
                {
                    return new PrintRoute(new SpoolerSink(installed.Name, encoder!), l, warnings);
                }

                // A printer whose language is unknown, or not implemented, still prints:
                // through its own Windows driver.
                warnings.Add(language is null
                    ? $"the language of \"{installed.Name}\" (driver \"{installed.Driver}\") is not recognised; printing through its Windows driver"
                    : $"{language.Value.Name()} is not implemented yet; printing through the Windows driver of \"{installed.Name}\"");
                return new PrintRoute(new DriverSink(installed.Name), null, warnings);
            }

            default:
                return Unavailable($"unknown output {output}", warnings);
        }
    }

    public static ILabelSink For(LabelConfig config, StationProfile station) => Resolve(config, station).Sink;

    private static PrintRoute Unavailable(string why, List<string> warnings) =>
        new(new UnavailableSink(why), null, warnings);

    /// <summary>The image exactly as it would go to the head: rotated as the station is configured.</summary>
    public static MonoBitmap AsSent(LabelRender label) =>
        label.Station.Printer.RotationFor(label.Template.Stock.Id) == 180 ? label.Bitmap!.Rotate180() : label.Bitmap!;

    public static byte[] Job(LabelRender label, int quantity, ILabelEncoder encoder) =>
        encoder.Encode(
            AsSent(label),
            quantity,
            label.Station.Printer,
            label.Template.Stock.Width.ToDots(label.Dpi),
            label.Template.Stock.Height.ToDots(label.Dpi));

    internal static string FileStem(LabelRender label, int quantity) =>
        string.Create(CultureInfo.InvariantCulture, $"{DateTime.Now:yyyyMMdd-HHmmss-fff}-{Safe(label.Product.Code)}-{(label.Number is { } n ? $"{n.Number}of{n.Count}" : $"x{quantity}")}");

    /// <summary>Why a print of labels that differ stopped, and what may have come out: the printer may hold some it was sent.</summary>
    internal static string After(int sent, int count, string why) =>
        sent == 0 ? why : $"{why}. {sent} of {count} had been sent: see which came out, and print the rest by {Fields.LabelNumbers.Question.Label}";

    private static string Safe(string s) =>
        string.Concat(s.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
}

/// <summary>The stand-in for a desktop with no printer: a PNG of exactly what would print.</summary>
public sealed class PngSink(string folder, string? reason) : ILabelSink
{
    public string Description => $"TEST: {reason}writing PNGs to {folder}";

    public bool IsLive => false;

    public PrintOutcome Print(LabelRender label, int quantity)
    {
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, LabelSinks.FileStem(label, quantity) + ".png");
        LabelSinks.AsSent(label).SavePng(path, label.Dpi);
        return new PrintOutcome(true, $"wrote {Path.GetFileName(path)}", path);
    }
}

/// <summary>The job in the printer's language, and a PNG, side by side -- for checking an encoder without a printer.</summary>
public sealed class FileSink(string folder, ILabelEncoder encoder) : ILabelSink
{
    public string Description => $"TEST: writing {encoder.Language.Name()} jobs to {folder}";

    public bool IsLive => false;

    public PrintOutcome Print(LabelRender label, int quantity)
    {
        Directory.CreateDirectory(folder);
        string stem = Path.Combine(folder, LabelSinks.FileStem(label, quantity));
        byte[] job = LabelSinks.Job(label, quantity, encoder);
        File.WriteAllBytes(stem + encoder.FileExtension, job);
        LabelSinks.AsSent(label).SavePng(stem + ".png", label.Dpi);
        return new PrintOutcome(true, $"wrote {Path.GetFileName(stem)}{encoder.FileExtension} ({job.Length:N0} bytes)", stem + encoder.FileExtension);
    }
}

/// <summary>
/// Raw bytes in the printer's language to a Windows print queue through winspool -- the
/// standard route for label printers (<c>OpenPrinter</c>/<c>WritePrinter</c>). The
/// driver rasterises nothing; the queue only carries the job to the port.
/// </summary>
public sealed class SpoolerSink(string queue, ILabelEncoder encoder) : ILabelSink
{
    public string Description => $"Printing to \"{queue}\" ({encoder.Language.Name()})";

    public bool IsLive => true;

    public PrintOutcome Print(LabelRender label, int quantity) =>
        Send([LabelSinks.Job(label, quantity, encoder)], $"Label {label.Product.Code} x{quantity}", quantity, each: quantity);

    /// <summary>One job in the queue, so that no other print comes between them.</summary>
    public PrintOutcome Print(IEnumerable<LabelRender> labels, int count) =>
        Send(labels.Select(l => LabelSinks.Job(l, 1, encoder)), $"Labels x{count}", count, each: 1);

    private PrintOutcome Send(IEnumerable<byte[]> jobs, string name, int count, int each)
    {
        int sent = 0;
        try
        {
            RawPrinter.Send(queue, name, jobs, () => sent += each);
            return new PrintOutcome(true, $"sent {count} to {queue}");
        }
        catch (Win32Exception ex)
        {
            return new PrintOutcome(false, LabelSinks.After(sent, count, $"could not print to \"{queue}\": {ex.Message} (Win32 {ex.NativeErrorCode})"));
        }
    }
}

/// <summary>Raw bytes in the printer's language to a network printer's raw port, usually 9100.</summary>
public sealed class TcpSink(string host, int port, ILabelEncoder encoder) : ILabelSink
{
    public static TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(5);

    public string Description => $"Printing to {host}:{port} ({encoder.Language.Name()})";

    public bool IsLive => true;

    public PrintOutcome Print(LabelRender label, int quantity) => Send([LabelSinks.Job(label, quantity, encoder)], quantity, each: quantity);

    /// <summary>Over one connection, so that no other computer's print comes between them.</summary>
    public PrintOutcome Print(IEnumerable<LabelRender> labels, int count) => Send(labels.Select(l => LabelSinks.Job(l, 1, encoder)), count, each: 1);

    private PrintOutcome Send(IEnumerable<byte[]> jobs, int count, int each)
    {
        int sent = 0;
        try
        {
            using var client = new TcpClient { SendTimeout = (int)Timeout.TotalMilliseconds };
            if (!client.ConnectAsync(host, port).Wait(Timeout))
            {
                return new PrintOutcome(false, $"could not reach {host}:{port} within {Timeout.TotalSeconds:0} s");
            }

            using NetworkStream stream = client.GetStream();
            foreach (byte[] job in jobs)
            {
                stream.Write(job);
                sent += each;
            }

            stream.Flush();
            client.Client.Shutdown(SocketShutdown.Send);
            return new PrintOutcome(true, $"sent {count} to {host}:{port}");
        }
        catch (Exception ex) when (ex is SocketException or IOException or AggregateException)
        {
            return new PrintOutcome(false, LabelSinks.After(sent, count, $"could not print to {host}:{port}: {ex.GetBaseException().Message}"));
        }
    }
}

/// <summary>
/// Through the printer's own Windows driver: the label as a page the size of the stock.
/// Works for any printer with a driver, label printer or not; the driver owns
/// darkness, speed and media settings. The image is placed 1:1 and unsmoothed, so at
/// the driver's own resolution it prints dot for dot.
/// </summary>
public sealed class DriverSink(string queue) : ILabelSink
{
    public string Description => $"Printing to \"{queue}\" (Windows driver)";

    public bool IsLive => true;

    public PrintOutcome Print(LabelRender label, int quantity)
    {
        try
        {
            return Sta.Run(() =>
            {
                using var server = new LocalPrintServer();
                using PrintQueue printQueue = server.GetPrintQueue(queue);
                PrintTicket ticket = Ticket(printQueue, label, quantity, out bool copiesHonoured);
                printQueue.CurrentJobSettings.Description = $"Label {label.Product.Code} x{quantity}";
                XpsDocumentWriter writer = PrintQueue.CreateXpsDocumentWriter(printQueue);
                Write(writer, Page(label), ticket, copiesHonoured ? 1 : quantity);
                return new PrintOutcome(true, $"sent {quantity} to {queue}; {Accepted(ticket, label, copiesHonoured)}");
            });
        }
        catch (Exception ex) when (ex is PrintSystemException or PrintQueueException or InvalidOperationException or ArgumentException)
        {
            return new PrintOutcome(false, $"could not print to \"{queue}\": {ex.Message}");
        }
    }

    /// <summary>One document of a page each, so that no other print comes between them.</summary>
    public PrintOutcome Print(IEnumerable<LabelRender> labels, int count)
    {
        try
        {
            using IEnumerator<LabelRender> each = labels.GetEnumerator();
            if (!each.MoveNext())
            {
                return new PrintOutcome(false, "there is nothing to print");
            }

            LabelRender first = each.Current;
            return Sta.Run(() =>
            {
                using var server = new LocalPrintServer();
                using PrintQueue printQueue = server.GetPrintQueue(queue);
                PrintTicket ticket = Ticket(printQueue, first, 1, out _);
                printQueue.CurrentJobSettings.Description = $"Labels x{count}";
                Write(PrintQueue.CreateXpsDocumentWriter(printQueue), Pages(), ticket);
                return new PrintOutcome(true, $"sent {count} to {queue}; {Accepted(ticket, first, copiesHonoured: true)}");
            });

            IEnumerable<Visual> Pages()
            {
                do
                {
                    yield return Page(each.Current);
                }
                while (each.MoveNext());
            }
        }
        catch (Exception ex) when (ex is PrintSystemException or PrintQueueException or InvalidOperationException or ArgumentException)
        {
            return new PrintOutcome(false, $"could not print to \"{queue}\": {ex.Message}. See whether any came out before printing again");
        }
    }

    /// <summary>The label as a WPF visual the size of the stock, its image placed dot for dot.</summary>
    public static Visual Page(LabelRender label)
    {
        MonoBitmap image = LabelSinks.AsSent(label);
        double width = label.Template.Stock.Width.ToDiu().Value;
        double height = label.Template.Stock.Height.ToDiu().Value;

        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.NearestNeighbor);
        RenderOptions.SetEdgeMode(visual, EdgeMode.Aliased);
        using (DrawingContext dc = visual.RenderOpen())
        {
            dc.DrawImage(image.ToBitmapSource(label.Dpi, Colors.White), new Rect(0, 0, width, height));
        }

        return visual;
    }

    /// <summary>A ticket for one label: the stock as the page size, the quantity as copies where the driver allows.</summary>
    public static PrintTicket Ticket(PrintQueue queue, LabelRender label, int quantity, out bool copiesHonoured)
    {
        var wanted = new PrintTicket
        {
            PageMediaSize = new PageMediaSize(label.Template.Stock.Width.ToDiu().Value, label.Template.Stock.Height.ToDiu().Value),
            PageOrientation = PageOrientation.Portrait,
            CopyCount = quantity,
        };

        PrintTicket validated = queue.MergeAndValidatePrintTicket(queue.UserPrintTicket ?? queue.DefaultPrintTicket, wanted).ValidatedPrintTicket;
        copiesHonoured = validated.CopyCount == quantity;
        if (!copiesHonoured)
        {
            validated.CopyCount = 1;
        }

        return validated;
    }

    /// <summary>
    /// What the driver actually agreed to. A driver that has no paper the size of the
    /// stock substitutes its own -- the label then prints at full size on that page,
    /// from its top-left corner, which is right for a test and wrong for production.
    /// </summary>
    public static string Accepted(PrintTicket ticket, LabelRender label, bool copiesHonoured)
    {
        string page = ticket.PageMediaSize is { Width: { } w, Height: { } h }
            ? $"page {w / 96:0.###} x {h / 96:0.###} in"
            : "page size not reported";
        bool sameSize = ticket.PageMediaSize is { Width: { } pw, Height: { } ph } &&
                        Math.Abs(pw - label.Template.Stock.Width.ToDiu().Value) < 1 &&
                        Math.Abs(ph - label.Template.Stock.Height.ToDiu().Value) < 1;
        string resolution = ticket.PageResolution is { X: { } dx } ? $", driver at {dx} dpi" : string.Empty;
        return $"{page}{(sameSize ? " (the stock's size)" : " -- the driver substituted its own paper")}{resolution}" +
               (copiesHonoured ? string.Empty : ", copies sent as separate pages");
    }

    /// <summary>One page, or the same page repeated when the driver will not take a copy count.</summary>
    public static void Write(XpsDocumentWriter writer, Visual page, PrintTicket ticket, int pages)
    {
        if (pages == 1)
        {
            writer.Write(page, ticket);
            return;
        }

        Write(writer, Enumerable.Repeat(page, pages), ticket);
    }

    /// <summary>Each page in turn, as one document.</summary>
    public static void Write(XpsDocumentWriter writer, IEnumerable<Visual> pages, PrintTicket ticket)
    {
        SerializerWriterCollator collator = writer.CreateVisualsCollator(ticket, ticket);
        collator.BeginBatchWrite();
        foreach (Visual page in pages)
        {
            collator.Write(page, ticket);
        }

        collator.EndBatchWrite();
    }
}

/// <summary>A route that cannot print, and says why -- rather than failing at the moment of printing.</summary>
public sealed class UnavailableSink(string reason) : ILabelSink
{
    public string Description => $"CANNOT PRINT: {reason}";

    public bool IsLive => false;

    public PrintOutcome Print(LabelRender label, int quantity) => new(false, $"nothing was printed: {reason}");
}

internal static partial class RawPrinter
{
    /// <summary>Sends <paramref name="parts"/> as one document, calling <paramref name="sent"/> as each has gone.</summary>
    public static void Send(string queue, string documentName, IEnumerable<byte[]> parts, Action sent)
    {
        if (!OpenPrinter(queue, out nint printer, 0))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }

        try
        {
            var doc = new DocInfo1 { DocName = documentName, OutputFile = null, DataType = "RAW" };
            if (StartDocPrinter(printer, 1, ref doc) == 0)
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }

            try
            {
                if (!StartPagePrinter(printer))
                {
                    throw new Win32Exception(Marshal.GetLastPInvokeError());
                }

                foreach (byte[] data in parts)
                {
                    if (!WritePrinter(printer, data, data.Length, out int written) || written != data.Length)
                    {
                        throw new Win32Exception(Marshal.GetLastPInvokeError());
                    }

                    sent();
                }

                EndPagePrinter(printer);
            }
            finally
            {
                EndDocPrinter(printer);
            }
        }
        finally
        {
            ClosePrinter(printer);
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DocInfo1
    {
        [MarshalAs(UnmanagedType.LPWStr)]
        public string DocName;

        [MarshalAs(UnmanagedType.LPWStr)]
        public string? OutputFile;

        [MarshalAs(UnmanagedType.LPWStr)]
        public string DataType;
    }

    [DllImport("winspool.drv", EntryPoint = "OpenPrinterW", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenPrinter(string printerName, out nint printer, nint defaults);

    [DllImport("winspool.drv", EntryPoint = "StartDocPrinterW", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern int StartDocPrinter(nint printer, int level, ref DocInfo1 docInfo);

    [DllImport("winspool.drv", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool StartPagePrinter(nint printer);

    [DllImport("winspool.drv", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool WritePrinter(nint printer, byte[] bytes, int count, out int written);

    [DllImport("winspool.drv", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EndPagePrinter(nint printer);

    [DllImport("winspool.drv", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EndDocPrinter(nint printer);

    [DllImport("winspool.drv", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ClosePrinter(nint printer);
}

/// <summary>Labels printed at a station, as its print log has them.</summary>
/// <param name="Packed">The day they were dated; for a row from before the log said it, the day they printed, which was the only one they could have.</param>
/// <param name="Entered">What staff entered, as <see cref="Fields.CounterQuestions.Written"/> writes it.</param>
/// <param name="BestBy">The best-by date they carried; null when their design prints none, or the log is from before it said.</param>
/// <param name="Size">The product's size when they printed, and what else its list showed of it; empty when there was neither, or the log is from before it said.</param>
public sealed record PrintedLabel(DateTime Time, string Code, string Name, string Template, int Quantity, DateOnly Packed, string Entered, DateOnly? BestBy = null, string Size = "")
{
    /// <summary>What to call it: as <see cref="Data.Product.NameInFull"/> was then.</summary>
    public string NameInFull => Fields.ProductSize.After(Name, Size);
}

/// <summary>The last tag printed for a product (D29).</summary>
/// <param name="Price">Its price, as <see cref="Fields.ShelfTag.Price"/> writes it.</param>
/// <param name="Quantity">How many printed; 0 for one that was up already and was counted.</param>
public sealed record TagPrinted(DateTime Time, string Price, int Quantity);

/// <summary>Append-only CSV of prints.</summary>
/// <param name="path">The log file.</param>
/// <param name="site">
/// The published snapshot of the site the station prints from (D8), so a label can be
/// traced to the designs that made it; null when it prints from a site of its own.
/// </param>
public sealed class PrintLog(string path, string? site = null)
{
    private static readonly object Gate = new();

    private const string Header = "time,station,code,name,template,quantity,ok,message,site,packed,entered,bestby,price,size,recipe";

    /// <summary>The headers before the site, packed, entered, bestby, price, size and recipe columns. A log begun with one gets the columns added; its earlier rows leave them out.</summary>
    private static readonly string[] EarlierHeaders =
    [
        "time,station,code,name,template,quantity,ok,message",
        "time,station,code,name,template,quantity,ok,message,site",
        "time,station,code,name,template,quantity,ok,message,site,packed",
        "time,station,code,name,template,quantity,ok,message,site,packed,entered",
        "time,station,code,name,template,quantity,ok,message,site,packed,entered,bestby",
        "time,station,code,name,template,quantity,ok,message,site,packed,entered,bestby,price",
        "time,station,code,name,template,quantity,ok,message,site,packed,entered,bestby,price,size",
    ];

    /// <param name="entered">What to keep as entered, where it is not what the label was drawn with; null where it is.</param>
    public void Append(StationProfile station, LabelRender label, int quantity, PrintOutcome outcome, IReadOnlyDictionary<string, string>? entered = null) =>
        Write([Row(station, label.Product, label.Template, quantity, outcome, label.PackDate, entered ?? label.Answers)]);

    /// <summary>
    /// Keeps today's price as the one on each product's tag, for tags put up before the log kept
    /// it (D29): rows of no labels, so nothing counts them as printed.
    /// </summary>
    public void CountOnShelf(StationProfile station, TemplateSpec template, IEnumerable<Data.Product> products) =>
        Write([.. products.Select(p => Row(station, p, template, 0, new PrintOutcome(true, "counted as on the shelf"), DateTime.Today, null))]);

    private string Row(StationProfile station, Data.Product product, TemplateSpec template, int quantity, PrintOutcome outcome, DateTime packed, IReadOnlyDictionary<string, string>? answers) =>
        string.Join(',',
            Csv(DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture)),
            Csv(station.Id),
            Csv(product.Code),
            Csv(product.Name),
            Csv(template.Id),
            quantity.ToString(CultureInfo.InvariantCulture),
            outcome.Ok ? "true" : "false",
            Csv(outcome.Message),
            Csv(site ?? string.Empty),
            packed.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            Csv(Fields.CounterQuestions.Written(answers)),
            Fields.BestByDate.Printed(template, product, packed)?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            Csv(Fields.ShelfTag.PrintsPrice(template) ? Fields.ShelfTag.Price(product) : string.Empty),
            Csv(product.Detail),
            Csv(product.OfLarder?.Written ?? string.Empty));

    private void Write(IReadOnlyList<string> rows)
    {
        lock (Gate)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            bool fresh = !File.Exists(path);
            if (!fresh)
            {
                AddColumns();
            }

            using var writer = new StreamWriter(path, append: true, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            if (fresh)
            {
                writer.WriteLine(Header);
            }

            foreach (string row in rows)
            {
                writer.WriteLine(row);
            }
        }
    }

    /// <summary>How a test print from the Design screen starts its message.</summary>
    public const string DesignTest = "design test print";

    /// <summary>
    /// The labels <paramref name="station"/> printed last, newest first, at most
    /// <paramref name="most"/>; not what failed, nor a design's test prints. Only the end of the
    /// log is read, since it grows for as long as the station prints. Empty when there is no log yet.
    /// </summary>
    public IReadOnlyList<PrintedLabel> Recent(string station, int most, int tail = 1 << 20)
    {
        string text;
        lock (Gate)
        {
            if (!File.Exists(path))
            {
                return [];
            }

            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(file, Encoding.UTF8);
            if (file.Length <= tail)
            {
                text = reader.ReadToEnd();
            }
            else
            {
                string? header = reader.ReadLine();
                file.Seek(-tail, SeekOrigin.End);
                reader.DiscardBufferedData();
                reader.ReadLine(); // The rest of a row begun before.
                text = header + "\n" + reader.ReadToEnd();
            }
        }

        var table = Gumption.Data.CsvTable.Parse(text);
        var labels = new List<PrintedLabel>();
        for (int i = table.Rows.Count - 1; i >= 0 && labels.Count < most; i--)
        {
            string Get(string column) => table.Get(table.Rows[i], column);
            if (Get("station").Equals(station, StringComparison.OrdinalIgnoreCase)
                && Get("ok") == "true"
                && !Get("message").StartsWith(DesignTest, StringComparison.Ordinal)
                && DateTime.TryParseExact(Get("time"), "yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime time)
                && int.TryParse(Get("quantity"), NumberStyles.None, CultureInfo.InvariantCulture, out int quantity)
                && quantity > 0)
            {
                DateOnly packed = DateOnly.TryParseExact(Get("packed"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly day)
                    ? day
                    : DateOnly.FromDateTime(time);
                labels.Add(new PrintedLabel(time, Get("code"), Get("name"), Get("template"), quantity, packed, Get("entered"),
                    DateOnly.TryParseExact(Get("bestby"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly bestBy) ? bestBy : null, Get("size")));
            }
        }

        return labels;
    }

    /// <summary>
    /// The price on each product's last tag of <paramref name="template"/> from
    /// <paramref name="station"/>, by item number. The whole log is read, a line at a time: a tag
    /// may have been up for years, and a slow station has little memory to spare.
    /// </summary>
    public IReadOnlyDictionary<string, TagPrinted> LastTags(string station, string template)
    {
        var last = new Dictionary<string, TagPrinted>(StringComparer.OrdinalIgnoreCase);
        lock (Gate)
        {
            if (!File.Exists(path))
            {
                return last;
            }

            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(file, Encoding.UTF8);
            string header = reader.ReadLine() ?? string.Empty;
            string named = $",{Csv(template)},";
            var lines = new StringBuilder(header).Append('\n');
            int count = 0;
            while (reader.ReadLine() is { } line)
            {
                if (line.Contains(named, StringComparison.OrdinalIgnoreCase))
                {
                    lines.Append(line).Append('\n');
                    if (++count % 2000 == 0)
                    {
                        Take(lines.ToString());
                        lines.Clear().Append(header).Append('\n');
                    }
                }
            }

            Take(lines.ToString());
        }

        return last;

        void Take(string text)
        {
            var table = Gumption.Data.CsvTable.Parse(text);
            foreach (string[] row in table.Rows)
            {
                string price = table.Get(row, "price");
                if (price.Length > 0
                    && table.Get(row, "station").Equals(station, StringComparison.OrdinalIgnoreCase)
                    && table.Get(row, "template").Equals(template, StringComparison.OrdinalIgnoreCase)
                    && table.Get(row, "ok") == "true"
                    && !table.Get(row, "message").StartsWith(DesignTest, StringComparison.Ordinal)
                    && DateTime.TryParseExact(table.Get(row, "time"), "yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime time)
                    && int.TryParse(table.Get(row, "quantity"), NumberStyles.None, CultureInfo.InvariantCulture, out int quantity))
                {
                    last[table.Get(row, "code")] = new TagPrinted(time, price, quantity);
                }
            }
        }
    }

    /// <summary>
    /// Give a log begun with an earlier header today's. Only the first line is read: the
    /// log grows for as long as the station prints, and the whole of it is read only the one
    /// time it has an earlier header.
    /// </summary>
    private void AddColumns()
    {
        string? first;
        using (var reader = new StreamReader(path, Encoding.UTF8))
        {
            first = reader.ReadLine();
        }

        if (!EarlierHeaders.Contains(first, StringComparer.Ordinal))
        {
            return;
        }

        string[] lines = File.ReadAllLines(path, Encoding.UTF8);
        lines[0] = Header;
        string temp = path + ".tmp";
        File.WriteAllLines(temp, lines, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        File.Move(temp, path, overwrite: true);
    }

    private static string Csv(string s) => Gumption.Data.CsvTable.Quote(s);
}
