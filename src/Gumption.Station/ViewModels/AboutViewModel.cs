using Gumption.Station.Services;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Gumption.Station.ViewModels;

/// <summary>
/// About Gumption: which build this is, its copyright, that it is free software with no
/// warranty, and its licence and the notices of the parts it is built on, to read. What
/// the AGPL asks a program with a screen to show (<see cref="LegalNotices"/>). The station
/// screen's About offers Gumption's updates too (D11), as Chrome's and Firefox's About do, and
/// so does the Design screen's where it is the program (D45); opened from the station, it
/// does not, since the station's offers them.
/// </summary>
public sealed partial class AboutViewModel(string folder) : ObservableObject
{
    /// <summary>About the Gumption running, reading the files beside Gumption.exe.</summary>
    public AboutViewModel()
        : this(AppContext.BaseDirectory)
    {
    }

    /// <summary>Which Gumption this is.</summary>
    public string Build => BuildInfo.Description;

    /// <summary>Gumption's updates, where this About offers them, or null.</summary>
    public UpdatesViewModel? Updates { get; init; }

    /// <summary>Whether this About offers <see cref="Updates"/>.</summary>
    public bool OffersUpdates => Updates is not null;

    /// <summary>Gumption's copyright.</summary>
    public string Copyright => BuildInfo.Copyright;

    /// <summary>That Gumption is free software with no warranty.</summary>
    public string Statement => LegalNotices.Statement;

    /// <summary>Where Gumption's source code is, as this build was told (<see cref="BuildInfo.SourceUrl"/>).</summary>
    public string Source => BuildInfo.SourceUrl.Length > 0
        ? $"Source code: {BuildInfo.SourceUrl}"
        : "This build does not say where its source code is.";

    /// <summary>What can be read: the licence, or the notices of the parts Gumption is built on.</summary>
    public IReadOnlyList<Choice<string>> Texts { get; } =
    [
        new(LegalNotices.LicenceFile, "Licence"),
        new(LegalNotices.NoticesFile, "Parts it is built on"),
    ];

    /// <summary>Which of <see cref="Texts"/> is shown.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Text), nameof(Title))]
    public partial string Shown { get; set; } = LegalNotices.LicenceFile;

    /// <summary>What <see cref="Shown"/> is, which names its text for a screen reader.</summary>
    public string Title => LegalNotices.Title(Shown);

    /// <summary>The text of <see cref="Shown"/>, from the folder, flowed to wrap to the screen.</summary>
    public string Text => LegalNotices.Flow(LegalNotices.Read(folder, Shown));
}
