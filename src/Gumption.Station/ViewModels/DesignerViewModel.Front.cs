using Gumption.Configuration;
using Gumption.Data;
using Gumption.Fields;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Gumption.Station.ViewModels;

/// <summary>
/// The front of the package a design's label goes on, and how tall that makes its net
/// quantity's letters (D79).
/// </summary>
/// <remarks>
/// What is typed is kept here until it makes a front, since a width alone is none: the design
/// has its new front once both lengths are given, and never half of one.
/// </remarks>
public sealed partial class DesignerViewModel
{
    private const string NoFront = "Not given", FlatFront = "Flat", RoundFront = "Round", FrontByArea = "By area";

    /// <summary>The design the lengths typed are for, and its front as they were read from it.</summary>
    private (TemplateSpec? Design, PackageFront? Front) _frontOf;

    private string _frontShape = NoFront;
    private string _frontAcross = string.Empty;
    private string _frontHeight = string.Empty;

    /// <summary>What is wrong with a length or an area typed, or null.</summary>
    [ObservableProperty]
    public partial string? FrontError { get; set; }

    /// <summary>How the front may be given.</summary>
    public static IReadOnlyList<string> FrontShapes { get; } = [NoFront, FlatFront, RoundFront, FrontByArea];

    public string FrontShape
    {
        get => _frontShape;
        set
        {
            // A list that is losing its items hands back null.
            if (value is null || value == _frontShape || SelectedTemplate is null)
            {
                return;
            }

            // A width is not a distance around, so only the height is still so.
            bool keepsHeight = value is FlatFront or RoundFront && _frontShape is FlatFront or RoundFront;
            _frontShape = value;
            _frontAcross = string.Empty;
            _frontHeight = keepsHeight ? _frontHeight : string.Empty;
            SetFront(null);
        }
    }

    /// <summary>A flat front's width, the distance around a round package, or an area.</summary>
    public string FrontAcross { get => _frontAcross; set => TypeFront(ref _frontAcross, value); }

    public string FrontHeight { get => _frontHeight; set => TypeFront(ref _frontHeight, value); }

    public bool FrontIsGiven => _frontShape != NoFront;

    public bool FrontHasHeight => _frontShape is FlatFront or RoundFront;

    public string FrontAcrossLabel => _frontShape switch
    {
        RoundFront => "Distance around the package",
        FrontByArea => "Package front area",
        _ => "Package front width",
    };

    public string FrontHeightLabel => _frontShape == RoundFront ? "Package body height" : "Package front height";

    public string FrontHint => _frontShape == FrontByArea ? "e.g. 54 sq in or 350 sq cm" : "e.g. 6in or 152mm";

    /// <summary>What to measure, for the shape chosen, and whose size counts.</summary>
    public string FrontHelp => _frontShape switch
    {
        NoFront when ReadsLarder => "The bigger the front of the package, the taller the letters of the net weight must be. Until its size is given here, in Larder or in a product's packageFront, they are held only to 1/16 in, and the product is marked to check.",
        FlatFront => "Measure the whole front of the bag or box, a bag's seals included: not the label. Where the label goes on several sizes, give the largest." + MeasuredInLarder,
        RoundFront => "For a can, jar or tub. Leave out the lid, and a jar's shoulder and neck. Its front is 40% of the height times the distance around. Where the label goes on several sizes, give the largest." + MeasuredInLarder,
        FrontByArea => "For any other shape: 40% of the package's whole surface, or all of a side that is plainly its front, such as the top of a round box." + MeasuredInLarder,
        _ => "The bigger the front of the package, the taller the letters of the net weight must be. Until its size is given here, or in a product's packageFront, they are held only to 1/16 in, and the product is marked to check.",
    };

    /// <summary>Whether a station of the setup reads Larder's file, which may have a package's sizes and a panel's words.</summary>
    private bool ReadsLarder => Config?.Stations.Any(s => s.Products.Facts is { IsLarder: true }) == true;

    /// <summary>Whose size counts where Larder has one of the item (D87); empty where no station reads its file.</summary>
    private string MeasuredInLarder => ReadsLarder ? " Where Larder has an item's size, that one counts. If it is larger than this one, past a limit of the law, the label is refused." : string.Empty;

