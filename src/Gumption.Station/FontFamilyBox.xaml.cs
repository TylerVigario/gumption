using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Gumption.Station.ViewModels;

namespace Gumption.Station;

/// <summary>
/// A font family found or typed. While the field is in use, the list under it shows the
/// families that match what is typed (<see cref="FontSearch"/>), the best match marked. A
/// tap on one chooses it, and so does Enter, on the keyboard or on screen, the one marked;
/// Up and Down move the mark. With none found, Enter keeps what is typed, and leaving the
/// field always does, so a font this computer does not have can still be named, for a
/// station that has it, as the drop-down this replaced allowed. The family is handed on
/// then, never letter by letter, so a search typed on the way to a family does not redraw
/// the label as a face it is not, nor change the design.
/// </summary>
public partial class FontFamilyBox : UserControl
{
    public static readonly DependencyProperty FamilyProperty = DependencyProperty.Register(
        nameof(Family),
        typeof(string),
        typeof(FontFamilyBox),
        new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

    public static readonly DependencyProperty FamiliesProperty = DependencyProperty.Register(
        nameof(Families),
        typeof(IReadOnlyList<string>),
        typeof(FontFamilyBox),
        new PropertyMetadata(Array.Empty<string>(), (box, _) => ((FontFamilyBox)box).OnFamiliesChanged()));

    public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(
        nameof(Label),
        typeof(string),
        typeof(FontFamilyBox),
        new PropertyMetadata(string.Empty));

    /// <summary>True while this control changes the field or the list itself, which no one typed or tapped.</summary>
    private bool _quiet;

    public FontFamilyBox()
    {
        InitializeComponent();

        // Leaving for another field or button enters what is typed, as leaving any field does.
        // A tap on the list stays in this control; and with another program switched to,
        // focus goes nowhere, and what is typed waits, as any field's text does.
        LostKeyboardFocus += (_, e) =>
        {
            if (e.NewFocus is DependencyObject next && !(next is Visual visual && IsAncestorOf(visual)))
            {
                Enter();
            }
        };

        // The on-screen keyboard brings the field into view above it: bring the list with it,
        // or the families found are left under the keyboard.
        RequestBringIntoView += (_, e) =>
        {
            if (IsOpen && ReferenceEquals(e.TargetObject, Typed))
            {
                e.Handled = true;
                BringIntoView();
            }
        };
    }

    /// <summary>The family the face names.</summary>
    public string Family
    {
        get => (string)GetValue(FamilyProperty);
        set => SetValue(FamilyProperty, value);
    }

    /// <summary>The families there are to choose from, in the order to list them.</summary>
    public IReadOnlyList<string> Families
    {
        get => (IReadOnlyList<string>)GetValue(FamiliesProperty);
        set => SetValue(FamiliesProperty, value);
    }

    /// <summary>The field's name for a screen reader: the label shown beside it.</summary>
    public string Label
    {
        get => (string)GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    private bool IsOpen => Found.Visibility == Visibility.Visible || NoneFound.Visibility == Visibility.Visible;

    /// <summary>The field taken: what is in it is selected, so what is typed replaces it, and the list is shown.</summary>
    private void OnFocused(object sender, KeyboardFocusChangedEventArgs e)
    {
        Typed.SelectAll();
        Show();
    }

    /// <summary>
    /// A press on the field when it is not in use takes it without placing the caret, which
    /// would undo the selection that lets typing replace the name.
    /// </summary>
    private void OnPress(object sender, MouseButtonEventArgs e)
    {
        if (!Typed.IsKeyboardFocusWithin)
        {
            Typed.Focus();
            e.Handled = true;
        }
    }

    private void OnTyped(object sender, TextChangedEventArgs e)
    {
        if (!_quiet && Typed.IsKeyboardFocused)
        {
            Show();
        }
    }

    private void OnFamiliesChanged()
    {
        if (IsOpen)
        {
            Show();
        }
    }

    /// <summary>
    /// Up and Down move the mark along the list, and Enter chooses the family marked; with
    /// none, it keeps what is typed. Esc puts back the family the face has.
    /// </summary>
    private void OnKey(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Down or Key.Up when IsOpen && Found.Items.Count > 0:
                int step = e.Key == Key.Down ? 1 : -1;
                _quiet = true;
                Found.SelectedIndex = Math.Clamp(Found.SelectedIndex + step, 0, Found.Items.Count - 1);
                _quiet = false;
                Found.ScrollIntoView(Found.SelectedItem);
                break;
            case Key.Enter when IsOpen && Found.SelectedItem is string family:
                Choose(family);
                break;
            case Key.Enter:
                Enter();
                break;
            case Key.Escape when IsOpen:
                _quiet = true;
                Typed.Text = Family;
                _quiet = false;
                Typed.SelectAll();
                Close();
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    /// <summary>A family tapped, or clicked, in the list.</summary>
    private void OnPicked(object sender, SelectionChangedEventArgs e)
    {
        if (!_quiet && Found.SelectedItem is string family)
        {
            Choose(family);
        }
    }

    /// <summary>A tap on the family already marked, which changes no selection, chooses it too.</summary>
    private void OnReleased(object sender, MouseButtonEventArgs e)
    {
        if (ItemsControl.ContainerFromElement(Found, (DependencyObject)e.OriginalSource) is ListBoxItem { IsSelected: true, Content: string family })
        {
            Choose(family);
        }
    }

    /// <summary>The list's work is done once the family is handed on, whoever handed it: Enter, the on-screen keyboard's Enter, or Save.</summary>
    private void OnEntered(object? sender, DataTransferEventArgs e) => Close();

    private void Show()
    {
        IReadOnlyList<string> found = FontSearch.Find(Families, Typed.Text, Family);

        int marked = FontSearch.Marked(found, Typed.Text, Family);

        _quiet = true;
        Found.ItemsSource = found;
        Found.SelectedIndex = marked;
        _quiet = false;

        Found.Visibility = found.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        NoneFound.Text = $"No font here has \u201C{Typed.Text.Trim()}\u201D in its name. Enter keeps it as typed, for a computer that has it.";
        NoneFound.Visibility = found.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
        if (marked >= 0)
        {
            Found.ScrollIntoView(found[marked]);
        }
        else if (found.Count > 0)
        {
            Found.ScrollIntoView(found[0]);
        }

        // On a short screen, with the on-screen keyboard up, the list may open below the
        // panel's edge: bring the field and the list into view together.
        Dispatcher.BeginInvoke(() => BringIntoView(), DispatcherPriority.Loaded);
    }

    private void Close()
    {
        Found.Visibility = Visibility.Collapsed;
        NoneFound.Visibility = Visibility.Collapsed;
    }

    private void Choose(string family)
    {
        _quiet = true;
        Typed.Text = family;
        _quiet = false;
        Enter();
    }

    /// <summary>Hands on what the field holds, and closes the list.</summary>
    private void Enter()
    {
        Typed.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
        Close();
    }
}
