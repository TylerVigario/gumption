using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Gumption.Configuration;
using Gumption.Rendering;

namespace Gumption.Station.ViewModels;

/// <summary>How many products have a mark, as the status bar shows it.</summary>
public sealed partial class StatusCount(PreflightStatus status, int count) : ObservableObject
{
    public PreflightStatus Status { get; } = status;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Text))]
    public partial int Count { get; set; } = count;

    public string Text => $"{Count.ToString(CultureInfo.InvariantCulture)} {Status switch
    {
        PreflightStatus.Ok => "ok",
        PreflightStatus.Review => "to check",
        _ => "cannot print",
    }}";

    /// <summary>What a screen reader, or UI automation, calls it.</summary>
    public override string ToString() => Text;
}

/// <summary>
/// What each product's mark in the list is for (D78): the label that picking it brings up. That
/// is on its usual design, or on another chosen for it, while that label is on the screen or
/// ticked.
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>The products whose usual designs have been checked; null until they have.</summary>
    private List<ProductRow>? _checked;

    /// <summary>What was found of products on designs that are not their usual ones, and null for one being checked, since the list was last read.</summary>
    private Dictionary<(ProductRow Row, string Design), PreflightStatus?> _onOthers = [];

    /// <summary>The design the picked product prints on unless staff choose another; null while none is picked.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UsualDesignText))]
    [NotifyPropertyChangedFor(nameof(DesignHelp))]
    public partial TemplateSpec? UsualDesign { get; set; }

    /// <summary>Which design is the picked product's usual one, under the picker, while its label is on another; otherwise empty.</summary>
    public string UsualDesignText => OnAnother ? $"Usual: {UsualDesign!.Name}" : string.Empty;

    /// <summary>The same for a screen reader, which reads it alone, and is told as well when the design is the usual one.</summary>
    public string DesignHelp => OnAnother ? $"Usual design: {UsualDesign!.Name}" : UsualDesign is null ? string.Empty : "The usual design for this product";

    private bool OnAnother => UsualDesign is { } usual && SelectedTemplate is { } shown && shown.Id != usual.Id;

    /// <summary>Gives each product the mark of the label that picking it brings up, checking those not checked on that design yet.</summary>
    private void ShowMarks()
    {
        if (!_session.Ready || _checked is null || !ReferenceEquals(_checked, _all))
        {
            return; // Their usual designs are checked first, and then this again.
        }

        LabelConfig config = _session.Config!;
        StationProfile station = _session.Station!;
        Dictionary<ProductRow, TemplateSpec> others = OnOtherDesigns(config, station);
        List<(ProductRow Row, TemplateSpec Design)> toCheck = [];
        foreach (ProductRow row in _all)
        {
            if (!others.TryGetValue(row, out TemplateSpec? design))
            {
                row.Status = row.OnUsualDesign;
            }
            else if (!_onOthers.TryGetValue((row, design.Id), out PreflightStatus? found))
            {
                _onOthers.Add((row, design.Id), null);
                toCheck.Add((row, design));
            }
            else if (found is not null)
            {
                row.Status = found;
            }
        }

        CountMarks();
        if (toCheck.Count > 0)
        {
            _ = CheckOnOthersAsync(config, station, toCheck);
        }
    }

    /// <summary>The products whose label, picked, is on a design that is not their usual one: the last ticked of each, and the one on the screen.</summary>
    private Dictionary<ProductRow, TemplateSpec> OnOtherDesigns(LabelConfig config, StationProfile station)
    {
        var designs = new Dictionary<ProductRow, TemplateSpec>();
        foreach (RunLine line in Run)
        {
            if (Find(line.Code) is { } row && config.FindTemplate(line.Design) is { } design)
            {
                designs[row] = design;
            }
        }

        if (SelectedProduct is { } picked && SelectedTemplate is { } shown)
        {
            designs[picked] = shown;
        }

        return designs.Where(d => TemplateSelection.For(config, station, d.Key.Product).Id != d.Value.Id).ToDictionary();
    }

    private async Task CheckOnOthersAsync(LabelConfig config, StationProfile station, List<(ProductRow Row, TemplateSpec Design)> labels)
    {
        Dictionary<(ProductRow Row, string Design), PreflightStatus?> found = _onOthers;
        PreflightStatus[] statuses = await Task.Run(() => labels
            .Select(l => Preflight.Run(config, station, [l.Row.Product], l.Design)[0].Status)
            .ToArray());
        if (!ReferenceEquals(found, _onOthers))
        {
            return; // The list was read again meanwhile.
        }

        foreach (((ProductRow row, TemplateSpec design), PreflightStatus status) in labels.Zip(statuses))
        {
            found[(row, design.Id)] = status;
        }

        ShowMarks();
    }

    /// <summary>Counts the marks as the list has them. The counts stay where they are and change, or a screen reader would say all three at each choice of a design.</summary>
    private void CountMarks()
    {
        foreach (PreflightStatus status in Enum.GetValues<PreflightStatus>())
        {
            int count = _all.Count(r => r.Status == status);
            if (StatusCounts.FirstOrDefault(c => c.Status == status) is { } shown)
            {
                shown.Count = count;
            }
            else
            {
                StatusCounts.Add(new StatusCount(status, count));
            }
        }
    }
}