    /// <summary>What the front comes to: how tall the net weight's letters must be, or what is still to give.</summary>
    public string FrontResult
    {
        get
        {
            if (SelectedTemplate is not { } t || !FrontIsGiven || FrontError is not null)
            {
                return string.Empty;
            }

            if (t.PackageFront is not { } front)
            {
                return FrontHasHeight ? "Give both lengths." : "Give the area.";
            }

            return LetterMinimum.ReadsFront(t)
                ? $"A front of {front.AreaText}: the net weight's letters are at least {LetterMinimum.FractionOn(front)} in tall (21 CFR 101.7(i))."
                : "No regulated element of this design prints a net weight or count, so this does nothing.";
        }
    }

    /// <summary>What the package's front asks of an element's letters, for beside the least height the element has of its own; empty for one it does not reach.</summary>
    private static string LetterNote(ZoneSpec zone, TemplateSpec template, Product product)
    {
        if (!zone.Regulated || !NetQuantity.MayPrintNetQuantity(zone, template))
        {
            return string.Empty;
        }

        return LetterMinimum.For(zone, template, product, out _) switch
        {
            { Front: { } front } => $"At least {LetterMinimum.FractionOn(front)} in for this product: the front of its package is {front.AreaText}{(product.OfLarder?.Package?.FrontSquareInches is null ? string.Empty : ", as Larder has it")} (21 CFR 101.7(i)).",
            { IsSaid: false } => "A net weight's letters depend on the size of the package's front, which nothing gives yet: see the Design tab.",
            _ => string.Empty,
        };
    }

    private void TypeFront(ref string typed, string value)
    {
        value = value.Trim();
        if (value == typed)
        {
            // A box left as it was: what is wrong with the other one still is.
            return;
        }

        typed = value;
        PackageFrontShape shape = _frontShape switch
        {
            RoundFront => PackageFrontShape.Round,
            FrontByArea => PackageFrontShape.Area,
            _ => PackageFrontShape.Flat,
        };
        if (_frontAcross.Length == 0 || (FrontHasHeight && _frontHeight.Length == 0))
        {
            // What there is of it so far may be wrong already.
            string given = _frontAcross + _frontHeight;
            SetFront(null, FrontHasHeight && given.Length > 0 && !Length.TryParse(given, out _, out string? wrong) ? wrong : null);
        }
        else if (PackageFront.TryCreate(shape, _frontAcross, _frontHeight, out PackageFront? front, out string? error))
        {
            SetFront(front);
        }
        else
        {
            // Not the front before, which is not what the boxes say.
            SetFront(null, error);
        }
    }

    private void SetFront(PackageFront? front, string? error = null)
    {
        FrontError = error;
        _frontOf = (SelectedTemplate, front);
        if (Equals(SelectedTemplate?.PackageFront, front))
        {
            OnFrontChanged();
        }
        else
        {
            EditTemplate(t => t.PackageFront = front);
        }
    }

    /// <summary>
    /// Reads the front from the design where it is not what the boxes here made of it: another
    /// design was opened, or a change was undone. What is half typed is otherwise left alone.
    /// </summary>
    private void ReadFront()
    {
        PackageFront? front = SelectedTemplate?.PackageFront;
        if (!ReferenceEquals(_frontOf.Design, SelectedTemplate) || !Equals(_frontOf.Front, front))
        {
            _frontOf = (SelectedTemplate, front);
            FrontError = null;
            (_frontShape, _frontAcross, _frontHeight) = front?.Shape switch
            {
                PackageFrontShape.Flat => (FlatFront, front.Across.ToString(), front.Height.ToString()),
                PackageFrontShape.Round => (RoundFront, front.Across.ToString(), front.Height.ToString()),
                PackageFrontShape.Area => (FrontByArea, front.AreaAsWritten, string.Empty),
                _ => (NoFront, string.Empty, string.Empty),
            };
        }

        OnFrontChanged();
    }

    private void OnFrontChanged()
    {
        foreach (string p in new[]
        {
            nameof(FrontShape), nameof(FrontAcross), nameof(FrontHeight), nameof(FrontIsGiven), nameof(FrontHasHeight),
            nameof(FrontAcrossLabel), nameof(FrontHeightLabel), nameof(FrontHint), nameof(FrontHelp), nameof(FrontResult),
        })
        {
            OnPropertyChanged(p);
        }
    }
}
