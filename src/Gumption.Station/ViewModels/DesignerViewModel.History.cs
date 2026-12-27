using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;
using Gumption.Configuration;
using Gumption.Data;
using Gumption.Rendering;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Gumption.Station.ViewModels;

/// <summary>Undo and Redo (D43), and the designs as they were before (D44).</summary>
public sealed partial class DesignerViewModel
{
    private readonly DesignHistory _history = new();

    /// <summary>More than none while a command is part way through a change, so it is one step to undo.</summary>
    private int _changing;

    /// <summary>
    /// Whether there is a change to undo. The button is shown dimmed without one but still
    /// works, as Save does: a field being typed in hands its text on only when a tap takes
    /// the keyboard from it, and a disabled button does not.
    /// </summary>
    [ObservableProperty]
    public partial bool CanUndo { get; set; }

    [ObservableProperty]
    public partial bool CanRedo { get; set; }

    /// <summary>What Undo would undo, for its tooltip and a screen reader.</summary>
    [ObservableProperty]
    public partial string UndoHint { get; set; } = NothingToUndo;

    [ObservableProperty]
    public partial string RedoHint { get; set; } = NothingToRedo;

    private const string NothingToUndo = "Nothing to undo";
    private const string NothingToRedo = "Nothing to redo";

    [RelayCommand]
    private void Undo()
    {
        Record();
        if (_history.ToUndo is not { } step)
        {
            Status = "Nothing to undo: no design has been changed since they were opened.";
            return;
        }

        if (Removed(step.After, step.Before) is { } refused)
        {
            Status = $"Not undone: {refused}";
            return;
        }

        bool wasSaved = !IsDirty;
        _history.Undone();
        Show(step.Before, step, step.Change.ElementBefore);
        Status = $"Undid: {step.Change.What}.{NotSaved(wasSaved)}";
    }

    [RelayCommand]
    private void Redo()
    {
        Record();
        if (_history.ToRedo is not { } step)
        {
            Status = "Nothing to redo: Redo does again what Undo has just undone.";
            return;
        }

        if (Removed(step.Before, step.After) is { } refused)
        {
            Status = $"Not redone: {refused}";
            return;
        }

        bool wasSaved = !IsDirty;
        _history.Redone();
        Show(step.After, step, step.Change.Element);
        Status = $"Redid: {step.Change.What}.{NotSaved(wasSaved)}";
    }

    /// <summary>Said when what was saved is undone or redone: the stations still print what was saved.</summary>
    private string NotSaved(bool wasSaved) =>
        !wasSaved || !IsDirty ? string.Empty
        : $" That was already {(IsShared ? "published" : "saved")}, and stations print it until you {(IsShared ? "publish" : "save")} again.";

    /// <summary>Why the change cannot be made: it takes away a design a station prints, as Delete refuses to.</summary>
    private string? Removed(DesignState from, DesignState to)
    {
        foreach (TemplateSpec gone in from.Templates.Where(w => !to.Has(w.Design)).Select(w => (TemplateSpec)w.Design))
        {
            if (StationsUsing(gone.Id) is { Length: > 0 } users)
            {
                return $"\"{gone.Name}\" is printed by {string.Join(", ", users)}; change their design first.";
            }
        }

        return null;
    }

    private void StartHistory()
    {
        _history.Start(Capture());
        ShowHistory();
    }

    /// <summary>
    /// The designs may have changed: a step to undo if they have. Not while an element is
    /// being dragged, whose whole drag is one step, taken when it ends.
    /// </summary>
    private void Record(string? what = null)
    {
        if (_loading || _changing > 0 || Config is null)
        {
            return;
        }

        _history.Record(Capture(), SelectedTemplate, _clock.GetUtcNow(), what);
        ShowHistory();
    }

    /// <summary>Make <paramref name="change"/> one step to undo, whatever it does on the way.</summary>
    private void AsOneChange(Action change, string? what = null)
    {
        _changing++;
        try
        {
            change();
        }
        finally
        {
            _changing--;
        }

        Record(what);
    }

    /// <summary>The designs as they were published or saved before, to choose from (D44); null with none open.</summary>
    public EarlierVersionsViewModel? Earlier() =>
        Config is null ? null : new EarlierVersionsViewModel(this, _shared is { } shared ? shared.Follower.History() : new SavedDesigns(Config));

    /// <summary>How an earlier version would print, with the product in the preview, on the stock as it is now.</summary>
    internal (ImageSource? Picture, string Note) PictureOf(DesignVersion version)
    {
        TemplateSpec then = Read(version);
        if (Config is null || Stocks.FirstOrDefault(s => s.Id.Equals(then.StockId, StringComparison.OrdinalIgnoreCase)) is not { } stock)
        {
            return (null, $"It was on the stock \"{then.StockId}\", which is not here now. Restored, it asks for a stock on the Design tab.");
        }

        then.Stock = stock;
        try
        {
            (_, Product product, LabelRender render) = Render(then);
            int problems = render.Problems.Count();
            return (render.Bitmap?.ToBitmapSource(render.Dpi, Colors.White), problems == 0
                ? $"With {product.Name}."
                : $"With {product.Name}. It would not print now: {Counted.Of(problems, "element")} refused.");
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or IOException)
        {
            return (null, $"It cannot be drawn: {ex.Message}");
        }
    }

    private static TemplateSpec Read(DesignVersion version) => DesignStore.ReadTemplate(version.Text)!;

