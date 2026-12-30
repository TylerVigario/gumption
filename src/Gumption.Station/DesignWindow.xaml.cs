using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Gumption.Configuration;
using Gumption.Sharing;
using Gumption.Station.Services;
using Gumption.Station.ViewModels;
using Microsoft.Win32;

namespace Gumption.Station;

/// <summary>A size in screen pixels, as a length inside the zoomed label: the pixels divided by the zoom.</summary>
public sealed class ScreenPixels : System.Windows.Data.IValueConverter
{
    public static ScreenPixels Instance { get; } = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        double.Parse((string)parameter, CultureInfo.InvariantCulture) / Math.Max(0.1, (double)value);

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>
/// Text drawn for the eye alone, which UI Automation does not see: the tag over each
/// element on the label, whose name the element already gives a screen reader. Drawn at
/// the label's scale, it is a few pixels tall on a label zoomed out to fit a small screen,
/// and Axe.Windows fails a text that small.
/// </summary>
public sealed class DrawnText : TextBlock
{
    protected override System.Windows.Automation.Peers.AutomationPeer? OnCreateAutomationPeer() => null;
}

/// <summary>
/// The Design screen (D6). Code here is only what WPF needs a view for: drags on the
/// canvas, nudges by key and by finger, laying the panels out for the screen's width,
/// the on-screen keyboard, file pickers and the close prompt. Everything else is in
/// <see cref="DesignerViewModel"/>.
/// </summary>
public partial class DesignWindow : Window
{
    /// <summary>
    /// Below this width the panels slide over the label, one at a time, rather than sit
    /// beside it: at 1024 the two panels beside the label would leave it 330 px.
    /// </summary>
    private const double CompactBelow = 1200;

    /// <summary>What a panel made wider for larger text leaves beside it, for the tools over the label.</summary>
    private const double LabelTools = 190;

    /// <summary>
    /// The least height the on-screen keyboard leaves the panels: a panel's tabs, a field's
    /// label, the field, and a few rows of what a font family field finds. Where the toolbar
    /// and the status bar would leave less, as at 800 x 552, where they and the keyboard left
    /// the panels about 80 px, they step aside while the keyboard is up (D9).
    /// </summary>
    private const double TypingRoom = 240;

    private readonly DesignerViewModel _vm;
    private readonly DesignZoom _zoom = new();
    private readonly DispatcherTimer _published = new();
    private bool? _compact;

    public DesignWindow(DesignerViewModel viewModel)
    {
        InitializeComponent();
        _vm = viewModel;
        DataContext = viewModel;

        // A new label size, or a design on a different stock: fit it to the window, once
        // layout has caught up -- which also makes the canvas take its new size.
        viewModel.CanvasResized += (_, _) => Dispatcher.BeginInvoke(
            () => OnZoomFit(this, new RoutedEventArgs()),
            System.Windows.Threading.DispatcherPriority.Loaded);
        viewModel.Confirm = message => ConfirmWindow.Ask(this, message);
        viewModel.Choose = (message, first, second) => ConfirmWindow.Ask(this, message, first, second);
        Keys.HideRequested += (_, _) => ShowKeyboard(false);
        viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(DesignerViewModel.Zoom) or nameof(DesignerViewModel.Preview) or nameof(DesignerViewModel.CanvasWidth))
            {
                ScalePreview();
            }
        };
        ScalePreview();
        TextSize.Rearranges(this, ApplyLayout);

        // What someone else publishes is looked for while this is open, and on coming back to it (D64).
        viewModel.InUse = IsInUse;
        _published.Tick += async (_, _) => await LookForNewerAsync(viewModel.CheckPublishedAsync);
        Activated += async (_, _) => await LookForNewerAsync(viewModel.ComeBackAsync);
        Closed += (_, _) => _published.Stop();

