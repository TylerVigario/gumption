using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Gumption.Station;

/// <summary>What else this computer's list shows of each product (D76).</summary>
public partial class ListColumnsPanel : UserControl
{
    public ListColumnsPanel()
    {
        InitializeComponent();
    }

    /// <summary>The keyboard goes to the first of what is here.</summary>
    internal void TakeKeyboard() => Choice.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));

    /// <summary>With nothing left to clear the button is off, and the keyboard that was on it is on nothing.</summary>
    private void OnCleared(object sender, RoutedEventArgs e)
    {
        if (Clear.IsKeyboardFocused)
        {
            Done.Focus();
        }
    }
}