    /// <summary>Put a design back as it was: one change, to look at, undo or save like any other.</summary>
    internal void Restore(DesignVersion version)
    {
        string when = version.At.ToLocalTime().ToString("MMM d, yyyy, h:mm tt", CultureInfo.CurrentCulture);
        AsOneChange(
            () =>
            {
                TemplateSpec then = Read(version);
                if (Templates.FirstOrDefault(t => t.Id.Equals(then.Id, StringComparison.OrdinalIgnoreCase)) is not { } now)
                {
                    AddTemplate(then);
                    return;
                }

                string id = now.Id;
                DesignStore.Restore(now, version.Text);
                now.Id = id;
                Config!.ResolveStocks();
                MarkDirty(now);
                CollectionViewSource.GetDefaultView(Templates).Refresh();
                Select(now);
            },
            $"restore {version.Name} as of {when}");
        Status = $"Restored {version.Name} as of {when}. Stations print it once you {(IsShared ? "publish" : "save")}; Undo takes it back.";
    }

    /// <summary>Bring a design up, its elements read again if it is the one on screen.</summary>
    private void Select(TemplateSpec? design)
    {
        if (ReferenceEquals(design, SelectedTemplate))
        {
            OnSelectedTemplateChanged(design);
        }
        else
        {
            SelectedTemplate = design;
        }
    }

    private DesignState Capture() =>
        new([.. Stocks.Select(s => new WrittenDesign(s, Written(s)))], [.. Templates.Select(t => new WrittenDesign(t, Written(t)))]);

    private void ShowHistory()
    {
        CanUndo = _history.ToUndo is not null;
        CanRedo = _history.ToRedo is not null;
        UndoHint = _history.ToUndo is { } undo ? $"Undo: {undo.Change.What} (Ctrl+Z)" : NothingToUndo;
        RedoHint = _history.ToRedo is { } redo ? $"Redo: {redo.Change.What} (Ctrl+Y)" : NothingToRedo;
    }

    /// <summary>
    /// Put the designs back to <paramref name="state"/>, and bring what changed into view: a
    /// change undone out of sight looks like nothing happened, and is undone again.
    /// </summary>
    private void Show(DesignState state, DesignStep step, string? element)
    {
        TemplateSpec? current = SelectedTemplate;
        _changing++;
        try
        {
            Put(state.Stocks, Stocks, Config!.Stocks);
            Put(state.Templates, Templates, Config.Templates);
            Config.ResolveStocks();
        }
        finally
        {
            _changing--;
        }

        foreach (object design in state.Stocks.Concat(state.Templates).Select(w => w.Design))
        {
            CheckSaved(design);
        }

        // One added and undone was never saved, or its file is among the deleted.
        _dirty.RemoveWhere(d => d is TemplateSpec or StockSpec && !state.Has(d));
        UpdateDeleted();
        UpdateDirty();

        // The one changed; if it is gone, as an added one undone is, the one on screen before.
        TemplateSpec? shown = new[] { step.Change.Design, current, step.From }.OfType<TemplateSpec>().FirstOrDefault(Templates.Contains)
            ?? Templates.FirstOrDefault();

        CollectionViewSource.GetDefaultView(Templates).Refresh();
        CollectionViewSource.GetDefaultView(Stocks).Refresh();
        Select(shown);

        if (step.Change.Design is StockSpec stock && Stocks.Contains(stock))
        {
            SelectedStock = stock;
        }
        else if (SelectedStock is null || !Stocks.Contains(SelectedStock))
        {
            SelectedStock = Stocks.FirstOrDefault();
        }

        SelectedZone = element is null ? null : Zones.FirstOrDefault(z => z.Id == element);
        StockError = null;
        OnStockPropertiesChanged();
        OnPropertyChanged(nameof(SaveScope));
        ShowHistory();
    }

    /// <summary>Make what the screen lists and what the configuration holds as they were, each design the same object it was.</summary>
    private static void Put<T>(IReadOnlyList<WrittenDesign> state, ObservableCollection<T> listed, List<T> configured)
        where T : class
    {
        foreach (T gone in listed.Where(d => !state.Any(w => ReferenceEquals(w.Design, d))).ToList())
        {
            listed.Remove(gone);
        }

        for (int i = 0; i < state.Count; i++)
        {
            var design = (T)state[i].Design;
            if (Written(design) != state[i].Text)
            {
                DesignStore.Restore(design, state[i].Text);
            }

            if (i >= listed.Count || !ReferenceEquals(listed[i], design))
            {
                listed.Insert(i, design);
            }
        }

        configured.Clear();
        configured.AddRange(listed);
    }

    /// <summary>The files Save takes away: those of the designs read or saved here that are no longer listed.</summary>
    private void UpdateDeleted()
    {
        _pendingDeletes.Clear();
        _pendingDeletes.AddRange(NotListed().Select(SourceFile).OfType<string>());
    }

    /// <summary>
    /// The deleted designs' files are gone: one brought back by Undo has none, and is unsaved
    /// until it is saved again.
    /// </summary>
    private void ForgetDeleted()
    {
        foreach (object gone in NotListed().ToList())
        {
            _saved.Remove(gone);
            switch (gone)
            {
                case TemplateSpec t:
                    t.SourceFile = null;
                    break;
                case StockSpec s:
                    s.SourceFile = null;
                    break;
            }
        }
    }

    private IEnumerable<object> NotListed() => _saved.Keys.Where(d => d switch
    {
        TemplateSpec t => !Templates.Contains(t),
        StockSpec s => !Stocks.Contains(s),
        _ => false,
    });

    private static string? SourceFile(object design) => design switch
    {
        TemplateSpec t => t.SourceFile,
        StockSpec s => s.SourceFile,
        _ => null,
    };
}