        // The label pans under a finger, but the scroll viewer marks the start of a pan
        // handled, so this listens to handled events too.
        Surface.AddHandler(
            ManipulationStartingEvent,
            new EventHandler<ManipulationStartingEventArgs>(OnSurfaceManipulationStarting),
            handledEventsToo: true);
    }

    public DesignerViewModel ViewModel => _vm;

    private async Task LookForNewerAsync(Func<Task> look)
    {
        _published.Stop(); // As often as the setup that is open says, counted from the last look.
        _published.Interval = TimeSpan.FromMinutes(_vm.Config?.SiteCopy.CheckMinutes ?? 1);
        await look();
        if (IsVisible)
        {
            _published.Start();
        }
    }

    /// <summary>
    /// Whether someone is in the middle of something that opening other designs would undo
    /// though nothing is changed yet: another window or a file dialog open over this one, an
    /// element held to be dragged, or words typed in a field, which are a change only once
    /// the field is left.
    /// </summary>
    private bool IsInUse() =>
        !IsWindowEnabled(new WindowInteropHelper(this).Handle)
        || Mouse.Captured is not null
        || AreAnyTouchesCapturedWithin
        || (TypingKeyboard.FocusedField(this) is TextBox box && TypingKeyboard.HoldsWords(box));

    [DllImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowEnabled(IntPtr window);

    // ---- layout for the screen's width ----

    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        ApplyLayout();

        // A fitted label fits the window's new size, once layout has caught up.
        Dispatcher.BeginInvoke(
            () =>
            {
                if (_zoom.Resized(Surface.ActualWidth, Surface.ActualHeight, _vm.CanvasWidth, _vm.CanvasHeight) is { } zoom)
                {
                    _vm.Zoom = zoom;
                }
            },
            System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void OnPanelToggle(object sender, RoutedEventArgs e)
    {
        // On a small screen, one panel at a time: two would cover most of the label.
        if (ReferenceEquals(sender, DesignsToggle) && DesignsToggle.IsChecked == true)
        {
            PropertiesToggle.IsChecked = false;
        }
        else if (ReferenceEquals(sender, PropertiesToggle) && PropertiesToggle.IsChecked == true)
        {
            DesignsToggle.IsChecked = false;
        }

        ApplyLayout();
    }

    private void ApplyLayout()
    {
        // The panels are wider for larger text, up to the window's width (D57).
        double wider = 1 + (0.5 * (TextSize.Factor - 1));
        _vm.FitNote(SiteScope.Designs, TextSize.Room(ActualHeight));
        bool compact = ActualWidth < CompactBelow * wider;
        DesignsPanel.Width = Math.Min(290 * wider, Math.Max(290, ActualWidth - LabelTools));
        PropertiesPanel.Width = Math.Min(400 * wider, Math.Max(400, ActualWidth - LabelTools));
        if (compact != _compact)
        {
            _compact = compact;
            DesignsToggle.IsChecked = false;
            PropertiesToggle.IsChecked = false;

            // The label has a different space now: fit it again once layout has caught up.
            Dispatcher.BeginInvoke(
                () => OnZoomFit(this, new RoutedEventArgs()),
                System.Windows.Threading.DispatcherPriority.Loaded);
        }

        bool designs = !compact || DesignsToggle.IsChecked == true;
        bool properties = !compact || PropertiesToggle.IsChecked == true;
        DesignsToggle.Visibility = compact ? Visibility.Visible : Visibility.Collapsed;
        PropertiesToggle.Visibility = compact ? Visibility.Visible : Visibility.Collapsed;

        // The toolbar's second group under the first when the screen is too narrow for both.
        var any = new Size(double.PositiveInfinity, double.PositiveInfinity);
        LeftTools.Measure(any);
        RightTools.Measure(any);
        // The width of the window's content, which the toolbar spans: the toolbar's own is 0
        // while it steps aside for the on-screen keyboard.
        double width = Content is FrameworkElement { ActualWidth: > 0 } content ? content.ActualWidth : ActualWidth;
        double room = width - Toolbar.Padding.Left - Toolbar.Padding.Right;
        bool twoRows = LeftTools.DesiredSize.Width + RightTools.DesiredSize.Width > room;
        Grid.SetColumnSpan(LeftTools, twoRows ? 3 : 1);
        Grid.SetRow(RightTools, twoRows ? 1 : 0);
        Grid.SetColumn(RightTools, twoRows ? 0 : 2);
        Grid.SetColumnSpan(RightTools, twoRows ? 3 : 1);
        DesignsPanel.Visibility = designs ? Visibility.Visible : Visibility.Collapsed;
        PropertiesPanel.Visibility = properties ? Visibility.Visible : Visibility.Collapsed;

        // Compact: the label takes the whole width and a panel slides over it.
        Grid.SetColumn(Stage, compact ? 0 : 1);
        Grid.SetColumnSpan(Stage, compact ? 3 : 1);
        DesignsPanel.Effect = compact ? PanelShadow() : null;
        PropertiesPanel.Effect = compact ? PanelShadow() : null;

        // The tools over the label stay clear of whichever panel is open.
        CanvasTools.HorizontalAlignment = !compact ? HorizontalAlignment.Center
            : designs ? HorizontalAlignment.Right
            : properties ? HorizontalAlignment.Left
            : HorizontalAlignment.Center;

        // ... and wrap to the room it leaves them.
        double body = Body.ActualWidth > 0 ? Body.ActualWidth : ActualWidth;
        double stage = compact ? body : body - DesignsPanel.Width - PropertiesPanel.Width;
        double covered = !compact ? 0 : designs ? DesignsPanel.Width : properties ? PropertiesPanel.Width : 0;
        CanvasTools.MaxWidth = Math.Max(160, stage - covered - CanvasTools.Margin.Left - CanvasTools.Margin.Right);

        // The room above the keyboard has changed with the window and the toolbar's rows.
        if (Keys.Visibility == Visibility.Visible)
        {
            Dispatcher.BeginInvoke(MakeTypingRoom, System.Windows.Threading.DispatcherPriority.Loaded);
        }
    }

    private static DropShadowEffect PanelShadow() => new() { BlurRadius = 16, ShadowDepth = 0, Opacity = 0.3 };

    /// <summary>
    /// The Designs panel fills its height, and its two lists share what the rest of it
    /// leaves: the headings, the buttons, where Save goes and the preview's pickers. Where
    /// that would leave a list less than its row's least, as at 800 x 552, the panel is laid
    /// out at the height that gives the lists that, and scrolls (D9). Done when the panel's
    /// room changes, when the rest grows or shrinks, since either moves the lists, and when
    /// the panel is shown again.
    /// </summary>
    private void FitDesignsPanel()
    {
        if (!DesignsScroll.IsVisible || DesignsScroll.ActualHeight <= 0)
        {
            return;
        }

        double rest = PreviewPickers.ActualHeight + DesignsLists.RowDefinitions
            .Where(row => row != DesignsRow && row != ElementsRow)
            .Sum(row => row.ActualHeight);

        // Its own height, not ViewportHeight, which the scroll viewer updates only after
        // layout, so here it can still be the height before. Nothing scrolls sideways, so
        // the two are the same once it has.
        double room = DesignsScroll.ActualHeight - DesignsContent.Margin.Top - DesignsContent.Margin.Bottom;
        double height = Math.Max(room, rest + DesignsRow.MinHeight + ElementsRow.MinHeight);
        if (double.IsNaN(DesignsContent.Height) || Math.Abs(DesignsContent.Height - height) > 0.5)
        {
            DesignsContent.Height = height;
        }
    }

    private void OnDesignsPanelChanged(object sender, SizeChangedEventArgs e) => FitDesignsPanel();

    /// <summary>
    /// Shown again, once layout has caught up. Its room can change while it is hidden, as
    /// when the window crosses <see cref="CompactBelow"/> and the panel slides away, and then
    /// nothing in it changes size to say so.
    /// </summary>
    private void OnDesignsPanelShown(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (DesignsScroll.IsVisible)
        {
            Dispatcher.BeginInvoke(FitDesignsPanel, System.Windows.Threading.DispatcherPriority.Loaded);
        }
    }

    // ---- the text ----

    /// <summary>
    /// The Bold button: what is selected in the element's text goes in a bold run, or comes
    /// out of one, and stays selected; with nothing selected, an empty run goes in at the
    /// caret (<see cref="Gumption.Fields.BoldRuns.Wrap"/>). Lines are counted as the element
    /// keeps them, with \n, so the selection lands where the words are.
    /// </summary>
    private void OnBold(object sender, RoutedEventArgs e)
    {
        if (_vm.SelectedZone is not { IsText: true } zone)
        {
            return;
        }

        string shown = ElementText.Text;
        int start = Math.Clamp(ElementText.SelectionStart, 0, shown.Length);
        int length = Math.Clamp(ElementText.SelectionLength, 0, shown.Length - start);
        (string text, int at, int count) = Gumption.Fields.BoldRuns.Wrap(
            shown.Replace("\r\n", "\n"), shown[..start].Replace("\r\n", "\n").Length, shown.Substring(start, length).Replace("\r\n", "\n").Length);
        zone.Text = text;
        ElementText.Text = text;
        ElementText.Focus();
        ElementText.Select(at, count);
    }

    // ---- the on-screen keyboard ----

    private void OnToggleKeyboard(object sender, RoutedEventArgs e) => ShowKeyboard(Keys.Visibility != Visibility.Visible);

    private void ShowKeyboard(bool show)
    {
        Keys.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        MakeTypingRoom();
        if (TypingKeyboard.FocusedField(this) is not TextBox box)
        {
            return;
        }

        if (show)
        {
            // The keyboard takes the bottom of the screen: keep the field in view above it.
            Dispatcher.BeginInvoke(() => box.BringIntoView(), System.Windows.Threading.DispatcherPriority.Loaded);
        }
        else
        {
            TypingKeyboard.Commit(box);
        }
    }

    /// <summary>
    /// Room above the keyboard for the field being typed in. While the keyboard is up, the
    /// Keyboard button steps aside, and so do the toolbar and the status bar where the panels
    /// would be left less than <see cref="TypingRoom"/>; nothing in them is needed to type,
    /// and Hide brings them back, the status as it was. Laid out at once, so the field is
    /// brought into view above the keyboard in the room it has.
    /// </summary>
    private void MakeTypingRoom()
    {
        bool up = Keys.Visibility == Visibility.Visible;
        KeyboardButton.Visibility = up ? Visibility.Collapsed : Visibility.Visible;
        Toolbar.Visibility = Visibility.Visible;
        StatusBar.Visibility = Visibility.Visible;
        if (!up)
        {
            return;
        }

        UpdateLayout();
        if (Body.ActualHeight < TypingRoom)
        {
            Toolbar.Visibility = Visibility.Collapsed;
            StatusBar.Visibility = Visibility.Collapsed;
        }
    }

    /// <summary>A finger on a field brings up the keyboard; a mouse click does not.</summary>
    private void OnPreviewTouchUp(object? sender, TouchEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source && FindAncestor<TextBox>(source) is { IsReadOnly: false })
        {
            ShowKeyboard(true);
        }
    }

    // ---- the canvas ----

    /// <summary>
    /// A finger on an element or its handle drags it, as the mouse does; anywhere else on
    /// the label it pans. Cancelling the pan hands the touch to the element as mouse input.
    /// </summary>
    private static void OnSurfaceManipulationStarting(object? sender, ManipulationStartingEventArgs e)
    {
        foreach (IManipulator manipulator in e.Manipulators)
        {
            if (manipulator is TouchDevice { DirectlyOver: DependencyObject over } && FindAncestor<Thumb>(over) is not null)
            {
                e.Cancel();
                return;
            }
        }
    }

    private void OnZoneDragStarted(object sender, DragStartedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ZoneViewModel zone })
        {
            // The keyboard goes where the element was pressed, so the arrow keys move it
            // even if a list had them; a field being typed in hands on its text first, to
            // the element it was editing.
            Surface.Focus();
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

    /// <summary>The arrows over the label: one DIU (1/96 in) a step, or ten.</summary>
    private void OnNudge(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string tag } && tag.Split(',') is [string dx, string dy])
        {
            double step = CoarseNudge.IsChecked == true ? 10 : 1;
            _vm.Nudge(
                double.Parse(dx, CultureInfo.InvariantCulture) * step,
                double.Parse(dy, CultureInfo.InvariantCulture) * step);
        }
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control)
        {
            if (_vm.SaveCommand.CanExecute(null))
            {
                // Commit the field being edited before saving it.
                if (TypingKeyboard.FocusedField(this) is TextBox box)
                {
                    TypingKeyboard.Commit(box);
                }

                _vm.SaveCommand.Execute(null);
            }

            e.Handled = true;
            return;
        }

        var field = Keyboard.FocusedElement as TextBoxBase;
        if (DesignKeys.Undoes(e.Key, Keyboard.Modifiers, field?.CanUndo == true, field?.CanRedo == true) is { } undoes)
        {
            if (TypingKeyboard.FocusedField(this) is TextBox box)
            {
                TypingKeyboard.Commit(box);
            }

            (undoes ? _vm.UndoCommand : _vm.RedoCommand).Execute(null);
            e.Handled = true;
            return;
        }

        if (_vm.SelectedZone is null)
        {
            return;
        }

        KeysAt at = KeysAtNow();
        if (DesignKeys.Move(at, e.Key, Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) is { } step)
        {
            _vm.Nudge(step.X, step.Y);
            e.Handled = true;
        }
        else if (DesignKeys.Deletes(at, e.Key))
        {
            _vm.DeleteZoneCommand.Execute(null);
            e.Handled = true;
        }
    }

    /// <summary>Where the keyboard is, for the arrow keys and Delete (<see cref="DesignKeys"/>).</summary>
    private KeysAt KeysAtNow()
    {
        if (Keyboard.FocusedElement is not DependencyObject focused)
        {
            return KeysAt.Label;
        }

        // A drop-down's items are in a pop-up of their own, outside the screen's tree.
        if (focused is TextBoxBase or PasswordBox or ComboBox or ComboBoxItem)
        {
            return KeysAt.Field;
        }

        return FindAncestor<ListBox>(focused) switch
        {
            null => KeysAt.Label,
            var list when ReferenceEquals(list, ElementsList) => KeysAt.Elements,
            _ => KeysAt.List,
        };
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    private void OnAboutClick(object sender, RoutedEventArgs e) => new AboutWindow(this, _updates).ShowDialog();

    // ---- as the program's only screen (D45) ----

    private UpdatesViewModel? _updates;
    private LabelSession? _session;
    private Func<SetupViewModel>? _setup;

    /// <summary>Raised when the setup, opened here, changed what this computer is for: Gumption opens again, on that screen.</summary>
    public event EventHandler? UseChanged;

    /// <summary>
    /// Opens as the program's only screen: it offers the guided setup and Gumption's updates,
    /// which are otherwise the station screen's.
    /// </summary>
    public void StartAlone(LabelSession session, Func<SetupViewModel> setup, UpdatesViewModel updates)
    {
        _session = session;
        _setup = setup;
        _updates = updates;
        updates.Site = () => _vm.Config;
        updates.Busy = () => _vm.KeepsOpen;
        UpdateNotice.DataContext = updates;
        UpdateNotice.SetBinding(VisibilityProperty, new System.Windows.Data.Binding(nameof(UpdatesViewModel.HasNewer)) { Converter = new BooleanToVisibilityConverter() });
        _vm.StartAlone();
    }

    /// <summary>
    /// The guided setup (D15). It has a working copy of its own, so changes here are saved or
    /// given up first. The PIN was asked to open this screen, so it is not asked again.
    /// </summary>
    private async void OnSetUp(object sender, RoutedEventArgs e)
    {
        if (_session is not { } session || _setup is not { } setup || session.IsLoading)
        {
            return;
        }

        if (TypingKeyboard.FocusedField(this) is TextBox box)
        {
            TypingKeyboard.Commit(box);
        }

        if (!_vm.MayLeave("Open the setup"))
        {
            return;
        }

        _vm.Status = "Reading the setup...";
        await session.LoadAsync(refresh: false);
        if (IsVisible && session.Settings.CanStartAgain)
        {
            if (!SetupWindow.BeginSettingsAgain(this, session))
            {
                _vm.Reopen(); // which says what stands now
                return;
            }

            await session.LoadAsync(refresh: false);
        }

        if (!IsVisible)
        {
            return; // closed while it was read
        }

        ComputerUse? before = session.Local.Use;
        new SetupWindow(setup(), session) { Owner = this }.ShowDialog();
        _vm.Reopen();
        if (session.Local.Use != before && session.Local.Use == ComputerUse.Print)
        {
            UseChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// Stations, over this screen's working copy: a desk with the Design screen alone has no
    /// menu, and changes made there are this screen's to save, with its designs.
    /// </summary>
    private void OnStations(object sender, RoutedEventArgs e)
    {
        if (TypingKeyboard.FocusedField(this) is TextBox box)
        {
            TypingKeyboard.Commit(box);
        }

        new StationsWindow(_vm, ownsWorkingCopy: false) { Owner = this }.ShowDialog();
    }

    /// <summary>The designs as they were before (D44), over what is typed so far.</summary>
    private void OnEarlierVersions(object sender, RoutedEventArgs e)
    {
        if (TypingKeyboard.FocusedField(this) is TextBox box)
        {
            TypingKeyboard.Commit(box);
        }

        if (_vm.Earlier() is { } earlier)
        {
            new EarlierVersionsWindow(this, earlier).ShowDialog();
        }
    }

    private void OnClosing(object? sender, CancelEventArgs e) => e.Cancel = !_vm.ConfirmClose();

    private void OnZoomIn(object sender, RoutedEventArgs e) => _vm.Zoom = _zoom.In(_vm.Zoom);

    private void OnZoomOut(object sender, RoutedEventArgs e) => _vm.Zoom = _zoom.Out(_vm.Zoom);

    /// <summary>Smoothed while the label is shrunk, dot for dot once zoomed in.</summary>
    private void ScalePreview() =>
        RenderOptions.SetBitmapScalingMode(PreviewImage, PreviewScaling.For(
            _vm.Zoom, _vm.CanvasWidth, (_vm.Preview as BitmapSource)?.PixelWidth ?? 0, VisualTreeHelper.GetDpi(this).DpiScaleX));

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        ScalePreview();
    }

    /// <summary>The whole label in view, with the margin around it.</summary>
    private void OnZoomFit(object sender, RoutedEventArgs e)
    {
        if (_zoom.Fit(Surface.ActualWidth, Surface.ActualHeight, _vm.CanvasWidth, _vm.CanvasHeight) is { } zoom)
        {
            _vm.Zoom = zoom;
        }
    }

    // ---- files ----

    private string? PickImage()
    {
        var dialog = new OpenFileDialog
        {
            Filter = "Images (*.png;*.jpg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp|All files|*.*",
            InitialDirectory = _vm.Config?.BaseDirectory,
        };
        return dialog.ShowDialog(this) == true ? _vm.RelativeToConfig(dialog.FileName) : null;
    }

    private void OnAddFont(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Add a font to this setup",
            Filter = $"Fonts|{string.Join(';', SiteFonts.Extensions.Select(x => $"*{x}"))}",
            Multiselect = true,
        };
        if (sender is FrameworkElement { DataContext: FaceViewModel face } && dialog.ShowDialog(this) == true)
        {
            _vm.AddFonts(face, dialog.FileNames);
        }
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

    private static T? FindAncestor<T>(DependencyObject? node)
        where T : DependencyObject
    {
        while (node is not null)
        {
            if (node is T found)
            {
                return found;
            }

            node = node is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(node)
                : LogicalTreeHelper.GetParent(node);
        }

        return null;
    }
}
