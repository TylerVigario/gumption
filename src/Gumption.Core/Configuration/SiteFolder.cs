namespace Gumption.Configuration;

/// <summary>
/// A machine's site: its configuration, designs and products, kept in
/// <c>C:\ProgramData\Gumption</c>, outside Gumption's own folder (D7).
/// </summary>
/// <remarks>
/// <para>
/// Gumption ships a starter beside its executable, as <c>starter\</c>. The first run that
/// finds no configuration copies it here, and Gumption edits only the copy. An update
/// replaces Gumption's folder, the starter with it, and nothing a person made.
/// </para>
/// <para>
/// This machine's own settings and its offline copies of the facts live in the same
/// folder; <see cref="LocalSettings"/> says why they are kept apart from the configuration.
/// </para>
/// </remarks>
public static class SiteFolder
{
    public const string ConfigFileName = "gumption.jsonc";

    /// <summary><c>C:\ProgramData\Gumption</c>.</summary>
    public static string DefaultRoot { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Gumption");

    /// <summary>Gumption's own folder, which an update replaces.</summary>
    public static string ProgramFolder => AppContext.BaseDirectory;

    /// <summary>The starter shipped beside the executable.</summary>
    public static string ShippedStarter => Path.Combine(ProgramFolder, "starter");

    /// <summary>
    /// The file beside a <c>config\</c> that makes it Gumption's own source tree, whose
    /// <c>config\</c> is the starter that ships.
    /// </summary>
    public const string SourceTreeMarker = "Gumption.slnx";

    /// <summary>
    /// The configuration a run started in <paramref name="start"/> finds in a <c>config\</c>
    /// there or in a folder above, outside <paramref name="programFolder"/>; null if none.
    /// A site folder's is used where it is. In Gumption's own source tree, marked by
    /// <see cref="SourceTreeMarker"/>, it is a copy in <c>out\site\</c>, made from the
    /// starter the first time when <paramref name="make"/>: the starter ships unanswered,
    /// and a run that answered its setup there would change what ships (D7, D15). Editing
    /// the starter itself takes <c>--config</c>.
    /// </summary>
    public static (string Path, string? Problem)? InWorkingFolder(string start, string programFolder, bool make)
    {
        for (string? dir = Path.GetFullPath(start); dir is not null; dir = Path.GetDirectoryName(dir))
        {
            string config = Path.Combine(dir, "config");
            string candidate = Path.Combine(config, ConfigFileName);
            if (!File.Exists(candidate) || IsInside(candidate, programFolder))
            {
                continue;
            }

            if (!File.Exists(Path.Combine(dir, SourceTreeMarker)))
            {
                return (candidate, null);
            }

            string copy = Path.Combine(dir, "out", "site");
            return (Path.Combine(copy, ConfigFileName), make ? MakeFromStarter(config, copy) : null);
        }

        return null;
    }

    /// <summary>
    /// Makes a site in <paramref name="root"/> from <paramref name="starter"/>, unless it
    /// already has a configuration. Each file not already there is copied, and the
    /// configuration file last, so an interrupted copy is finished by the next run.
    /// </summary>
    /// <returns>Null if <paramref name="root"/> has a configuration afterwards; otherwise why not.</returns>
    public static string? MakeFromStarter(string starter, string root)
    {
        string target = Path.Combine(root, ConfigFileName);
        if (File.Exists(target))
        {
            return null;
        }

        string source = Path.Combine(starter, ConfigFileName);
        if (!File.Exists(source))
        {
            return $"there is no configuration in {root}, and no starter in {starter} to make one from";
        }

        try
        {
            foreach (string file in Directory.EnumerateFiles(starter, "*", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(starter, file);
                string to = Path.Combine(root, relative);
                if (string.Equals(relative, ConfigFileName, StringComparison.OrdinalIgnoreCase) || File.Exists(to))
                {
                    continue;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                File.Copy(file, to);
            }

            Directory.CreateDirectory(root);
            File.Copy(source, target);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return $"could not make this machine's configuration in {root} from the starter: {ex.Message}";
        }
    }

    /// <summary>Whether <paramref name="path"/> is <paramref name="folder"/> or inside it.</summary>
    public static bool IsInside(string path, string folder)
    {
        string p = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        string f = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        return string.Equals(p, f, StringComparison.OrdinalIgnoreCase) ||
            p.StartsWith(f + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }
}
