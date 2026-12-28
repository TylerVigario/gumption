using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Threading;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>Searching the station's list, with the list on a screen: it answers when it is emptied and filled (D59).</summary>
public sealed class SearchTests
{
    private static void OnScreen(Func<MainViewModel, ListBox, Task> test) => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        MainViewModel view = TestStation.Starter(temp.File("station"), temp.File("site")).View;
        view.Initialize();
        using var source = new HwndSource(new HwndSourceParameters("search") { Width = 300, Height = 300 });
        var list = new ListBox { DataContext = view };
        list.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(nameof(MainViewModel.VisibleProducts)));
        list.SetBinding(Selector.SelectedItemProperty, new Binding(nameof(MainViewModel.SelectedProduct)) { Mode = BindingMode.TwoWay });
        source.RootVisual = new Grid { Children = { list } };
        await Settled(list);
        await test(view, list);
    });

    private static async Task Settled(ListBox list) => await list.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);

    /// <summary>
    /// The quantity went back to 1, and a lot was lost, when the search changed after a product
    /// was chosen: the list, emptied to be filled again, had chosen nothing for a moment.
    /// </summary>
    [Fact]
    public void AProductStillListedKeepsWhatWasEntered() => OnScreen(async (view, list) =>
    {
        ProductRow chosen = view.VisibleProducts[1];
        view.SearchText = chosen.Code;
        list.SelectedItem = chosen;
        Assert.Same(chosen, view.SelectedProduct);
        view.Quantity = "12";

        view.ClearSearchCommand.Execute(null);
        await Settled(list);
        Assert.Same(chosen, view.SelectedProduct);
        Assert.Same(chosen, list.SelectedItem);
        Assert.Equal("12", view.Quantity);
    });

    [Fact]
    public void AProductNoLongerListedIsNotChosen() => OnScreen(async (view, list) =>
    {
        list.SelectedItem = view.VisibleProducts[1];
        view.Quantity = "12";
        view.SearchText = view.VisibleProducts[0].Code;
        await Settled(list);
        Assert.Null(view.SelectedProduct);
        Assert.Null(list.SelectedItem);
        Assert.Equal("1", view.Quantity);
        Assert.Empty(view.PreviewText);
    });
}
