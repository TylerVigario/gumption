using System.Windows;
using System.Windows.Controls;
using Gumption.Station.ViewModels;

namespace Gumption.Station;

/// <summary>The orders other programs left for this station (D42). Opening one fills the run, and prints nothing.</summary>
public partial class OrdersWindow : Window
{
    private readonly MainViewModel _vm;

    public OrdersWindow(Window owner, MainViewModel viewModel)
    {
        InitializeComponent();
        Owner = owner;
        MinimizesWithOwner.Apply(this);
        Width = Math.Max(MinWidth, Math.Min(Width, owner.ActualWidth));
        Height = Math.Max(MinHeight, Math.Min(Height, owner.ActualHeight));
        _vm = viewModel;
        Loaded += async (_, _) => await ShowOrdersAsync();
    }

    /// <summary>Whether one was opened, whose run is then what to look at.</summary>
    public bool Opened { get; private set; }

    private OrderListRow? Chosen => Orders.SelectedItem as OrderListRow;

    private async Task ShowOrdersAsync(string? first = null)
    {
        Again.IsEnabled = false;
        Note.Kind = NoticeKind.None;
        Note.Text = "Reading the orders...";
        try
        {
            IReadOnlyList<OrderListRow> orders = await _vm.OrdersAsync();
            Orders.ItemsSource = orders;
            Note.Text = first ?? (!_vm.IsReady ? "The station is not ready to print. Close this to see why."
                : orders.Count == 0 ? "No order is waiting."
                : "Opening one puts its products in the run, dated today. Nothing prints until you press Print there.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Orders.ItemsSource = null;
            Note.Kind = NoticeKind.Problem;
            Note.Text = $"The orders cannot be read: {ex.Message}";
        }

        Again.IsEnabled = true;
        Allow();
    }

    private void Allow()
    {
        Open.IsEnabled = Chosen is { CanOpen: true };
        Away.IsEnabled = Chosen is not null;
    }

    private void OnChosen(object sender, SelectionChangedEventArgs e) => Allow();

    private async void OnAgain(object sender, RoutedEventArgs e) => await ShowOrdersAsync();

    private async void OnOpen(object sender, RoutedEventArgs e)
    {
        if (Chosen is not { } row)
        {
            return;
        }

        Open.IsEnabled = Away.IsEnabled = false;
        string? why;
        try
        {
            why = await _vm.OpenOrderAsync(row.Name);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            why = $"{row.Name} could not be opened: {ex.Message}";
        }

        if (why is null)
        {
            Opened = true;
            Close();
            return;
        }

        await ShowOrdersAsync(why);
    }

    private async void OnAway(object sender, RoutedEventArgs e)
    {
        if (Chosen is not { } row || !ConfirmWindow.Ask(this, $"Put away {row.Name}? What it still asks for will not print. Its file is kept, in the folder called done.", "Put away", "Keep it here"))
        {
            return;
        }

        try
        {
            await _vm.PutAwayOrderAsync(row);
            await ShowOrdersAsync();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Note.Kind = NoticeKind.Problem;
            Note.Text = $"{row.Name} could not be put away: {ex.Message}";
        }
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
