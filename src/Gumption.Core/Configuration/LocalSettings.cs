using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Gumption.Configuration;

/// <summary>What a computer is for (D45), and so which screen Gumption opens on.</summary>
public enum ComputerUse
{
    /// <summary>Printing labels, as a station: the station screen.</summary>
    Print,

    /// <summary>Making and changing designs, as at a desk: the Design screen.</summary>
    Design,
}

/// <summary>What was wrong with this computer's settings file when it was read (D62).</summary>
/// <param name="Why">What is wrong with the file, for a screen, without a full stop.</param>
/// <param name="Copy">What is wrong with the copy kept of it too, or null when that was read.</param>
/// <param name="Damaged">Whether the file is damaged or gone, rather than held by another program or not this account's to open; with no copy read, whether both are.</param>
public sealed record SettingsFault(string Why, string? Copy, bool Damaged)
{
    /// <summary>
    /// Whether the copy could not be read either. The settings are then empty, and say nothing
    /// of the computer: which station it is, the shared site it follows and its PIN are not
    /// known, and nothing may be printed or saved as if they were.
    /// </summary>
    public bool Lost => Copy is not null;

    /// <summary>What is wrong, of the file and of its copy.</summary>
    public string All => Copy is null ? Why : $"{Why}, and {Copy}";
}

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
    /// <summary>
    /// What this computer is for (D45): the screen Gumption opens on. Null until its guided
    /// setup asks, and then it is a station, as every computer was before it was asked.
    /// </summary>
    public ComputerUse? Use { get; set; }

    /// <summary>Whether Gumption opens on the Design screen here: because this computer is for that, or was <paramref name="asked"/> to by <c>--design</c>.</summary>
    public bool OpensDesign(bool asked) => asked || Use == ComputerUse.Design;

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
    /// Entered in the product list panel, in the guided setup or on Stations: the
    /// station's file, which every computer shares in plain text, names the user and never
    /// the password.
    /// </summary>
    public string? DatabasePassword { get; set; }

    /// <summary>
    /// The shared site this machine follows (D8), or null when it has a site of its own.
    /// Set on the Sharing screen, which keeps its password protected.
    /// </summary>
    public Sharing.SharedSiteSettings? Shared { get; set; }

    /// <summary>
    /// Whether this computer's settings were lost and begun again (<see cref="StartAgain"/>),
    /// and its guided setup has not yet asked which station it is. Until then nothing prints:
    /// a computer not set up is the site's default station, which this one may not have been.
    /// </summary>
    public bool? SetUpAgain { get; set; }

    /// <summary>What was wrong with the file these were read from, or null when nothing was.</summary>
    [JsonIgnore]
    public SettingsFault? Fault { get; private set; }

    public const string NoPin = "none";

    /// <summary>
    /// The settings PIN guards against changes by accident at the counter; it is not
    /// security. It is still stored so that the file does not give it away: PBKDF2 with
    /// SHA-256, a salt of this computer's own and 600,000 iterations, as
    /// <c>pbkdf2-sha256:&lt;iterations&gt;:&lt;salt&gt;:&lt;hash&gt;</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The settings file is readable by anyone signed in to the computer, and a PIN has
    /// few digits. Hashed once and unsalted, as before 2026-12-16, every computer with the
    /// same PIN stored the same text, and one table of every 4-to-12-digit PIN's hash read
    /// them all at a glance. A salt makes each computer's text its own, and the iterations
    /// make each guess cost time: about 60 ms on a current desktop, a fraction of a second
    /// on a store's Celeron, once each time the PIN is entered. 600,000 is what OWASP's
    /// password storage guidance gives for PBKDF2 with SHA-256.
    /// </para>
    /// <para>
    /// It does not make a short PIN safe from someone who has the file and the time to try
    /// every one; nothing stored on the computer could, which is why the PIN is not security.
    /// </para>
    /// </remarks>
    public static string HashPin(string pin)
    {
        byte[] salt = RandomNumberGenerator.GetBytes(PinSaltBytes);
        byte[] hash = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(pin), salt, PinIterations, HashAlgorithmName.SHA256, PinHashBytes);
        return string.Create(CultureInfo.InvariantCulture, $"{PinScheme}:{PinIterations}:{Convert.ToHexStringLower(salt)}:{Convert.ToHexStringLower(hash)}");
    }

    /// <summary>Whether <paramref name="entered"/> is the PIN <paramref name="stored"/> was made from by <see cref="HashPin"/>.</summary>
    public static bool IsPin(string stored, string entered)
    {
        string[] parts = stored.Split(':');
        if (parts is [PinScheme, string count, string salt, string hash]
            && int.TryParse(count, NumberStyles.None, CultureInfo.InvariantCulture, out int iterations) && iterations is > 0 and <= 10_000_000
            && Hex(salt) is { Length: > 0 } saltBytes && Hex(hash) is { Length: >= 16 and <= 64 } expected)
        {
            byte[] actual = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(entered), saltBytes, iterations, HashAlgorithmName.SHA256, expected.Length);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }

        // Stored before 2026-12-16: one SHA-256, unsalted. Still accepted, so a PIN set then
        // opens settings as it did; set again, it is stored as above.
        if (parts is ["sha256", string old] && Hex(old) is { Length: 32 } oldHash)
        {
            return CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes("gumption-settings:" + entered)), oldHash);
        }

        return false;
    }

    private const string PinScheme = "pbkdf2-sha256";
    private const int PinIterations = 600_000;
    private const int PinSaltBytes = 16;
    private const int PinHashBytes = 32;

    private static byte[]? Hex(string text)
    {
        try
        {
            return Convert.FromHexString(text);
        }
        catch (FormatException)
        {
            return null;
        }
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
        _ => IsPin(SettingsPin, entered),
    };

    public static string DefaultPath { get; } = Path.Combine(SiteFolder.DefaultRoot, "settings.json");

    /// <summary>
    /// The folder beside a settings file that holds the copy kept of it, under its own name,
    /// and the damaged files put aside. One name, so that <see cref="Sharing.SiteSnapshot"/>
    /// can leave all of it out of what is published.
    /// </summary>
    public const string KeptFolder = "settings-kept";

    /// <summary>Where the copy of the settings file at <paramref name="path"/> is kept.</summary>
    public static string CopyOf(string path) => Path.Combine(Kept(path), Path.GetFileName(path));

    private static string Kept(string path) => Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, KeptFolder);

    /// <summary>
    /// This computer's settings: from its file, or from the copy kept of it when the file is
    /// damaged, gone or cannot be opened, as <see cref="Fault"/> then says. A computer with
    /// neither is one not set up, and its settings are empty.
    /// </summary>
    /// <param name="error">Why the settings are not known, when neither could be read; they are empty then, and must not be taken for this computer's.</param>
    public static LocalSettings Load(string path, out string? error)
    {
        error = null;
        string copy = CopyOf(path);
        bool found = File.Exists(path);
        if (!found && !File.Exists(copy))
        {
            return new LocalSettings();
        }

        (LocalSettings? settings, string? why, bool damaged) = found ? Read(path) : (null, $"{path} is gone", true);
        if (settings is not null)
        {
            return settings;
        }

        (LocalSettings? kept, string? whyNot, bool copyDamaged) = File.Exists(copy) ? Read(copy) : (null, $"there is no copy of it in {KeptFolder}", true);
        if (kept is not null)
        {
            kept.Fault = new SettingsFault(why!, Copy: null, damaged);
            return kept;
        }

        var lost = new SettingsFault(why!, whyNot, damaged && copyDamaged);
        error = lost.All;
        return new LocalSettings { Fault = lost };
    }

    private static (LocalSettings? Settings, string? Why, bool Damaged) Read(string file)
    {
        try
        {
            return JsonSerializer.Deserialize<LocalSettings>(File.ReadAllText(file), ConfigLoader.JsonOptions) is { } settings
                ? (settings, null, false)
                : (null, $"{file} is damaged: there is nothing in it", true);
        }
        catch (JsonException ex)
        {
            return (null, $"{file} is damaged: {(ex.InnerException?.Message ?? ex.Message).TrimEnd('.')}", true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return (null, $"{file} could not be opened: {ex.Message.TrimEnd('.')}", false);
        }
    }

    /// <summary>
    /// Saves them, and the copy kept of them. The copy first: when it cannot be written, the
    /// save has failed and the file is as it was. A damaged file is put aside, not written over.
    /// </summary>
    /// <exception cref="IOException">
    /// Also when what the file holds now cannot be read, nor its copy: these settings were
    /// then not read from it, and would take the place of others nobody has seen. And when
    /// another program holds the file, which would leave the copy the newer of the two.
    /// </exception>
    public void Save(string path)
    {
        if (Load(path, out _).Fault is { } fault && (fault.Lost || !fault.Damaged))
        {
            throw new IOException($"this computer's settings cannot be read, so they were not changed: {fault.All}");
        }

        Write(path);
    }

    /// <summary>
    /// Begins the settings at <paramref name="path"/> again once they are lost, for the guided
    /// setup to ask them all. What is left of the damaged files is put aside.
    /// </summary>
    /// <exception cref="InvalidOperationException">They are not lost, or are only held by another program.</exception>
    public static void StartAgain(string path)
    {
        if (Load(path, out _).Fault is not { Lost: true, Damaged: true })
        {
            throw new InvalidOperationException($"the settings in {path} are not lost");
        }

        new LocalSettings { SetUpAgain = true }.Write(path);
    }

    /// <summary>
    /// Has the file and its copy hold the same again, after a load: the copy is made from a
    /// file that reads well, as after one was written by hand, and a file that is damaged or
    /// gone is put back from the copy. Nothing is done to a file that could not be opened.
    /// </summary>
    /// <returns>Whether a damaged file was put back.</returns>
    public bool KeepBoth(string path)
    {
        string copy = CopyOf(path);
        if (Fault is null && File.Exists(path))
        {
            byte[] now = File.ReadAllBytes(path);
            if (!File.Exists(copy) || !now.AsSpan().SequenceEqual(File.ReadAllBytes(copy)))
            {
                Directory.CreateDirectory(Kept(path));
                SafeFile.Write(copy, now);
            }
        }
        else if (Fault is { Lost: false, Damaged: true })
        {
            PutAside(path, path);
            SafeFile.Write(path, File.ReadAllBytes(copy));
            return true;
        }

        return false;
    }

    private void Write(string path)
    {
        Directory.CreateDirectory(Kept(path));
        string text = DesignStore.Serialize(this), copy = CopyOf(path);
        foreach (string file in new[] { copy, path })
        {
            if (File.Exists(file) && Read(file).Damaged)
            {
                PutAside(path, file);
            }

            SafeFile.Write(file, text);
        }
    }

    /// <summary>Moves a damaged file in with the copy, under a name that says what it is and when it was found.</summary>
    private static void PutAside(string path, string file)
    {
        if (!File.Exists(file))
        {
            return;
        }

        string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture), which = file == path ? "damaged" : "copy-damaged";
        File.Move(file, Path.Combine(Kept(path), $"{Path.GetFileNameWithoutExtension(path)}.{which}-{stamp}.json"), overwrite: true);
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
            station.Products.ReadFile(ItemsPath);
        }

        if (station.Products.Odbc is { } odbc && !string.IsNullOrEmpty(DatabasePassword))
        {
            odbc.ProtectedPassword = DatabasePassword;
        }

        return station;
    }

    /// <summary>
    /// For a tool that checks the configuration as this computer prints it, such as the
    /// preflight: the station this computer runs as is replaced in <paramref name="config"/>
    /// by <see cref="Apply"/>'s copy, with its printer, the list it reads and its database
    /// password. The other stations stay as the configuration has them.
    /// </summary>
    /// <returns>The station replaced, or null when the configuration has none this computer could run as.</returns>
    public StationProfile? ApplyTo(LabelConfig config, string? commandLineStation)
    {
        if (Apply(config, commandLineStation) is not { } station)
        {
            return null;
        }

        int at = config.Stations.FindIndex(s => string.Equals(s.Id, station.Id, StringComparison.OrdinalIgnoreCase));
        config.Stations[at] = station;
        return station;
    }
}
