using Gumption.Configuration;
using Gumption.Data;
using Gumption.Rendering;

namespace Gumption.Station.ViewModels;

/// <summary>
/// What staff have picked, kept while the station reads newer designs or a changed list under
/// it (D64). Nobody asked for that load, so nothing they did is undone by it: the product,
/// how many, what they entered, the day and where the keyboard is all stay, and the label is
/// drawn again as it now prints. What cannot stay as it was is let go, never altered.
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>What is on the screen just before the station is shown again.</summary>
    /// <param name="Station">The station it was picked at: another's product by the same number is another product.</param>
    /// <param name="Design">The design staff chose in place of the product's own; null while it is the product's own.</param>
    /// <param name="Line">The run's label it is, if it is one.</param>
    private sealed record Pick(ProductRow Row, string Station, string? Design, DateOnly Packed, RunLine? Line);

    /// <summary>The station whose products the screen shows.</summary>
    private string? _stationShown;

    /// <summary>The design the product on the screen prints on unless staff choose another.</summary>
    private string? _ownDesign;

    /// <summary>Whether the lists behind the screen are being replaced, which chooses nothing for a moment.</summary>
    private bool _swapping;

    /// <summary>The label as the screen has it; null while it is being drawn.</summary>
    private LabelRender? _drawn;

    /// <summary>The label as it was before the station was read again under it, for the next one drawn to be held against.</summary>
    private LabelRender? _keptPick;

    /// <summary>What the last print had said when it ended.</summary>
    private string? _printSaid;

    private Pick? Picked() =>
        SelectedProduct is { } row && SelectedTemplate is { } design && _stationShown is { } station && Today == _today
            ? new Pick(row, station, _shown is not null || design.Id != _ownDesign ? design.Id : null, DateOnly.FromDateTime(PackDate), _shown)
            : null;

    /// <summary>The products as just read, each in the row it had, so that the list on the screen does not move under a finger.</summary>
    private List<ProductRow> RowsRenewed()
    {
        var rows = new Dictionary<string, ProductRow>(StringComparer.OrdinalIgnoreCase);
        foreach (ProductRow row in _all)
        {
            rows.TryAdd(row.Code, row);
        }

        return [.. _session.Products.Select(p => rows.Remove(p.Code, out ProductRow? row) ? row.Renewed(p) : new ProductRow(p))];
    }

    /// <summary>Puts <paramref name="pick"/> on the screen as it now prints, or lets it go when it can no longer be what it was.</summary>
    private void Keep(Pick? pick)
    {
        if (pick is null)
        {
            SelectedProduct = null;
            return;
        }

        TemplateSpec? design = pick.Design is { } chosen ? _session.Config!.FindTemplate(chosen) : TemplateSelection.For(_session.Config!, _session.Station!, pick.Row.Product);
        bool stays = pick.Station == _session.Station!.Id
            && SelectedProduct == pick.Row
            && design is not null
            && PackDays.Any(d => d.Date == pick.Packed)
            && (pick.Line is null || Run.Contains(pick.Line));
        if (!stays)
        {
            SelectedProduct = null;
            return;
        }

        _ownDesign = TemplateSelection.For(_session.Config!, _session.Station!, pick.Row.Product).Id;
        _showingDays = true; // A label of the run may be dated another day than the batch.
        SelectedPackDay = PackDays.First(d => d.Date == pick.Packed);
        _showingDays = false;
        SayPackDay();
        _shown = pick.Line;
        _keptPick = _drawn;
        _swapping = true;
        SelectedTemplate = design;
        _swapping = false;
        _ = RefreshPreviewAsync();
    }

    /// <summary>
    /// How many dots of two drawings of one label may differ with nothing changed: on some
    /// computers one or two do, at a letter's edge. What it says is compared as words.
    /// </summary>
    internal const int SameLabelDots = 16;

    /// <summary>
    /// Says so when the label staff were looking at is not the one they would now print. By
    /// what it says and how it looks, so that a change to some other product or design says
    /// nothing here.
    /// </summary>
    private void SayIfChanged(ProductRow row, LabelRender? before, LabelRender now)
    {
        if (before is not null && SelectedProduct == row && !SameLabel(before, now))
        {
            string changed = $"{row.NameAndSize}: this label just changed. Look at it again before printing";
            StatusMessage = StatusMessage == _printSaid ? $"{StatusMessage}. {changed}" : changed;
        }
    }

    private static bool SameLabel(LabelRender before, LabelRender now) =>
        before.Words == now.Words
        && before.Bitmap is { } was && now.Bitmap is { } drawn
        && was.Width == drawn.Width && was.Height == drawn.Height
        && was.DotsApart(drawn) <= SameLabelDots;
}
