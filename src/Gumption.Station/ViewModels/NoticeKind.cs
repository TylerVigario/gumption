namespace Gumption.Station.ViewModels;

/// <summary>What a message on a screen asks of a person, which its mark and its color say as well as its words (D63).</summary>
public enum NoticeKind
{
    /// <summary>Nothing: it only tells.</summary>
    None,

    /// <summary>Nothing: what it is about is as it should be.</summary>
    Good,

    /// <summary>To finish what is not finished. Nothing is wrong, so it is not shown as if something were.</summary>
    Waiting,

    /// <summary>A look: it stops nothing.</summary>
    Caution,

    /// <summary>To put it right: it stops something.</summary>
    Problem,
}
