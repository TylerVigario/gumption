using System.Globalization;
using System.Runtime.CompilerServices;
using CommunityToolkit.Mvvm.ComponentModel;
using Gumption.Configuration;
using Gumption.Data;

namespace Gumption.Station.ViewModels;

/// <summary>
/// How often a station reads its product list and its facts again, and how old either may be
/// before the counter says so and before no label prints (D86): one set of times for both, as
/// its file has them.
/// </summary>
public sealed partial class DesignerViewModel
{
    private static readonly OfflineSpec UsualAges = new();

    private OfflineSpec? Ages => SelectedStation?.Products.Offline;

    /// <summary>Which box was given what is no time for it, under all three; empty otherwise.</summary>
    [ObservableProperty]
    public partial string AgesNote { get; set; } = string.Empty;

    public string CheckMinutes
    {
        get => Typed(Ages?.CheckMinutes);
        set => SetAge(value, "Minutes between reads", OfflineSpec.MostCheckMinutes, least: 1, (ages, minutes) => ages.CheckMinutes = minutes);
    }

    /// <summary>The hours after which the counter says how old it is; empty where it never does.</summary>
    public string WarnAfterHours
    {
        get => Typed(Ages?.WarnAfterHours);
        set => SetAge(value, "Hours before a warning", OfflineSpec.MostDays * 24, least: 0, (ages, hours) => ages.WarnAfterHours = hours);
    }

    public bool NeverWarns
    {
        get => Ages is { WarnAfterHours: null };
        set => SetAges(ages => ages.WarnAfterHours = value ? null : ages.WarnAfterHours ?? UsualAges.WarnAfterHours);
    }

    /// <summary>The days after which no label prints; empty where they always do.</summary>
    public string HoldAfterDays
    {
        get => Typed(Ages?.RefuseAfterDays);
        set => SetAge(value, "Days before labels are held", OfflineSpec.MostDays, least: 0, (ages, days) => ages.RefuseAfterDays = days);
    }

    public bool NeverHolds
    {
        get => Ages is { RefuseAfterDays: null };
        set => SetAges(ages => ages.RefuseAfterDays = value ? null : ages.RefuseAfterDays ?? UsualAges.RefuseAfterDays);
    }

    private static string Typed(double? time) => time?.ToString("0.##", CultureInfo.InvariantCulture) ?? string.Empty;

    private void SetAge(string typed, string box, double most, double least, Action<OfflineSpec, double> set, [CallerMemberName] string name = "")
    {
        typed = typed.Trim();
        if (typed.Length == 0 && name != nameof(CheckMinutes))
        {
            // Emptied, or left empty beside Never: what it was stays, since empty says neither a time nor never.
            AgesNote = string.Empty;
            OnAgesChanged();
            return;
        }

        if (!double.TryParse(typed, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double time) || time < least || time <= 0 || time > most)
        {
            string range = string.Create(CultureInfo.InvariantCulture, $"{(least > 0 ? $"from {least}" : "above 0, up")} to {most:#,0}");
            AgesNote = $"{box} must be a number {range}{(typed.Length == 0 ? string.Empty : $", not \"{typed}\"")}.";
            OnAgesChanged();
            return;
        }

        SetAges(ages => set(ages, time));
    }

    private void SetAges(Action<OfflineSpec> set)
    {
        AgesNote = string.Empty;
        EditStation(s => set(s.Products.Offline));
        SayFacts(); // What is said of a file from Larder goes by these times.
        ShowSections();
    }

    private void OnAgesChanged()
    {
        foreach (string p in new[] { nameof(CheckMinutes), nameof(WarnAfterHours), nameof(NeverWarns), nameof(HoldAfterDays), nameof(NeverHolds) })
        {
            OnPropertyChanged(p);
        }
    }

    /// <summary>What the part says in the line it is folded to.</summary>
    private static string AgesLine(OfflineSpec ages)
    {
        string warns = ages.WarnAfterHours is { } hours ? $"A warning after {Times(hours, "hour")}" : "Never a warning";
        string holds = ages.RefuseAfterDays is { } days ? $"no labels after {Times(days, "day")}" : "labels never held";
        return $"Read every {Times(ages.CheckMinutes, "minute")}. {warns}, and {holds}.";

        static string Times(double count, string unit) => $"{Typed(count)} {unit}{(count == 1 ? string.Empty : "s")}";
    }
}
