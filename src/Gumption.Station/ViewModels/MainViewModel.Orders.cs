using Gumption.Configuration;
using Gumption.Fields;
using Gumption.Printing;
using Gumption.Rendering;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;

namespace Gumption.Station.ViewModels;

/// <summary>The row of an order a label in the run came from.</summary>
public sealed record OrderRow(Order Order, int Row);

/// <summary>An order as the list of them shows it.</summary>
public sealed record OrderListRow(Order Order)
{
    public string Name => Order.Name;

    public string What => Order.Problem is not null ? "Cannot be opened"
        : $"{Counted.Of(Order.Waiting.Count, "product")}, {Counted.Of(Order.Waiting.Sum(l => l.Quantity), "label")}";

    public string Details => Order.Problem ?? $"Written {Order.Written:ddd, MMM d, h:mm tt}"
        + (Order.Lines.Count > Order.Waiting.Count ? $"; {Counted.Of(Order.Lines.Count - Order.Waiting.Count, "product")} of it printed already" : string.Empty);

    public bool CanOpen => Order.Problem is null && Order.Waiting.Count > 0;

    /// <summary>What a screen reader, or UI automation, calls the row.</summary>
    public override string ToString() => string.Join(". ", new[] { Name, What, Details }.Where(t => t.Length > 0));
}

/// <summary>
/// Orders of labels that other programs leave in a folder (D42). One waits until it is opened
/// into the run, where it is looked at, and prints with the run's own Print.
/// </summary>
public sealed partial class MainViewModel
{
    private readonly System.Windows.Threading.DispatcherTimer _ordersCheck = new() { Interval = TimeSpan.FromSeconds(15) };
    private bool _checkingOrders;
    private (string Code, OrderRow From)? _changing;

    /// <summary>Whether this station takes orders.</summary>
    [ObservableProperty]
    public partial bool TakesOrders { get; set; }

    /// <summary>Whether there is an order waiting, or a folder that cannot be read, to say so in the header.</summary>
    [ObservableProperty]
    public partial bool HasOrders { get; set; }

    [ObservableProperty]
    public partial string OrdersText { get; set; } = string.Empty;

    /// <summary>
    /// Counts the orders waiting. The folder is listed each time rather than watched: Windows
    /// may drop the notices of a change, and a share may never send them.
    /// </summary>
    internal async Task CheckOrdersAsync()
    {
        if (_checkingOrders || !_session.Ready || _session.Orders is not { } orders)
        {
            return;
        }

        _checkingOrders = true;
        string station = _session.Station!.Id;
        try
        {
            int? waiting = null;
            try
            {
                waiting = await Task.Run(() => orders.Names().Count);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (OrdersText != Unread)
                {
                    _logger.LogWarning("The orders folder cannot be read: {Problem}", ex.Message);
                }
            }

            if (_session.Ready && _session.Station!.Id == station)
            {
                ShowOrders(waiting ?? -1);
            }
        }
        finally
        {
            _checkingOrders = false;
        }
    }

    private const string Unread = "Orders: not read";

    /// <param name="waiting">How many wait, less than 0 when that cannot be known, or null before the first look.</param>
    private void ShowOrders(int? waiting)
    {
        TakesOrders = _session.Ready && _session.Orders is not null;
        HasOrders = TakesOrders && waiting is not null and not 0;
        OrdersText = waiting is null ? string.Empty : waiting < 0 ? Unread : $"Orders: {waiting}";
    }

    /// <summary>The orders waiting, oldest first. Read away from the screen, since the folder may be on a share. Throws as <see cref="OrderFolder.Load"/> does.</summary>
    public async Task<IReadOnlyList<OrderListRow>> OrdersAsync()
    {
        if (!_session.Ready || _session.Orders is not { } orders)
        {
            return [];
        }

        IReadOnlyList<Order> waiting = await Task.Run(orders.Load);
        ShowOrders(waiting.Count);
        return [.. waiting.Select(o => new OrderListRow(o))];
    }

