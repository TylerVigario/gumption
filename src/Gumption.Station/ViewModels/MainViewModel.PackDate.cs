using System.Collections.ObjectModel;
using System.Globalization;
using Gumption.Configuration;
using Gumption.Fields;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Gumption.Station.ViewModels;

/// <summary>A day a label may say its food was packed, to choose at the counter (D25).</summary>
/// <param name="Date">The day.</param>
/// <param name="FromToday">How many days after today it is: -1 for yesterday.</param>
/// <param name="ShowYear">Whether to say its year: when the days offered cross into another.</param>
public sealed record PackDay(DateOnly Date, int FromToday, bool ShowYear = false)
{
    public bool IsToday => FromToday == 0;

    /// <summary>The day by itself: "Wed, Dec 23". The month in letters, so no one reads it as the day.</summary>
    public string Day => Date.ToString(ShowYear ? "ddd, MMM d, yyyy" : "ddd, MMM d", CultureInfo.InvariantCulture);

    /// <summary>What the list shows, and what a screen reader names it.</summary>
    public override string ToString()
    {
        string date = Date.ToString(ShowYear ? "MMM d, yyyy" : "MMM d", CultureInfo.InvariantCulture);
        return FromToday switch
        {
            0 => $"Packed today, {date}",
            -1 => $"Packed yesterday, {date}",
            1 => $"Packed tomorrow, {date}",
            _ => $"Packed {Day}",
        };
    }
}

/// <summary>
/// The day the labels say their food was packed (D25): today, unless the station lets staff
/// choose another and they have. A chosen day stays from product to product, for a batch,
/// and is said on Print for as long as it does; it goes when the day turns.
/// </summary>
public sealed partial class MainViewModel
{
    private readonly System.Windows.Threading.DispatcherTimer _dayCheck = new() { Interval = TimeSpan.FromSeconds(30) };

    /// <summary>The day it was when the days were last shown.</summary>
    private DateOnly _today;
    private bool _showingDays;

    /// <summary>The days staff may choose, in order.</summary>
    public ObservableCollection<PackDay> PackDays { get; } = [];

    [ObservableProperty]
    public partial PackDay? SelectedPackDay { get; set; }

    /// <summary>Whether there is a day to choose: the station allows one other than today.</summary>
    [ObservableProperty]
    public partial bool AsksPackDay { get; set; }

    /// <summary>Whether the labels are dated another day than today, which the picker and Print both show.</summary>
    [ObservableProperty]
    public partial bool PackDayIsNotToday { get; set; }

    /// <summary>What Print says of the day while they are; empty otherwise.</summary>
    [ObservableProperty]
    public partial string PackDayNote { get; set; } = string.Empty;

    private DateOnly Today => DateOnly.FromDateTime(_session.Clock.GetLocalNow().DateTime);

    private DateTime PackDate => (SelectedPackDay?.Date ?? Today).ToDateTime(TimeOnly.MinValue);

    partial void OnSelectedPackDayChanged(PackDay? value)
    {
        // Filling the list empties it first, which a drop-down answers by choosing nothing.
        if (_showingDays)
        {
            return;
        }

        SayPackDay();
        _ = RefreshPreviewAsync();
    }

    /// <summary>Offers the days the station allows, with <paramref name="keep"/> chosen if it is one of them, and today if not.</summary>
    private void ShowPackDays(DateOnly? keep)
    {
        _today = Today;
        StationProfile station = _session.Station!;
        bool years = _today.AddDays(-station.PackDaysBack).Year != _today.AddDays(station.PackDaysAhead).Year;
        PackDay[] days = [.. Enumerable.Range(-station.PackDaysBack, station.PackDaysBack + station.PackDaysAhead + 1).Select(n => new PackDay(_today.AddDays(n), n, years))];

        _showingDays = true;
        if (!PackDays.SequenceEqual(days))
        {
            PackDays.Clear();
            foreach (PackDay day in days)
            {
                PackDays.Add(day);
            }
        }

        SelectedPackDay = days.FirstOrDefault(d => d.Date == keep) ?? days.Single(d => d.IsToday);
        _showingDays = false;
        AsksPackDay = days.Length > 1;
        SayPackDay();
    }

    private void SayPackDay()
    {
        PackDayIsNotToday = SelectedPackDay is { IsToday: false };
        PackDayNote = PackDayIsNotToday ? SelectedPackDay!.ToString() : string.Empty;
    }

    /// <summary>
    /// Once the day turns, offer the new one's days, and date the labels today again: a day
    /// chosen, or a lot entered, for last night's batch would otherwise be on the first labels
    /// of the morning. False when that changed what the labels say, but for the day itself.
    /// </summary>
    internal bool CheckDay()
    {
        if (!_session.Ready || IsBusy || Today == _today)
        {
            return true;
        }

        PackDay? chosen = SelectedPackDay;
        ShowPackDays(keep: null);
        bool cleared = ClearEntries();
        _ = RefreshPreviewAsync();
        bool redated = chosen is { IsToday: false } && chosen.Date != Today;
        if (!redated && !cleared)
        {
            return true;
        }

        StatusMessage = (redated, cleared) switch
        {
            (true, false) => $"It is a new day, so labels are dated today, {SelectedPackDay!.Day}, and no longer {chosen!.Day}",
            (true, true) => $"It is a new day, so labels are dated today, {SelectedPackDay!.Day}, and no longer {chosen!.Day}, and what was entered is cleared",
            _ => "It is a new day, so what was entered for the label is cleared",
        };
        return false;
    }
}
