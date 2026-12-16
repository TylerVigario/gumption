using System.Text.Json;

namespace Gumption.Configuration;

/// <summary>
/// What belongs to one machine rather than to the business: which station this PC is,
/// the printer attached to it, how labels sit in that printer, and the password of its
/// station's database user. Set from the station app's settings screen, and the password
/// from the product list panel.
/// </summary>
/// <remarks>
/// <para>
/// Kept apart from the shared configuration on purpose. The shared file holds designs,
/// data mapping and station defaults, and is the same everywhere; replacing it, or the
/// whole application folder in an update, must not lose a station's printer setup. So
/// this file lives under ProgramData, outside the application folder, and the shared
/// file -- with its comments -- is never rewritten by the app.
/// </para>
/// <para>
/// Anything left null here falls back to the shared configuration's station.
/// </para>
/// </remarks>
public sealed class LocalSettings
{
    /// <summary>The station this machine is. Overridden by <c>--station</c> on the command line.</summary>
    public string? Station { get; set; }

    /// <summary>This machine's printer. Replaces the station's printer profile entirely when set.</summary>
    public PrinterProfile? Printer { get; set; }

    /// <summary>
    /// A file this machine reads in place of its station's list, a database too, or null. Set
    /// in Settings before 2026-12-15, which no longer offers it: a station's list is set in one
    /// place, the product list panel, and a full path there is read by each computer where it
    /// is. Still read, so a computer that has one prints as it did; the panel says so, and
    /// drops it on request.
    /// </summary>
    public string? ItemsPath { get; set; }

    /// <summary>
    /// This machine's settings PIN: null to use the shared configuration's
    /// <see cref="LabelConfig.SettingsPin"/>, <see cref="NoPin"/> for none here whatever the
    /// shared one says, or a hash from <see cref="HashPin"/>. Never the digits themselves.
    /// </summary>
    public string? SettingsPin { get; set; }

    /// <summary>
    /// The password of the database user its station's item list is read as, encrypted for
    /// this computer by <see cref="SecretStore"/> (<see cref="SecretUse.Database"/>), or null.
    /// Entered in the product list panel, in the guided setup or on the Station tab: the
    /// station's file, which every computer shares in plain text, names the user and never
    /// the password.
    /// </summary>
    public string? DatabasePassword { get; set; }

    /// <summary>
    /// The shared site this machine follows (D8), or null when it has a site of its own.
    /// Set on the Sharing screen, which keeps its password protected.
    /// </summary>
    public Sharing.SharedSiteSettings? Shared { get; set; }

    public const string NoPin = "none";

    /// <summary>
    /// The settings PIN guards against changes by accident at the counter; it is not
    /// security. It is still stored hashed, so the file does not show it.
    /// </summary>
    public static string HashPin(string pin)
    {
        byte[] hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes("gumption-settings:" + pin));
        return "sha256:" + Convert.ToHexString(hash).ToLowerInvariant();
    }

    /// <summary>Whether opening settings on this machine needs a PIN.</summary>
    public bool PinRequired(LabelConfig config) => SettingsPin switch
    {
        NoPin => false,
        null => !string.IsNullOrEmpty(config.SettingsPin),
        _ => true,
    };

    /// <summary>Whether <paramref name="entered"/> is the PIN this machine asks for.</summary>
    public bool PinMatches(LabelConfig config, string entered) => SettingsPin switch
    {
        NoPin => true,
        null => string.IsNullOrEmpty(config.SettingsPin) || string.Equals(config.SettingsPin, entered, StringComparison.Ordinal),
        _ => string.Equals(SettingsPin, HashPin(entered), StringComparison.Ordinal),
    };

    public static string DefaultPath { get; } = Path.Combine(SiteFolder.DefaultRoot, "settings.json");

    public static LocalSettings Load(string path, out string? error)
    {
        error = null;
        if (!File.Exists(path))
        {
            return new LocalSettings();
        }

        try
        {
            return JsonSerializer.Deserialize<LocalSettings>(File.ReadAllText(path), ConfigLoader.JsonOptions) ?? new LocalSettings();
        }
        catch (JsonException ex)
        {
            error = $"{path}: {ex.InnerException?.Message ?? ex.Message} -- using the shared configuration's settings instead";
            return new LocalSettings();
        }
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + ".tmp";
        File.WriteAllText(temp, DesignStore.Serialize(this));
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>
    /// The station to run as, with this machine's settings applied to a copy of it. The
    /// shared configuration's own station object is left untouched.
    /// </summary>
    public StationProfile? Apply(LabelConfig config, string? commandLineStation)
    {
        string? id = commandLineStation ?? Station ?? config.DefaultStation ?? config.Stations.FirstOrDefault()?.Id;
        if (id is null || config.FindStation(id) is not { } shared)
        {
            return null;
        }

        StationProfile station = DesignStore.Clone(shared);
        station.SourceFile = shared.SourceFile; // so a problem names the station's file
        if (Printer is not null)
        {
            station.Printer = DesignStore.Clone(Printer);
        }

        if (!string.IsNullOrWhiteSpace(ItemsPath))
        {
            station.Products.Kind = ProductSourceKind.Csv;
            station.Products.Path = ItemsPath;
        }

        if (station.Products.Odbc is { } odbc && !string.IsNullOrEmpty(DatabasePassword))
        {
            odbc.ProtectedPassword = DatabasePassword;
        }

        return station;
    }
}
