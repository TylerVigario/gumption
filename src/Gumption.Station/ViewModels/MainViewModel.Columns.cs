using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Gumption.Configuration;
using Gumption.Data;
using Microsoft.Extensions.Logging;

namespace Gumption.Station.ViewModels;

/// <summary>
/// What else this computer's list shows of each product (D76), chosen beside the search by
/// whoever uses it. It only adds: what every row shows, and what the station has every list
/// show (D75), stay. So it is a matter of what to look at, and needs no PIN and no publishing.
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>The columns chosen here, in the order they were: as kept, whatever the list has now.</summary>
    private IReadOnlyList<string> _columnsKept = [];

    /// <summary>The list's columns that are worth showing, found as the choice is opened: every product is looked through for them.</summary>
    private string[] _columnsOffered = [];

    /// <summary>The columns to choose from, while the choice is open.</summary>
    public ObservableCollection<ShownColumn> ShownColumns { get; } = [];

    /// <summary>Whether the choice is open: in the place of the label and the quantity, so that the list is seen to change.</summary>
    [ObservableProperty]
    public partial bool ShowsColumns { get; set; }

    /// <summary>How many can be chosen, and what the station has the list show whatever is chosen.</summary>
    [ObservableProperty]
    public partial string ColumnsHelp { get; set; } = string.Empty;

    /// <summary>How many are chosen of how many there is room for, beside the heading, where it shows whatever is scrolled; empty when none can be.</summary>
    [ObservableProperty]
    public partial string ColumnsCount { get; set; } = string.Empty;

    /// <summary>Why no more can be chosen, or that the choice could not be kept; empty when neither is so.</summary>
    [ObservableProperty]
    public partial string ColumnsNote { get; set; } = string.Empty;

    /// <summary>The columns the station has every list show.</summary>
    private string[] ColumnsAlways => ShownFields.Always(_session.Station!.Products);

    /// <summary>Those chosen here that the list shows: not one the station shows already, nor more than there is room for.</summary>
    private string[] ColumnsChosen
    {
        get
        {
            string[] always = ColumnsAlways;
            return [.. _columnsKept.Where(c => !always.Contains(c, StringComparer.OrdinalIgnoreCase)).Take(ProductSourceSpec.MostAlsoShown - always.Length)];
        }
    }

    /// <summary>
    /// Has the rows show what was chosen here, once the station has loaded. Read from its file
    /// only as another station is shown, so that a choice that could not be kept lasts until then.
    /// </summary>
    private void TakeColumns()
    {
        if (_stationShown != _session.Station!.Id)
        {
            try
            {
                _columnsKept = _session.ChosenColumns.Load();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                _columnsKept = [];
                _logger.LogWarning(ex, "The columns chosen for the list could not be read, so it shows the station's alone");
            }
        }

        ShowColumnsInRows();
        if (ShowsColumns)
        {
            OfferColumns();
        }
    }

    private void ShowColumnsInRows()
    {
        string[] chosen = ColumnsChosen;
        foreach (ProductRow row in _all)
        {
            row.Show(chosen);
        }
    }

    [RelayCommand]
    private void ToggleColumns() => ShowsColumns = !ShowsColumns && _session.Ready;

    // The keyboard goes in the same place, and types into nothing there.
    partial void OnShowsColumnsChanged(bool value)
    {
        if (value)
        {
            ShowKeyboard = false;
            OfferColumns();
        }
    }

    partial void OnShowKeyboardChanged(bool value) => ShowsColumns &= !value;

    private void OfferColumns()
    {
        _columnsOffered = [.. ShownFields.Offered(_session.Products, _session.Station!.Products).Except(ColumnsAlways, StringComparer.OrdinalIgnoreCase)];
        ShowColumnChoice();
    }

    private void ShowColumnChoice()
    {
        string[] always = ColumnsAlways, chosen = ColumnsChosen;
        int room = ProductSourceSpec.MostAlsoShown - always.Length;
        ShownColumn.Fill(ShownColumns, _session.Products, room == 0 ? [] : _columnsOffered, chosen, chosen.Length >= room, OnColumnChosen);
        string shows = $"This station always shows {string.Join(", ", always)}";
        ColumnsHelp = room == 0
            ? $"{shows}, and there is no room for more."
            : $"{(always.Length == 0 ? string.Empty : $"{shows}. ")}Choose up to {Counted.Of(room, "more column", "more columns")} to show with each product, on this computer only. A search finds them too.";
        ColumnsCount = ShownColumns.Count == 0 ? string.Empty : $"{chosen.Length} of {room} chosen";
        ColumnsNote = room == 0 ? string.Empty
            : ShownColumns.Count == 0 ? "The list has no other column short enough to show."
            : chosen.Length >= room ? ShownColumn.FullNote
            : string.Empty;
        ClearColumnsCommand.NotifyCanExecuteChanged();
    }

    private void OnColumnChosen(ShownColumn column)
    {
        IEnumerable<string> others = ColumnsChosen.Where(c => !c.Equals(column.Field, StringComparison.OrdinalIgnoreCase));
        ChooseColumns(column.Chosen ? [.. others, column.Field] : [.. others]); // After those already chosen: shown in the order they were.
    }

    private bool CanClearColumns() => ShowsColumns && ColumnsChosen.Length > 0;

    /// <summary>Back to what the station has every list show.</summary>
    [RelayCommand(CanExecute = nameof(CanClearColumns))]
    private void ClearColumns() => ChooseColumns([]);

    private void ChooseColumns(IReadOnlyList<string> columns)
    {
        _columnsKept = columns;
        ShowColumnsInRows();
        if (SearchText.Trim().Length > 0)
        {
            OnSearchTextChanged(SearchText); // It looks in what is shown.
        }

        ShowColumnChoice();
        try
        {
            _session.ChosenColumns.Save(columns);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "The columns chosen for the list could not be kept");
            ColumnsNote = $"The list shows this until Gumption closes. It could not be kept: {ex.Message}";
        }
    }
}
