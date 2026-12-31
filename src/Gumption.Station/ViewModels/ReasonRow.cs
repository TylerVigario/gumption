using CommunityToolkit.Mvvm.ComponentModel;
using Gumption.Data;
using Gumption.Rendering;

namespace Gumption.Station.ViewModels;

/// <summary>A reason that products need a look or cannot print on a design, which opens to those products (D58).</summary>
public sealed partial class ReasonRow : ObservableObject
{
    /// <summary>The most products listed under one reason: what is wrong is seen in a few, and the count says how many there are.</summary>
    public const int MostListed = 100;

    private readonly Action<ReasonRow, FoundProduct> _show;

    public ReasonRow(PreflightReason reason, Action<ReasonRow, FoundProduct> show)
    {
        ArgumentNullException.ThrowIfNull(reason);
        _show = show;
        Status = reason.Status;
        Brief = reason.Brief;
        Count = Counted.Of(reason.Products.Count, "product");

        // Said once if it is the same of them all, and beside each if it has figures of its own.
        bool same = reason.Products.All(p => p.Finding == reason.Products[0].Finding);
        InFull = same && reason.Products[0].Finding != Brief ? reason.Products[0].Finding : null;
        Products = [.. reason.Products.Take(MostListed).Select(p => new FoundProduct(p.Product, same ? null : p.Finding))];
        More = reason.Products.Count > MostListed ? $"and {reason.Products.Count - MostListed} more" : null;
    }

    public PreflightStatus Status { get; }

    public string Brief { get; }

    public string Count { get; }

    /// <summary>The whole finding, with the rule and what to do; null when the brief is all of it, or each product has its own.</summary>
    public string? InFull { get; }

    public IReadOnlyList<FoundProduct> Products { get; }

    /// <summary>How many products are not listed; null when all are.</summary>
    public string? More { get; }

    /// <summary>The product chosen from this list, which the preview shows.</summary>
    [ObservableProperty]
    public partial FoundProduct? Shown { get; set; }

    partial void OnShownChanged(FoundProduct? value)
    {
        if (value is not null)
        {
            _show(this, value);
        }
    }

    public override string ToString() => $"{(Status == PreflightStatus.Blocked ? "Cannot print" : "To review")}: {Brief}, {Count}";
}

/// <summary>A product under a reason, with the finding in full where it is not the same for all of them.</summary>
public sealed record FoundProduct(Product Product, string? Finding)
{
    public string Name => $"{Product.Code}  {Product.NameAndSize}";

    public override string ToString() => Finding is null ? Name : $"{Name}: {Finding}";
}