    /// <summary>
    /// Puts what an order still waits for in the run, beginning one if there is none, and
    /// prints nothing. The file is read again, since it may have been written again. What
    /// cannot be made is left out, and said, and the order then stays until it is put away.
    /// Returns why nothing was opened, or null.
    /// </summary>
    public async Task<string?> OpenOrderAsync(string name)
    {
        if (!_session.Ready || IsBusy || _session.Orders is not { } orders)
        {
            return "The station is not ready to print";
        }

        string station = _session.Station!.Id;
        if (await Task.Run(() => orders.Read(name)) is not { } order)
        {
            return $"{name} is no longer there";
        }

        if (order.Problem is not null || !_session.Ready || _session.Station!.Id != station)
        {
            return order.Problem is { } problem ? $"{name}: {problem}" : "The station has changed";
        }

        CheckDay();
        DateOnly today = Today;
        var lines = new List<RunLine>();
        var left = new List<string>();
        int there = 0;
        foreach (OrderLine line in order.Waiting)
        {
            if (Run.Select(l => l.From).Append(_changing?.From).Any(f => f is not null && f.Row == line.Row && f.Order.Name == order.Name && f.Order.Hash == order.Hash))
            {
                there++;
                continue;
            }

            ProductRow? row = Find(line.Item);
            TemplateSpec? template = row is null ? null
                : line.Design.Length == 0 ? TemplateSelection.For(_session.Config!, _session.Station!, row.Product)
                : _session.Config!.FindTemplate(line.Design) ?? _session.Config.Templates.FirstOrDefault(t => line.Design.Equals(t.Name, StringComparison.OrdinalIgnoreCase));
            string? why = line.Problem
                ?? (row is null ? "not in the product list"
                : template is null ? $"no design is called \"{line.Design}\""
                : WeighedPackage.Is(row.Product) ? "weighed as it is packed, so print it from the station screen"
                : null);
            if (why is not null)
            {
                left.Add($"{row?.Name ?? (line.Item.Length > 0 ? line.Item : "?")} ({why})");
                continue;
            }

            lines.Add(LineOf(row!, template!, today, line.Quantity, line.Values, new OrderRow(order, line.Row)));
        }

        string leftOut = left.Count == 0 ? string.Empty
            : $"LEFT OUT of {name}: {string.Join(", ", left.Take(MostSaid))}{(left.Count > MostSaid ? $" and {left.Count - MostSaid} more" : string.Empty)}.";
        if (lines.Count == 0)
        {
            return there > 0 ? $"{name} is in the run already. {leftOut}".TrimEnd() : $"Nothing in it can print. {leftOut}";
        }

        StartRun();
        RunName = string.Empty; // Added to, it is no longer the run saved under a name.
        lines.ForEach(Insert);
        ShowRun();
        if (left.Count > 0)
        {
            RunNote = $"{leftOut} {RunNote}";
        }

        StatusMessage = $"Opened {name}: {Counted.Of(lines.Count, "product")} added to the run" + (left.Count > 0 ? $", {left.Count} left out" : string.Empty);
        _logger.LogInformation("Opened the order {Name}: {Count} products, {Left} left out", name, lines.Count, left.Count);
        return null;
    }

    /// <summary>The most products left out that are named: enough to act on, in the room there is.</summary>
    private const int MostSaid = 8;

    /// <summary>Takes an order off the list, printed or not. Throws as <see cref="OrderFolder.PutAway"/> does.</summary>
    public async Task PutAwayOrderAsync(OrderListRow row)
    {
        if (_session.Orders is { } orders)
        {
            await Task.Run(() => orders.PutAway(row.Order));
            _logger.LogInformation("Put away the order {Name}, {Count} products of it not printed", row.Name, row.Order.Waiting.Count);
        }
    }

    /// <summary>Remembers that an order's label printed. What went wrong with that is said, and is no reason to print it again.</summary>
    private async Task<string?> MarkPrintedAsync(RunLine line)
    {
        if (line.From is not { } from || _session.Orders is not { } orders)
        {
            return null;
        }

        try
        {
            await Task.Run(() => orders.MarkPrinted(from.Order, from.Row));
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            _logger.LogError(ex, "The order {Name} could not be marked as printed", from.Order.Name);
            return $"{from.Order.Name} could not be marked as printed or put away, so it may be listed again: {ex.Message}";
        }
    }
}
