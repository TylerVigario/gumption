using System.Printing;
using System.Text.RegularExpressions;
using Gumption.Configuration;

namespace Gumption.Printing;

/// <summary>A Windows print queue on this machine.</summary>
public sealed record InstalledPrinter(string Name, string Driver, string Port)
{
    /// <summary>The language the driver name suggests, or null if it suggests none.</summary>
    public PrinterLanguage? Language => PrinterCatalog.DetectLanguage(Driver) ?? PrinterCatalog.DetectLanguage(Name);

    /// <summary>The resolution the name or driver states, e.g. 305 from "SATO CL4NX Plus 305dpi".</summary>
    public int? Dpi => PrinterCatalog.DetectDpi(Name) ?? PrinterCatalog.DetectDpi(Driver);
}

/// <summary>The printers this machine can print to. An interface so routing can be tested without them.</summary>
public interface IPrinterCatalog
{
    IReadOnlyList<InstalledPrinter> Printers { get; }

    InstalledPrinter? Find(string name) =>
        Printers.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
}

/// <summary>The installed Windows print queues, local and connected.</summary>
public sealed partial class PrinterCatalog : IPrinterCatalog
{
    private readonly Lazy<IReadOnlyList<InstalledPrinter>> _printers = new(Read);

    public IReadOnlyList<InstalledPrinter> Printers => _printers.Value;

    /// <summary>
    /// The native language a driver or queue name points to. Label-printer drivers name
    /// their maker and usually their language; anything not recognised returns null, and
    /// prints through its Windows driver instead of guessing.
    /// </summary>
    public static PrinterLanguage? DetectLanguage(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        string n = name.ToLowerInvariant();

        // Explicit language words first: drivers often say which emulation they drive.
        if (n.Contains("zpl", StringComparison.Ordinal))
        {
            return PrinterLanguage.Zpl;
        }

        if (n.Contains("epl", StringComparison.Ordinal))
        {
            return PrinterLanguage.Epl;
        }

        if (n.Contains("dpl", StringComparison.Ordinal))
        {
            return PrinterLanguage.Dpl;
        }

        if (n.Contains("tspl", StringComparison.Ordinal))
        {
            return PrinterLanguage.Tspl;
        }

        if (n.Contains("ezpl", StringComparison.Ordinal))
        {
            return PrinterLanguage.Ezpl;
        }

        if (n.Contains("sato", StringComparison.Ordinal) || n.Contains("sbpl", StringComparison.Ordinal))
        {
            return PrinterLanguage.Sbpl;
        }

        // Zebra's older desktop models speak EPL rather than ZPL.
        if (n.Contains("2844", StringComparison.Ordinal) || n.Contains("eltron", StringComparison.Ordinal))
        {
            return PrinterLanguage.Epl;
        }

        if (n.Contains("zdesigner", StringComparison.Ordinal) || n.Contains("zebra", StringComparison.Ordinal))
        {
            return PrinterLanguage.Zpl;
        }

        if (n.StartsWith("tsc", StringComparison.Ordinal))
        {
            return PrinterLanguage.Tspl;
        }

        if (n.Contains("datamax", StringComparison.Ordinal) || n.Contains("o'neil", StringComparison.Ordinal))
        {
            return PrinterLanguage.Dpl;
        }

        if (n.Contains("godex", StringComparison.Ordinal))
        {
            return PrinterLanguage.Ezpl;
        }

        return null;
    }

    public static int? DetectDpi(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        Match m = DpiPattern().Match(name);
        return m.Success ? int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : null;
    }

    [GeneratedRegex(@"([0-9]{3})\s*-?\s*dpi", RegexOptions.IgnoreCase)] // not \d, a digit in any script, which int.Parse refuses
    private static partial Regex DpiPattern();

    /// <summary>
    /// Held while the print queues are listed. System.Printing's listing is not safe on two
    /// threads at once: two catalogs read together, as the station's tests do in parallel,
    /// have thrown a NullReferenceException from inside PrintSystemObjectFactory.Instantiate.
    /// </summary>
    private static readonly Lock Listing = new();

    private static IReadOnlyList<InstalledPrinter> Read()
    {
        lock (Listing)
        {
            return ReadOnce();
        }
    }

    private static IReadOnlyList<InstalledPrinter> ReadOnce()
    {
        try
        {
            using var server = new LocalPrintServer();
            PrintQueueCollection queues = server.GetPrintQueues([EnumeratedPrintQueueTypes.Local, EnumeratedPrintQueueTypes.Connections]);
            var list = new List<InstalledPrinter>();
            foreach (PrintQueue q in queues)
            {
                using (q)
                {
                    list.Add(new InstalledPrinter(q.FullName, q.QueueDriver?.Name ?? string.Empty, q.QueuePort?.Name ?? string.Empty));
                }
            }

            return list;
        }
        catch (PrintSystemException)
        {
            return [];
        }
    }
}
