using System.Text.Json.Nodes;
using Gumption.Configuration;

namespace Gumption.Station.ViewModels;

/// <summary>One stock or design, and its file as Save would write it.</summary>
internal readonly record struct WrittenDesign(object Design, string Text);

/// <summary>Every stock and design as they stand, in the order the screen lists them.</summary>
internal sealed record DesignState(IReadOnlyList<WrittenDesign> Stocks, IReadOnlyList<WrittenDesign> Templates)
{
    public static DesignState Empty { get; } = new([], []);

    public bool Same(DesignState other) => Stocks.SequenceEqual(other.Stocks) && Templates.SequenceEqual(other.Templates);

    public bool Has(object design) => Stocks.Concat(Templates).Any(w => ReferenceEquals(w.Design, design));
}

/// <summary>What a change did, read from the designs before and after it.</summary>
/// <param name="What">In words, such as <c>move "price" in Shelf tag</c>.</param>
/// <param name="Design">The stock or design changed.</param>
/// <param name="Element">The element changed, by its id after the change; null if it was not one element.</param>
/// <param name="ElementBefore">The element changed, by its id before the change.</param>
/// <param name="Placed">Whether it only moved or resized the element.</param>
internal sealed record DesignChange(string What, object? Design, string? Element = null, string? ElementBefore = null, bool Placed = false)
{
    private static readonly string[] Position = ["x", "y"];
    private static readonly string[] Size = ["width", "height"];
    private static readonly string[] Turn = ["rotate"];

    /// <summary>
    /// What was done between two states. Read from the designs, not said by each command, so
    /// a new way to change a design is undone, and named, without being told to be.
    /// </summary>
    public static DesignChange Between(DesignState before, DesignState after)
    {
        if (AddedOrDeleted(before.Templates, after.Templates, "design") is { } design)
        {
            return design;
        }

        if (AddedOrDeleted(before.Stocks, after.Stocks, "stock") is { } stock)
        {
            return stock;
        }

        // The stock first: renaming one changes the designs on it as well.
        foreach ((WrittenDesign was, WrittenDesign now) in before.Stocks.Zip(after.Stocks))
        {
            if (was.Text != now.Text)
            {
                return new DesignChange($"change the stock {Named(was)}", now.Design);
            }
        }

        foreach ((WrittenDesign was, WrittenDesign now) in before.Templates.Zip(after.Templates))
        {
            if (was.Text != now.Text)
            {
                return InDesign(was, now);
            }
        }

        return new DesignChange("change the designs", null);
    }

    private static DesignChange? AddedOrDeleted(IReadOnlyList<WrittenDesign> before, IReadOnlyList<WrittenDesign> after, string kind)
    {
        if (after.Where(a => !before.Any(b => ReferenceEquals(a.Design, b.Design))).Take(1).ToList() is [var added])
        {
            return new DesignChange($"add the {kind} {Named(added)}", added.Design);
        }

        return before.Where(b => !after.Any(a => ReferenceEquals(a.Design, b.Design))).Take(1).ToList() is [var deleted]
            ? new DesignChange($"delete the {kind} {Named(deleted)}", deleted.Design)
            : null;
    }

    private static DesignChange InDesign(WrittenDesign was, WrittenDesign now)
    {
        List<JsonObject> before = Elements(was);
        List<JsonObject> after = Elements(now);
        string design = Named(was);
        if (after.Count > before.Count)
        {
            string added = Id(after.First(a => !before.Any(b => JsonNode.DeepEquals(a, b))));
            return new DesignChange($"add \"{added}\" in {design}", now.Design, added);
        }

        if (after.Count < before.Count)
        {
            string deleted = Id(before.First(b => !after.Any(a => JsonNode.DeepEquals(a, b))));
            return new DesignChange($"delete \"{deleted}\" in {design}", now.Design, ElementBefore: deleted);
        }

        List<int> changed = [.. Enumerable.Range(0, before.Count).Where(i => !JsonNode.DeepEquals(before[i], after[i]))];
        if (changed is [int only])
        {
            string from = Id(before[only]);
            string to = Id(after[only]);
            HashSet<string> parts = Parts(before[only], after[only]);
            string did = parts.IsSubsetOf(Position) ? "move" : parts.IsSubsetOf([.. Position, .. Size]) ? "resize"
                : parts.IsSubsetOf([.. Position, .. Size, .. Turn]) ? "turn" : "change";
            return new DesignChange($"{did} \"{from}\" in {design}", now.Design, to, from, Placed: did is "move" or "resize");
        }

        return new DesignChange($"{(changed.Count > 1 ? "reorder the elements of" : "change the design")} {design}", now.Design);
    }

