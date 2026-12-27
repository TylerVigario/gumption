using Gumption.Configuration;

namespace Gumption.Station.ViewModels;

/// <summary>Adding a font file to the setup, for its designs to print in on every computer (D49).</summary>
public sealed partial class DesignerViewModel
{
    /// <summary>How much of a font's own licence the question shows: the first lines, which say whose and on what terms.</summary>
    private const int LicenseShown = 160;

    /// <summary>
    /// Copy font files into the setup and set <paramref name="face"/> in the first, once
    /// whoever is adding them has read what each says of being copied and said that they may.
    /// </summary>
    public void AddFonts(FaceViewModel face, IReadOnlyList<string> files)
    {
        if (Config is null || files.Count == 0)
        {
            return;
        }

        // D7: never into Gumption's own folder, which an update replaces.
        if (SiteFolder.IsInside(Config.BaseDirectory, SiteFolder.ProgramFolder))
        {
            Status = $"No font was added: this setup is inside Gumption's own folder, which an update replaces. Keep it elsewhere, such as {SiteFolder.DefaultRoot}.";
            return;
        }

        var fonts = new List<FontFile>();
        foreach (string file in files)
        {
            if (FontFile.Read(file, out string? problem) is not { } font)
            {
                Status = $"No font was added: {problem}.";
                return;
            }

            fonts.Add(font);
        }

        if (!Confirm(Question(fonts)))
        {
            return;
        }

        bool copied = false;
        try
        {
            foreach (FontFile font in fonts)
            {
                copied |= Config.SiteFonts.Add(font.Path);
            }

            Status = $"Added {string.Join(", ", fonts)} to this setup's fonts.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status = $"The font was not added: {ex.Message}.";
            return;
        }
        finally
        {
            if (copied)
            {
                SavedAny = true; // The station's setup has it now, whether or not the design is saved.
                if (_shared is { } shared)
                {
                    _shared = shared with { Status = shared.Status with { HasChanges = true } };
                }
            }
        }

        face.Take(fonts[0]);
    }

    private string Question(List<FontFile> fonts)
    {
        string names = string.Join(", ", fonts);
        var says = new List<string>
        {
            $"Add {names} to this setup? {(IsShared ? "The next Save sends the font file to every computer that follows the setup, and to anyone who can read where it is published." : "The font file goes with the setup, to every computer it is published or copied to.")}",
        };

        foreach (IGrouping<string, FontFile> same in fonts.GroupBy(f => f.Rights))
        {
            says.Add($"{(fonts.Count == 1 ? "The font" : string.Join(", ", same))} says it {same.Key}.");
        }

        if (fonts.Any(f => f.IsFromWindows))
        {
            says.Add("It is in Windows' Fonts folder. Microsoft does not let the fonts that come with Windows be copied to other computers.");
        }

        if (fonts.Select(f => f.License).OfType<string>().FirstOrDefault() is { } license)
        {
            license = string.Join(' ', license.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            says.Add($"Its licence begins: \"{(license.Length > LicenseShown ? $"{license[..LicenseShown]}..." : license)}\"");
        }

        says.Add("Say yes only if your licence for it covers all those computers.");
        return string.Join("\n\n", says);
    }
}
