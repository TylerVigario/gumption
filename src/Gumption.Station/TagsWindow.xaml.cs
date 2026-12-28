using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Gumption.Configuration;
using Gumption.Station.ViewModels;

namespace Gumption.Station;

/// <summary>Shelf tags showing an old price (D29). It fills a run and prints nothing itself.</summary>
public partial class TagsWindow : Window
{
    private readonly MainViewModel _vm;
    private TagCheck _check = new([], []);

    public TagsWindow(Window owner, MainViewModel viewModel)
    {
        InitializeComponent();
        Owner = owner;
        MinimizesWithOwner.Apply(this);
        Width = Math.Max(MinWidth, Math.Min(Width, owner.ActualWidth));
        Height = Math.Max(MinHeight, Math.Min(Height, owner.ActualHeight));
        _vm = viewModel;
        Loaded += async (_, _) => await StartAsync();
    }

    /// <summary>Whether tags were put in the run, which is then what to look at.</summary>
    public bool Added { get; private set; }

    private async Task StartAsync()
    {
        if (!_vm.KeepsPrintLog)
        {
            Note.Text = "This station keeps no print log, which is where the price on each tag is remembered. Its printLog setting names one.";
            return;
        }

        // First, since what it reads may change the products and the designs.
        Note.Kind = NoticeKind.None;
        Note.Text = "Reading the product list...";
        ListRead read = await _vm.ReadListAsync();
        AsOf.Kind = read.Current ? NoticeKind.None : NoticeKind.Caution;
        AsOf.Text = read.Text;

        IReadOnlyList<TemplateSpec> designs = _vm.TagDesigns;
        Note.Text = _vm.IsReady ? "No design here is a shelf tag: one that prints the price, and no date or anything staff enter." : string.Empty;
        Designs.Visibility = designs.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        Designs.ItemsSource = designs;
        Designs.SelectedIndex = designs.Count > 0 ? 0 : -1; // Compares its tags.
    }

    private async void OnDesign(object sender, SelectionChangedEventArgs e) => await CheckAsync();

    private async Task CheckAsync()
    {
        if (Designs.SelectedItem is not TemplateSpec design)
        {
            return;
        }

        Note.Kind = NoticeKind.None;
        Note.Text = "Comparing prices with the print log...";
        Show(new TagCheck([], []));
        try
        {
            TagCheck check = await _vm.CheckTagsAsync(design);
            if (!ReferenceEquals(design, Designs.SelectedItem))
            {
                return;
            }

            Show(check);
            Note.Text = (check.Changed.Count == 0 ? "No tag printed here shows an old price." : $"{Counted.Of(check.Changed.Count, "tag shows", "tags show")} a price the product list no longer has.")
                + (check.Unknown.Count == 0 ? string.Empty : $" {Counted.Of(check.Unknown.Count, "product has", "products have")} no {design.Name} in the print log, so an old price on one would not be listed.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Note.Kind = NoticeKind.Problem;
            Note.Text = $"The print log cannot be read: {ex.Message}";
        }
    }

    private void Show(TagCheck check)
    {
        _check = check;
        Tags.ItemsSource = check.Changed;
        AddAll.IsEnabled = check.Changed.Count > 0;
        Right.Visibility = check.Unknown.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnChosen(object sender, SelectionChangedEventArgs e) => AddOne.IsEnabled = Tags.SelectedItem is TagRow;

    private void OnAddAll(object sender, RoutedEventArgs e) => Add(_check.Changed);

    private void OnAddOne(object sender, RoutedEventArgs e)
    {
        if (Tags.SelectedItem is TagRow tag)
        {
            Add([tag]);
        }
    }

    private void Add(IReadOnlyList<TagRow> tags)
    {
        if (Designs.SelectedItem is TemplateSpec design)
        {
            _vm.AddTagsToRun(design, tags);
            Added = true;
            Close();
        }
    }

    private async void OnRight(object sender, RoutedEventArgs e)
    {
        if (Designs.SelectedItem is not TemplateSpec design ||
            !ConfirmWindow.Ask(this, $"Do the tags on the shelf show today's prices? The {Counted.Of(_check.Unknown.Count, "product")} with no tag in the print log will be counted as right, and listed here once a price changes.", "They are right", "Not sure"))
        {
            return;
        }

        try
        {
            _vm.CountTagsOnShelf(design, _check.Unknown);
            await CheckAsync();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Note.Kind = NoticeKind.Problem;
            Note.Text = $"The print log cannot be written: {ex.Message}";
        }
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
