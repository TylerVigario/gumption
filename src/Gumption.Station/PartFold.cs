using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Gumption.Station.ViewModels;

namespace Gumption.Station;

/// <summary>
/// A part of a station on Stations, folded to a line (D72): its name, what is set in it and
/// whether it needs a look, from its <see cref="PartEntry"/>. It opens in place. One opened
/// from elsewhere, such as from a problem, comes to the top of its page and takes the keyboard.
/// </summary>
public sealed class PartFold : Expander
{
    public static readonly DependencyProperty EntryProperty = DependencyProperty.Register(
        nameof(Entry), typeof(PartEntry), typeof(PartFold), new PropertyMetadata(null, OnEntryChanged));

    public PartEntry? Entry
    {
        get => (PartEntry?)GetValue(EntryProperty);
        set => SetValue(EntryProperty, value);
    }

    private static void OnEntryChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var fold = (PartFold)d;
        if (e.OldValue is PartEntry before)
        {
            before.Shown -= fold.OnShown;
        }

        fold.Header = e.NewValue;
        if (e.NewValue is not PartEntry entry)
        {
            BindingOperations.ClearBinding(fold, IsExpandedProperty);
            BindingOperations.ClearBinding(fold, AutomationProperties.NameProperty);
            return;
        }

        entry.Shown += fold.OnShown;
        fold.SetBinding(IsExpandedProperty, new Binding(nameof(PartEntry.IsOpen)) { Source = entry, Mode = BindingMode.TwoWay });
        fold.SetBinding(AutomationProperties.NameProperty, new Binding(nameof(PartEntry.Spoken)) { Source = entry, Mode = BindingMode.OneWay });
    }

    /// <summary>
    /// Folded with the keyboard still in it, as a screen reader can: it goes to the part's own
    /// line, and what was being typed is taken, as it is when a person moves on themselves.
    /// </summary>
    protected override void OnCollapsed()
    {
        if (IsKeyboardFocusWithin)
        {
            FocusHeader();
        }

        base.OnCollapsed();
    }

    private void FocusHeader() => (GetTemplateChild("HeaderSite") as IInputElement)?.Focus();

    /// <summary>After the page has laid itself out with the part open.</summary>
    private void OnShown(object? sender, EventArgs e) => Dispatcher.BeginInvoke(ComeToTop, DispatcherPriority.Loaded);

    private void ComeToTop()
    {
        if (!IsVisible)
        {
            return;
        }

        DependencyObject? page = VisualTreeHelper.GetParent(this);
        while (page is not null and not ScrollViewer)
        {
            page = VisualTreeHelper.GetParent(page);
        }

        if (page is ScrollViewer viewer)
        {
            viewer.UpdateLayout();
            viewer.ScrollToVerticalOffset(viewer.VerticalOffset + TransformToAncestor(viewer).Transform(default).Y);
        }

        FocusHeader();
    }
}
