using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Gumption.Designer.ViewModels;
using Microsoft.Win32;

namespace Gumption.Designer;

/// <summary>A size in screen pixels, as a length inside the zoomed label: the pixels divided by the zoom.</summary>
public sealed class ScreenPixels : System.Windows.Data.IValueConverter
{
    public static ScreenPixels Instance { get; } = new();

    public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) =>
        double.Parse((string)parameter, System.Globalization.CultureInfo.InvariantCulture) / Math.Max(0.1, (double)value);

    public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>
/// The designer window. Code here is only what WPF needs a view for: drags on the
/// canvas, keyboard nudges, file pickers and the close prompt. Everything else is in
/// <see cref="DesignerViewModel"/>.
/// </summary>
public partial class MainWindow : Window
{
    private readonly DesignerViewModel _vm;

    public MainWindow(DesignerViewModel viewModel)
    {
        InitializeComponent();
        _vm = viewModel;
        DataContext = viewModel;
        // A new label size, or a design on a different stock: fit it to the window, once
        // layout has caught up -- which also makes the canvas take its new size.
        viewModel.CanvasResized += (_, _) => Dispatcher.BeginInvoke(
            () => OnZoomFit(this, new RoutedEventArgs()),
            System.Windows.Threading.DispatcherPriority.Loaded);
        viewModel.Confirm = message =>
            MessageBox.Show(this, message, "Gumption Designer", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
    }

    private void OnZoneDragStarted(object sender, DragStartedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ZoneViewModel zone })
        {
            _vm.SelectedZone = zone;
        }
    }

    // Thumb deltas are in the thumb's own coordinates -- inside the zoom transform -- so
    // they are already DIU.
    private void OnZoneDragDelta(object sender, DragDeltaEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ZoneViewModel zone })
        {
            zone.MoveBy(e.HorizontalChange, e.VerticalChange);
        }
    }

    private void OnResizeDragDelta(object sender, DragDeltaEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ZoneViewModel zone })
        {
            zone.ResizeBy(e.HorizontalChange, e.VerticalChange);
        }
    }

    private void OnZoneDragCompleted(object sender, DragCompletedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ZoneViewModel zone })
        {
            zone.Snap();
        }
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control)
        {
            if (_vm.SaveCommand.CanExecute(null))
            {
                // Commit the field being edited before saving it.
                (Keyboard.FocusedElement as TextBox)?.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
                _vm.SaveCommand.Execute(null);
            }

            e.Handled = true;
            return;
        }

        if (Keyboard.FocusedElement is TextBox or ComboBox || _vm.SelectedZone is null)
        {
            return;
        }

        double step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 10 : 1;
        switch (e.Key)
        {
            case Key.Left:
                _vm.Nudge(-step, 0);
                break;
            case Key.Right:
                _vm.Nudge(step, 0);
                break;
            case Key.Up:
                _vm.Nudge(0, -step);
                break;
            case Key.Down:
                _vm.Nudge(0, step);
                break;
            case Key.Delete:
                _vm.DeleteZoneCommand.Execute(null);
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    private void OnClosing(object? sender, CancelEventArgs e) => e.Cancel = !_vm.ConfirmClose();

    private void OnZoomIn(object sender, RoutedEventArgs e) => _vm.Zoom = Math.Min(6, _vm.Zoom * 1.25);

    private void OnZoomOut(object sender, RoutedEventArgs e) => _vm.Zoom = Math.Max(0.5, _vm.Zoom / 1.25);

    /// <summary>The whole label in view, with the margin around it.</summary>
    private void OnZoomFit(object sender, RoutedEventArgs e)
    {
        if (_vm.CanvasWidth <= 0 || _vm.CanvasHeight <= 0)
        {
            return;
        }

        double fit = Math.Min((Surface.ActualWidth - 120) / _vm.CanvasWidth, (Surface.ActualHeight - 120) / _vm.CanvasHeight);
        _vm.Zoom = Math.Clamp(fit, 0.5, 6);
    }

    private string? PickImage()
    {
        var dialog = new OpenFileDialog
        {
            Filter = "Images (*.png;*.jpg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp|All files|*.*",
            InitialDirectory = _vm.Config?.BaseDirectory,
        };
        return dialog.ShowDialog(this) == true ? _vm.RelativeToConfig(dialog.FileName) : null;
    }

    private void OnBrowseZoneImage(object sender, RoutedEventArgs e)
    {
        if (_vm.SelectedZone is { } zone && PickImage() is { } path)
        {
            zone.Image = path;
        }
    }

    private void OnBrowseTemplateBackground(object sender, RoutedEventArgs e)
    {
        if (PickImage() is { } path)
        {
            _vm.TemplateBackground = path;
        }
    }

    private void OnBrowseStockBackground(object sender, RoutedEventArgs e)
    {
        if (PickImage() is { } path)
        {
            _vm.StockBackground = path;
        }
    }
}
