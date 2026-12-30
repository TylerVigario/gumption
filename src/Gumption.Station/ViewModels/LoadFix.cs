using Gumption.Configuration;
using Gumption.Station.Services;

namespace Gumption.Station.ViewModels;

/// <summary>The screens that can put right what stops a station, by their names in its menu.</summary>
public enum FixScreen
{
    Stations,
    Design,
    Settings,
    Sharing,
}

/// <summary>
/// A screen where what stops this station printing can be put right, offered as a button
/// beside what is wrong and opened on it (D65).
/// </summary>
/// <param name="Id">The station or the design to open it on; null for the one it opens on anyway.</param>
/// <param name="Section">The section of the station to open.</param>
/// <param name="Part">The part of that section to open (D72); null where none is known.</param>
/// <param name="Password">Whether it is this computer's database password that is wanted, which is in the station's List.</param>
public sealed record LoadFix(FixScreen Screen, string? Id = null, StationSection Section = StationSection.Station, StationPart? Part = null, bool Password = false)
{
    /// <summary>The screen as the menu names it, so that it is known there another day; or the one thing to enter.</summary>
    public string Name => Password ? "Password..." : $"{Screen}...";

    public string Help => Screen switch
    {
        FixScreen.Stations when Password => "The database password, on Stations under List, behind the settings PIN",
        FixScreen.Stations when Section == StationSection.List => "Where the station's products come from, behind the settings PIN",
        FixScreen.Stations => "The station with the error, behind the settings PIN",
        FixScreen.Design => "The design with the error, behind the settings PIN",
        FixScreen.Settings => "Which station this computer is, behind the settings PIN",
        _ => "Where this computer's setup comes from, behind the settings PIN",
    };

    public override string ToString() => Name;

    /// <summary>
    /// The screens that can put right what stopped <paramref name="session"/>'s last load,
    /// the likeliest first. Only those: one that cannot is a wrong turn, and the menu has it.
    /// </summary>
    public static IReadOnlyList<LoadFix> For(LabelSession session)
    {
        if (session.Ready || session.NeedsSetup || session.Settings.Lost)
        {
            return []; // Lost settings are begun again by the setup (D62).
        }

        if (session.Config is not null)
        {
            // It loaded, so Settings can open, with Sharing in it.
            return ForSignIn(session) is { } password ? [password]
                : session.Unread is not null ? [new LoadFix(FixScreen.Stations, session.Station?.Id, StationSection.List, StationPart.ProductList)]
                : session.Station is null ? [new LoadFix(FixScreen.Settings)]
                : [];
        }

        var fixes = new List<LoadFix>();
        if (session.Refused is { } refused)
        {
            string[] places = [.. session.Issues.Where(i => i.Severity == IssueSeverity.Error).Select(i => i.Where)];
            fixes.AddRange(places.Select(p => InStation(refused, p)).OfType<LoadFix>().Take(1));
            fixes.AddRange(places.Select(p => InDesign(refused, p)).OfType<LoadFix>().Take(1));
        }

        // Nothing else opens it while no configuration has loaded.
        if (!session.ConfigNamed)
        {
            fixes.Add(new LoadFix(FixScreen.Sharing));
        }

        return fixes;
    }

    /// <summary>Where the database password is entered, when signing in to it is what failed; null otherwise.</summary>
    public static LoadFix? ForSignIn(LabelSession session) =>
        session.ItemsSignIn is null ? null : new LoadFix(FixScreen.Stations, session.Station?.Id, StationSection.List, StationPart.ProductList, Password: true);

    /// <summary>The station an error at <paramref name="place"/> is in; null for one elsewhere, or in a file that could not be read as a station at all.</summary>
    private static LoadFix? InStation(LabelConfig config, string place)
    {
        foreach (StationProfile station in config.Stations)
        {
            string at = StationStore.Where(config, station);
            if (place.StartsWith(at, StringComparison.Ordinal))
            {
                StationPart? part = DesignerViewModel.PartOf(place[at.Length..].TrimStart('.'), station);
                return new LoadFix(FixScreen.Stations, station.Id, part is { } p ? PartEntry.SectionOf(p) : StationSection.Station, part);
            }
        }

        return place == "stations" ? new LoadFix(FixScreen.Stations)
            : config.Stations.FirstOrDefault(s => place == $"stations[{s.Id}]") is { } twice ? new LoadFix(FixScreen.Stations, twice.Id)
            : null;
    }

    private static LoadFix? InDesign(LabelConfig config, string place) =>
        config.Templates.FirstOrDefault(t => place.StartsWith($"templates[{t.Id}]", StringComparison.Ordinal)) is { } design ? new LoadFix(FixScreen.Design, design.Id)
        : place == "templates" || config.Stocks.Any(s => place.StartsWith($"stocks[{s.Id}]", StringComparison.Ordinal)) ? new LoadFix(FixScreen.Design)
        : null;
}