    private static List<JsonObject> Elements(WrittenDesign design) =>
        Read(design)["zones"] is JsonArray zones ? [.. zones.OfType<JsonObject>()] : [];

    private static HashSet<string> Parts(JsonObject before, JsonObject after) =>
        [.. before.Select(p => p.Key).Union(after.Select(p => p.Key)).Where(k => !JsonNode.DeepEquals(before[k], after[k]))];

    private static JsonObject Read(WrittenDesign design) => JsonNode.Parse(design.Text)!.AsObject();

    private static string Id(JsonObject element) => (string?)element["id"] ?? string.Empty;

    private static string Named(WrittenDesign design)
    {
        JsonObject read = Read(design);
        return (string?)read["name"] is { Length: > 0 } name ? name : Id(read);
    }
}

/// <summary>A change that can be undone.</summary>
/// <param name="From">The design on screen when it was made.</param>
internal sealed record DesignStep(DesignState Before, DesignState After, DesignChange Change, object? From, DateTimeOffset At);

/// <summary>
/// The changes made to the stocks and designs since they were opened, to undo and to do
/// again (D43). It holds each design's text, as its file has it, so everything a file keeps
/// comes back, whatever changed it. Not the stations, which are changed on another screen.
/// </summary>
internal sealed class DesignHistory
{
    /// <summary>Nudges of one element no further apart than this are one move: a held arrow is one change to a person.</summary>
    internal static readonly TimeSpan OneMove = TimeSpan.FromSeconds(1);

    private readonly Stack<DesignStep> _undo = [];
    private readonly Stack<DesignStep> _redo = [];
    private DesignState _now = DesignState.Empty;
    private bool _mayJoin;

    public DesignStep? ToUndo => _undo.TryPeek(out DesignStep? step) ? step : null;

    public DesignStep? ToRedo => _redo.TryPeek(out DesignStep? step) ? step : null;

    /// <summary>The designs were opened: nothing before this is undone.</summary>
    public void Start(DesignState now)
    {
        _undo.Clear();
        _redo.Clear();
        _now = now;
        _mayJoin = false;
    }

    /// <summary>
    /// The designs as they stand after a change; nothing happens if they are as they were.
    /// <paramref name="what"/> says what it was where the difference alone would not.
    /// </summary>
    public void Record(DesignState now, object? from, DateTimeOffset at, string? what = null)
    {
        if (now.Same(_now))
        {
            return;
        }

        DesignChange change = DesignChange.Between(_now, now);
        var step = new DesignStep(_now, now, what is null ? change : new DesignChange(what, change.Design), from, at);
        _now = now;
        _redo.Clear();
        if (_mayJoin && ToUndo is { Change.Placed: true } last && step.Change.Placed
            && ReferenceEquals(last.Change.Design, step.Change.Design) && last.Change.What == step.Change.What
            && at - last.At <= OneMove)
        {
            _undo.Pop();
            if (last.Before.Same(now))
            {
                return;
            }

            step = step with { Before = last.Before, From = last.From };
        }

        _undo.Push(step);
        _mayJoin = true;
    }

    public void Undone()
    {
        DesignStep step = _undo.Pop();
        _redo.Push(step);
        _now = step.Before;
        _mayJoin = false;
    }

    public void Redone()
    {
        DesignStep step = _redo.Pop();
        _undo.Push(step);
        _now = step.After;
        _mayJoin = false;
    }
}
