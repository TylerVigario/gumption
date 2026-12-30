using System.Windows;
using System.Windows.Controls;
using Gumption.Station.ViewModels;

namespace Gumption.Station;

/// <summary>Which column gives each field: the product list's, and the item values' beside it (D72).</summary>
public partial class ColumnsPanel : UserControl
{
    public static readonly DependencyProperty StackedProperty = DependencyProperty.Register(
        nameof(Stacked), typeof(bool), typeof(ColumnsPanel), new PropertyMetadata(false));

    public static readonly DependencyProperty FieldWidthProperty = DependencyProperty.Register(
        nameof(FieldWidth), typeof(GridLength), typeof(ColumnsPanel), new PropertyMetadata(new GridLength(FieldRoom)));

    /// <summary>What a field's name is given at 100%: <c>noIngredientList</c> on one line, and the one longer, <c>netQuantityMinHeight</c>, on two.</summary>
    private const double FieldRoom = 120;

    /// <summary>With less room than this, a field's name and its two choices do not fit side by side.</summary>
    private const double SideBySideRoom = 430;

    public ColumnsPanel()
    {
        InitializeComponent();
        SizeChanged += (_, _) => Arrange();
        TextSize.Rearranges(this, Arrange);
    }

    /// <summary>Whether a field's choices are under its name rather than beside it.</summary>
    public bool Stacked
    {
        get => (bool)GetValue(StackedProperty);
        set => SetValue(StackedProperty, value);
    }

    /// <summary>The width of the fields' names, the same in every row.</summary>
    public GridLength FieldWidth
    {
        get => (GridLength)GetValue(FieldWidthProperty);
        set => SetValue(FieldWidthProperty, value);
    }

    private void Arrange()
    {
        if (ActualWidth > 0)
        {
            Stacked = TextSize.Room(ActualWidth) < SideBySideRoom;
            FieldWidth = new GridLength(FieldRoom * TextSize.Of(15) / 15);
        }
    }

    /// <summary>
    /// The button goes once it is pressed, so the keyboard goes on to the item number's
    /// choice, which has what was chosen, and not to the top of the page.
    /// </summary>
    private void OnUseItemNumberColumn(object sender, RoutedEventArgs e)
    {
        if (sender is Button { IsKeyboardFocused: true }
            && Rows.Items.OfType<FieldRow>().FirstOrDefault(r => r.Values?.Field == Data.ItemValueTable.ItemNumber) is { } row
            && Rows.ItemContainerGenerator.ContainerFromItem(row) is ContentPresenter { ContentTemplate: { } template } shown)
        {
            (template.FindName("ValuesBox", shown) as ComboBox)?.Focus();
        }
    }
}
