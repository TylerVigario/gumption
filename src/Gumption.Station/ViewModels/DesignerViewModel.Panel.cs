using Gumption.Configuration;
using Gumption.Nutrition;
using Gumption.Typography.Rules;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Gumption.Station.ViewModels;

/// <summary>
/// The package a design's Nutrition Facts panel goes on, as far as the panel's layout rests on
/// it: the space it has for one, and how much of it can carry labeling (D85).
/// </summary>
/// <remarks>As with the package's front, what is typed is kept here until it makes a size.</remarks>
public sealed partial class DesignerViewModel
{
    /// <summary>The design the sizes typed are for, and its own as they were read from it.</summary>
    private (TemplateSpec? Design, PanelSpace? Space, PackageSurface? Surface) _panelPackageOf;

    private string _spaceWidth = string.Empty;
    private string _spaceHeight = string.Empty;
    private string _surface = string.Empty;

    /// <summary>What is wrong with the space typed, or null.</summary>
    [ObservableProperty]
    public partial string? PanelSpaceError { get; set; }

    /// <summary>What is wrong with the surface typed, or null.</summary>
    [ObservableProperty]
    public partial string? PackageSurfaceError { get; set; }

    /// <summary>Whether the design has a panel, which these sizes are for and nothing else is.</summary>
    public bool HasPanel => SelectedTemplate is { } t && PanelPackage.IsRead(t);

    /// <summary>Whether its panels may be laid out here, which is for one from Larder alone: a site's own finished panel names its layout itself.</summary>
    public bool HasPanelSpace => HasPanel && (SelectedTemplate!.PanelSpace is not null || Config!.Stations.Any(s => s.Products.Facts is { IsLarder: true }));

    public static string PackageSurfaceHelp { get; } =
        $"Give it only for a package of {Small.UpToSquareInches.Value:0} sq in or less: every side a label could go on, added up, without seals, lids or the bottom of a jar or can. Where the label goes on several sizes, give the largest.";

    private static SmallPackageRules Small => RulePack.UsFda.NutritionFacts.SmallPackages;

    public string PanelSpaceWidth { get => _spaceWidth; set => TypeSpace(ref _spaceWidth, value); }

    public string PanelSpaceHeight { get => _spaceHeight; set => TypeSpace(ref _spaceHeight, value); }

    public string PackageSurfaceText
    {
        get => _surface;
        set
        {
            value = value.Trim();
            if (value == _surface)
            {
                return;
            }

            _surface = value;
            PackageSurface? surface = null;
            string? error = null;
            if (value.Length > 0)
            {
                _ = PackageSurface.TryParse(value, out surface, out error);
            }

            PackageSurfaceError = error;
            SetPanelPackage(SelectedTemplate?.PanelSpace, surface);
        }
    }

    /// <summary>What the space given comes to, or what is still to give.</summary>
    public string PanelSpaceResult =>
        SelectedTemplate is not { } t || PanelSpaceError is not null ? string.Empty
        : t.PanelSpace is { } space ? $"A panel that does not fit {space} upright may print on its side."
        : _spaceWidth.Length + _spaceHeight.Length > 0 ? "Give both the width and the height."
        : string.Empty;

    /// <summary>What the surface given comes to.</summary>
    public string PackageSurfaceResult
    {
        get
        {
            if (SelectedTemplate?.PackageSurface is not { } surface || PackageSurfaceError is not null)
            {
                return string.Empty;
            }

            var package = new PanelPackage(surface, null);
            return package.IsSmallest ? $"Less than {Small.SmallestUnderSquareInches.Value:0} sq in: short forms may print, and the layouts for small packages."
                : package.IsSmall ? $"{Small.UpToSquareInches.Value:0} sq in or less: short forms may print, and the layouts for small packages where no other fits the package."
                : $"More than {Small.UpToSquareInches.Value:0} sq in: no short forms, and no layouts for small packages.";
        }
    }

    private void TypeSpace(ref string typed, string value)
    {
        value = value.Trim();
        if (value == typed)
        {
            return;
        }

        typed = value;
        PanelSpace? space = null;
        string? error = null;
        if (_spaceWidth.Length > 0 && _spaceHeight.Length > 0)
        {
            _ = PanelSpace.TryCreate(_spaceWidth, _spaceHeight, out space, out error);
        }
        else if (_spaceWidth + _spaceHeight is { Length: > 0 } one)
        {
            // What there is of it so far may be wrong already.
            _ = Length.TryParse(one, out _, out error);
        }

        PanelSpaceError = error;
        SetPanelPackage(space, SelectedTemplate?.PackageSurface);
    }

    private void SetPanelPackage(PanelSpace? space, PackageSurface? surface)
    {
        _panelPackageOf = (SelectedTemplate, space, surface);
        if (Equals(SelectedTemplate?.PanelSpace, space) && Equals(SelectedTemplate?.PackageSurface, surface))
        {
            OnPanelPackageChanged();
        }
        else
        {
            EditTemplate(t => (t.PanelSpace, t.PackageSurface) = (space, surface));
        }
    }

    /// <summary>Reads the sizes from the design where they are not what the boxes here made of them, as <see cref="ReadFront"/> does.</summary>
    private void ReadPanelPackage()
    {
        (PanelSpace? space, PackageSurface? surface) = (SelectedTemplate?.PanelSpace, SelectedTemplate?.PackageSurface);
        bool another = !ReferenceEquals(_panelPackageOf.Design, SelectedTemplate);
        if (another || !Equals(_panelPackageOf.Space, space))
        {
            PanelSpaceError = null;
            (_spaceWidth, _spaceHeight) = (space?.Width.ToString() ?? string.Empty, space?.Height.ToString() ?? string.Empty);
        }

        if (another || !Equals(_panelPackageOf.Surface, surface))
        {
            PackageSurfaceError = null;
            _surface = surface?.ToString() ?? string.Empty;
        }

        _panelPackageOf = (SelectedTemplate, space, surface);
        OnPanelPackageChanged();
    }

    private void OnPanelPackageChanged()
    {
        foreach (string p in new[] { nameof(HasPanel), nameof(HasPanelSpace), nameof(PanelSpaceWidth), nameof(PanelSpaceHeight), nameof(PanelSpaceResult), nameof(PackageSurfaceText), nameof(PackageSurfaceResult) })
        {
            OnPropertyChanged(p);
        }
    }
}
