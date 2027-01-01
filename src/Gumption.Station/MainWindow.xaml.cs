using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Gumption.Station.Services;
using Gumption.Station.ViewModels;
using Gumption.Configuration;

namespace Gumption.Station;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;
    private readonly LabelSession _session;
    private readonly Func<DesignWindow> _designWindow;
    private readonly Func<SetupViewModel> _setup;
    private readonly Func<DesignerViewModel> _designer;
    private readonly UpdatesViewModel _updates;

    public MainWindow(MainViewModel viewModel, LabelSession session, Func<DesignWindow> designWindow, Func<SetupViewModel> setup, Func<DesignerViewModel> designer, UpdatesViewModel updates)
    {
        InitializeComponent();
        _vm = viewModel;
        _session = session;
        _designWindow = designWindow;
        _setup = setup;
        _designer = designer;
        _updates = updates;
        DataContext = viewModel;
        UpdateNotice.DataContext = updates;

        // About, which anyone may open, offers Gumption's updates; installing one closes
        // Gumption, so it asks for the settings PIN, over About.
        updates.MayInstall = () => PinWindow.Allows(
            OwnedWindows.OfType<Window>().FirstOrDefault(w => w.IsActive) ?? this,
            LocalSettings.Load(_session.LocalSettingsPath, out _),
            PinConfig(_session),
            "Enter the settings PIN to install the newer Gumption");

        // A label of another shape wants a preview of another width.
        viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(MainViewModel.PreviewWidth) or nameof(MainViewModel.PreviewHeight) or nameof(MainViewModel.AsksPackDay) or nameof(MainViewModel.EntryCount))
            {
                Arrange();
            }
            else if (e.PropertyName is nameof(MainViewModel.RunSummary) or nameof(MainViewModel.PackDayNote) or nameof(MainViewModel.SinkDescription))
            {
                ArrangeSoon();
            }
            else if (e.PropertyName is nameof(MainViewModel.IsMenuOpen))
            {
                MenuTakesKeyboard();
            }
            else if (e.PropertyName is nameof(MainViewModel.ShowKeyboard))
            {
                ArrangeSoon();
                if (TypingKeyboard.FocusedField(this) is TextBox typing)
                {
                    Dispatcher.BeginInvoke(() => typing.BringIntoView(), System.Windows.Threading.DispatcherPriority.Loaded);
                }
            }
            else if (e.PropertyName is nameof(MainViewModel.HasLoadErrors) or nameof(MainViewModel.NeedsSetup) or nameof(MainViewModel.ShowsLoading))
            {
                HideWhatIsCovered();
            }
            else if (e.PropertyName is nameof(MainViewModel.ShowsColumns))
            {
                ShowColumns();
            }
        };
        HideWhatIsCovered();
        TextSize.Rearranges(this, Arrange);

        // The menu's Close Gumption: closing the main window ends the program.
        viewModel.CloseRequested += (_, _) => Close();
    }

    // ---- the menu (D15) ----

    /// <summary>Esc closes the menu, as tapping beside it does, and the choice of columns.</summary>
    protected override void OnPreviewKeyDown(System.Windows.Input.KeyEventArgs e)
    {
        if ((_vm.IsMenuOpen || _vm.ShowsColumns) && e.Key == System.Windows.Input.Key.Escape)
        {
            _vm.ShowsColumns &= _vm.IsMenuOpen; // The menu is over it.
            _vm.IsMenuOpen = false;
            e.Handled = true;
            return;
        }

        base.OnPreviewKeyDown(e);
    }

    /// <summary>What had the keyboard when the menu opened.</summary>
    private System.Windows.IInputElement? _beforeMenu;

    /// <summary>
    /// The menu covers the screen, so while it is open the keyboard is in it, and the Tab and
    /// arrow keys stay there (D54). Closed, the keyboard goes back where it was.
    /// </summary>
    private void MenuTakesKeyboard()
    {
        if (_vm.IsMenuOpen)
        {
            _beforeMenu = System.Windows.Input.Keyboard.FocusedElement;
            Dispatcher.BeginInvoke(
                () => MenuEntries.MoveFocus(new System.Windows.Input.TraversalRequest(System.Windows.Input.FocusNavigationDirection.First)),
                System.Windows.Threading.DispatcherPriority.Loaded);
            return;
        }

        if (_beforeMenu is not UIElement { IsVisible: true } before || !before.Focus())
        {
            System.Windows.Input.Keyboard.Focus(this);
        }

        _beforeMenu = null;
    }

    // ---- what else the list shows (D76) ----

    /// <summary>
    /// The keyboard goes to the choice as it opens, and back to its button as it closes,
    /// unless it was closed by going somewhere else, such as to a product.
    /// </summary>
    private void ShowColumns()
    {
        bool inside = ColumnsPane.IsKeyboardFocusWithin;
        HideWhatIsCovered();
        if (_vm.ShowsColumns)
        {
            Dispatcher.BeginInvoke(ColumnsPane.TakeKeyboard, DispatcherPriority.Loaded);
        }
        else if (inside || Keyboard.FocusedElement is null or Window)
        {
            ColumnsButton.Focus();
        }
    }

    /// <summary>With nothing left to clear the button is gone, and the keyboard goes back to the search it is in.</summary>
    private void OnSearchCleared(object sender, RoutedEventArgs e)
    {
        if (ClearSearch.IsKeyboardFocused)
        {
            Search.Focus();
        }
    }

    /// <summary>A number typed at the quantity's keys is typed as they would type it.</summary>
    private void OnQuantityTyped(object sender, System.Windows.Input.TextCompositionEventArgs e)
    {
        foreach (char digit in e.Text.Where(char.IsAsciiDigit))
        {
            _vm.DigitCommand.Execute(digit.ToString());
            e.Handled = true;
        }
    }

    private void OnQuantityKey(object sender, System.Windows.Input.KeyEventArgs e)
    {
        System.Windows.Input.ICommand? does = e.Key switch
        {
            System.Windows.Input.Key.Back => _vm.BackspaceCommand,
            System.Windows.Input.Key.Delete => _vm.ClearQuantityCommand,
            _ => null,
        };
        if (does is not null)
        {
            does.Execute(null);
            e.Handled = true;
        }
    }

    private void OnBesideMenu(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        _vm.IsMenuOpen = false;
        e.Handled = true;
    }

    /// <summary>Raised when the setup made this a computer for designing (D45): Gumption opens again, on the Design screen.</summary>
    public event EventHandler? UseChanged;

    private void OnSetUp(object sender, RoutedEventArgs e) => OpenSetup();

    /// <summary>Once the station first loads: one not ready to print its own labels opens into its setup (D15).</summary>
    public void OfferSetup()
    {
        if (_vm.NeedsSetup && IsVisible)
        {
            OpenSetup();
        }
    }

    /// <summary>
    /// The guided setup (D15), with every answer already given filled in, behind the settings
    /// PIN when one is set. The station loads again after it, and shows what it holds: ready,
    /// or what the setup still needs.
    /// </summary>
    private async void OpenSetup()
    {
        _vm.IsMenuOpen = false;
        if (_vm.CanStartSettingsAgain)
        {
            bool begun = SetupWindow.BeginSettingsAgain(this, _session);
            await _vm.LoadAsync(); // which says what stands now, when they could not be
            if (!begun)
            {
                return;
            }
        }

        if (_session.Config is not { } config)
        {
            MessageBox.Show(this, "The configuration has to load before this station can be set up.", "Set up this station");
            return;
        }

        if (_session.Local.PinRequired(config) &&
            new PinWindow("Enter the settings PIN to set up this station", pin => _session.Local.PinMatches(config, pin)) { Owner = this }.ShowDialog() != true)
        {
            return;
        }

        new SetupWindow(_setup(), _session) { Owner = this }.ShowDialog();
        if (_session.Local.Use == ComputerUse.Design)
        {
            UseChanged?.Invoke(this, EventArgs.Empty);
            return;
        }

        _vm.ReloadCommand.Execute(null);
    }

    private void OnReload(object sender, RoutedEventArgs e)
    {
        _vm.IsMenuOpen = false;
        _vm.ReloadCommand.Execute(null);
    }

    /// <summary>What was printed, to print again (D27); not behind the PIN, since it is the counter's work.</summary>
    private void OnPrintedLabels(object sender, RoutedEventArgs e)
    {
        _vm.IsMenuOpen = false;
        new PrintedLabelsWindow(this, _vm).ShowDialog();
    }

    /// <summary>What is ticked (D52), to look at and print.</summary>
    private void OnReview(object sender, RoutedEventArgs e)
    {
        new RunWindow(this, _vm).ShowDialog();
        FindTheKeyboard();
    }

    private void OnClear(object sender, RoutedEventArgs e)
    {
        if (ConfirmWindow.Ask(this, _vm.ClearQuestion, "Untick everything", "Keep them"))
        {
            _vm.ClearRun();
            FindTheKeyboard();
        }
    }

    /// <summary>
    /// With nothing ticked, Review and Clear are gone, and the keyboard that was on one of them
    /// is on nothing. It goes to the search, where the next product is looked for (D60).
    /// </summary>
    private void FindTheKeyboard() => Dispatcher.BeginInvoke(() =>
    {
        if (Keyboard.FocusedElement is null or Window)
        {
            Search.Focus();
        }
    }, DispatcherPriority.Input);

    /// <summary>
    /// A product's box was ticked or unticked, by a finger, the keyboard or a screen reader.
    /// It shows what the run has, so it goes back if the run did not follow.
    /// </summary>
    private void OnTick(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox { DataContext: ProductRow row } box || box.IsChecked == row.IsTicked)
        {
            return; // The box caught up with the run, not the other way about.
        }

        Toggle(row);
        box.GetBindingExpression(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty)?.UpdateTarget();
    }

    private void Toggle(ProductRow row)
    {
        if (!row.IsTicked)
        {
            _vm.Tick(row);
        }
        else if (_vm.UntickQuestion(row) is not { } question)
        {
            _vm.Untick(row);
        }
        else
        {
            // Asked once the tap is over: a screen reader's waits for the tap to end, and could not answer.
            Dispatcher.BeginInvoke(() =>
            {
                if (ConfirmWindow.Ask(this, question, "Untick it", "Keep it"))
                {
                    _vm.Untick(row);
                }
            });
        }
    }

    /// <summary>The space bar ticks the product the arrow keys are on.</summary>
    private void OnProductsKey(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Space && e.OriginalSource is ListBoxItem { DataContext: ProductRow row })
        {
            Toggle(row);
            e.Handled = true;
        }
    }

    /// <summary>Runs kept by name (D40), and then the run one was opened into.</summary>
    private void OnSavedRuns(object sender, RoutedEventArgs e)
    {
        _vm.IsMenuOpen = false;
        var saved = new SavedRunsWindow(this, _vm);
        saved.ShowDialog();
        if (saved.Opened)
        {
            new RunWindow(this, _vm).ShowDialog();
        }
    }

    /// <summary>Orders left by other programs (D42), and then the run one was opened into.</summary>
    private void OnOrders(object sender, RoutedEventArgs e)
    {
        _vm.IsMenuOpen = false;
        var orders = new OrdersWindow(this, _vm);
        orders.ShowDialog();
        if (orders.Opened)
        {
            new RunWindow(this, _vm).ShowDialog();
        }
    }

    /// <summary>Shelf tags with an old price (D29), and then the run they were put in.</summary>
    private void OnTags(object sender, RoutedEventArgs e)
    {
        _vm.IsMenuOpen = false;
        var tags = new TagsWindow(this, _vm);
        tags.ShowDialog();
        if (tags.Added)
        {
            new RunWindow(this, _vm).ShowDialog();
        }
    }

    private void OnAbout(object sender, RoutedEventArgs e) => OpenAbout();

    /// <summary>
    /// Gumption's version, licence and notices, and its updates (D11), not behind the PIN:
    /// the AGPL's section 0 asks a program with a screen for "a convenient and prominently
    /// visible feature" that shows the notices. Installing an update asks for the PIN.
    /// </summary>
    private void OpenAbout()
    {
        _vm.IsMenuOpen = false;
        new AboutWindow(this, _updates).ShowDialog();
    }

    /// <summary>
    /// The errors, what the setup has yet to answer, or that the station is being read, cover the working area, and the
    /// choice of columns covers the label and the quantity; what they cover is hidden as well, so it cannot be reached by
    /// the keyboard or a screen reader either.
    /// </summary>
    private void HideWhatIsCovered()
    {
        bool all = _vm.HasLoadErrors || _vm.NeedsSetup || _vm.ShowsLoading;
        ProductsPane.Visibility = all ? Visibility.Hidden : Visibility.Visible;
        PreviewPane.Visibility = QuantityPane.Visibility = all || _vm.ShowsColumns ? Visibility.Hidden : Visibility.Visible;
        ColumnsPane.Visibility = !all && _vm.ShowsColumns ? Visibility.Visible : Visibility.Collapsed;
    }

    // ---- layout for the screen's size and shape ----

    private const double Gap = 10;
    private const double MinPreviewWidth = 200;
    private const double MinProductsWidth = 320;

    /// <summary>What the quantity's keys and Print are wide, and a little more for larger text.</summary>
    private static double QuantityWidth => 232 + (16 * (TextSize.Factor - 1));

    /// <summary>Narrower than this, a landscape screen has no room for three panes side by side.</summary>
    private const double StackedBelow = 700;

    /// <summary>With less room than this, a product's row puts its size, item number and price under its name.</summary>
    private const double CompactRowsBelow = 530;

    /// <summary>Shorter than this, the "Quantity" caption gives its line to the keys.</summary>
    private const double CaptionBelow = 480;

    /// <summary>Shorter than this, the on-screen keyboard and what a design asks take the preview's room between them.</summary>
    private const double TypingOnlyBelow = 560;

    /// <summary>Narrower than this, or with less room than the next, where prints go leaves the header; Settings shows it in full.</summary>
    private const double SinkInHeaderFrom = 800;
    private const double SinkInHeaderRoom = 500;

    private void OnWorkSizeChanged(object sender, SizeChangedEventArgs e) => Arrange();

    /// <summary>Once what has just changed has been laid out, for a change in what the panes hold.</summary>
    private void ArrangeSoon() => Dispatcher.BeginInvoke(() => Arrange(), System.Windows.Threading.DispatcherPriority.Loaded);

    /// <summary>
    /// Lays the station out for its screen, which may be any size and either way up. On a
    /// landscape screen the products, the preview and the quantity sit side by side, the
    /// preview as wide as the label's shape and the height allow, so a large screen shows a
    /// large label. On a portrait screen the products take the top and the preview and the
    /// quantity sit beneath them. The keyboard goes under the products either way.
    /// </summary>
    /// <remarks>
    /// Where the screen is too short for the quantity's keys at the height of their numbers,
    /// as with Windows' largest text on a small screen, it is laid out as tall as they need
    /// and scrolls (D57).
    /// </remarks>
    private void Arrange()
    {
        double width = Work.ActualWidth, room = WorkScroll.ActualHeight - Work.Margin.Top - Work.Margin.Bottom;
        if (width <= 0 || room <= 0)
        {
            return;
        }

        bool stacked = room > width || width < StackedBelow;
        double bottom = Math.Clamp(room * 0.42, 420, 640);
        QuantityLabel.Visibility = (stacked ? bottom : room) < CaptionBelow ? Visibility.Collapsed : Visibility.Visible;
        QuantityColumn.Width = new GridLength(QuantityWidth);
        QuantityPane.Measure(new Size(QuantityWidth, double.PositiveInfinity));
        double keys = QuantityPane.DesiredSize.Height;
        double row = ((TextSize.Of(19) + TextSize.Of(14)) * 1.35) + 16;
        double typing = _vm.ShowKeyboard ? KeyboardPane.DesiredSize.Height : 0;
        double products, height;
        if (stacked)
        {
            bottom = Math.Max(bottom, keys);
            height = Math.Max(room, Search.ActualHeight + Gap + (2 * row) + typing + Gap + bottom);
            PreviewColumn.Width = new GridLength(0);
            PreviewGap.Width = new GridLength(0);
            StackGap.Height = new GridLength(Gap);
            BottomRow.Height = new GridLength(bottom);
            Place(ProductsPane, 0, 0, 1, 5);
            Place(KeyboardPane, 1, 0, 1, 5);
            Place(PreviewPane, 3, 0, 1, 1);
            Place(QuantityPane, 3, 4, 1, 1);
            Place(ColumnsPane, 3, 0, 1, 5);
            products = width;
        }
        else
        {
            height = Math.Max(room, Math.Max(keys, typing > 0 ? Search.ActualHeight + Gap + row + typing : 0));
            double aspect = _vm.PreviewWidth > 0 && _vm.PreviewHeight > 0 ? _vm.PreviewWidth / _vm.PreviewHeight : 2.0 / 3;
            // Under the template picker, the pack date's, and up to two of what the design asks.
            double labelHeight = height - (_vm.AsksPackDay ? 124 : 64) - (76 * Math.Min(_vm.EntryCount, 2));
            double most = Math.Max(MinPreviewWidth, Math.Min(width - QuantityWidth - 2 * Gap - MinProductsWidth, width * 0.45));
            double preview = Math.Clamp(labelHeight * aspect + 6, MinPreviewWidth, most);
            PreviewColumn.Width = new GridLength(preview);
            PreviewGap.Width = new GridLength(Gap);
            StackGap.Height = new GridLength(0);
            BottomRow.Height = new GridLength(0);
            Place(ProductsPane, 0, 0, 1, 1);
            Place(KeyboardPane, 1, 0, 1, 3);
            Place(PreviewPane, 0, 2, 1, 1);
            Place(QuantityPane, 0, 4, 2, 1);
            Place(ColumnsPane, 0, 2, 2, 3);
            products = width - preview - QuantityWidth - 2 * Gap;
        }

        Work.Height = height;

        // On a short screen the keyboard leaves no room for the questions it types into, or for
        // the pickers' own words, so the pickers and the preview give theirs until it goes;
        // Print still says a changed day.
        bool typingOnly = typing > 0 && !stacked
            && ((_vm.EntryCount > 0 && height < TypingOnlyBelow) || height - typing < (TextSize.Of(16) * 1.35 * 5) + 40);
        DesignChoice.Visibility = typingOnly ? Visibility.Collapsed : Visibility.Visible;
        PackDayPicker.Visibility = typingOnly || !_vm.AsksPackDay ? Visibility.Collapsed : Visibility.Visible;
        PreviewFrame.Visibility = typingOnly ? Visibility.Collapsed : Visibility.Visible;

        Products.Tag = TextSize.Room(products) < CompactRowsBelow ? "compact" : null;
        DockPanel.SetDock(Counts, TextSize.BesideOrUnder(ActualWidth));
        SinkText.Visibility = _vm.SinkDescription.Length == 0 || ActualWidth < SinkInHeaderFrom || TextSize.Room(ActualWidth) < SinkInHeaderRoom
            ? Visibility.Collapsed
            : Visibility.Visible;
    }

    // The on-screen keyboard types into whichever was last gone to: its keys take no focus.
    private void OnSearchFocused(object sender, System.Windows.Input.KeyboardFocusChangedEventArgs e) => _vm.TypeInto(null);

    private void OnQuestionFocused(object sender, System.Windows.Input.KeyboardFocusChangedEventArgs e) =>
        _vm.TypeInto((sender as FrameworkElement)?.DataContext as CounterEntry);

    /// <summary>A finger on a question brings the keyboard up; one typed on a keyboard, or scanned, does not need it.</summary>
    private void OnQuestionTouched(object sender, System.Windows.Input.TouchEventArgs e) => _vm.ShowKeyboard = true;

    /// <summary>A wheel turned over the recipe chosen would choose another without a word, and print its allergens on this one's bags.</summary>
    private void OnRecipeWheel(object sender, System.Windows.Input.MouseWheelEventArgs e) => e.Handled = sender is ComboBox { IsDropDownOpen: false };

    private static void Place(UIElement element, int row, int column, int rowSpan, int columnSpan)
    {
        Grid.SetRow(element, row);
        Grid.SetColumn(element, column);
        Grid.SetRowSpan(element, rowSpan);
        Grid.SetColumnSpan(element, columnSpan);
    }

    /// <summary>
    /// The Design screen, behind the settings PIN, opened on the design and product on
    /// screen. It opens even when the configuration has errors, since a design is often
    /// what needs fixing; then it asks for the PIN if it can read the configuration's.
    /// </summary>
    private void OnDesign(object sender, RoutedEventArgs e) => OpenDesign(null);

    private void OpenDesign(LoadFix? fix)
    {
        _vm.IsMenuOpen = false;
        LabelConfig? config = _session.Config ?? ConfigLoader.Load(_session.ConfigPath).Config;
        if (config is not null &&
            !PinWindow.Allows(this, LocalSettings.Load(_session.LocalSettingsPath, out _), config, "Enter the settings PIN to change designs"))
        {
            return;
        }

        DesignWindow design = _designWindow();
        design.Owner = this;
        design.WindowState = WindowState.Maximized;
        design.ViewModel.Start(_session.Station is { } station
            ? new DesignContext(station.Id, _session.Products, _vm.SelectedTemplate?.Id, _vm.SelectedProduct?.Code)
            : null);
        if (fix is not null)
        {
            design.ViewModel.OpenAt(fix);
        }

        design.ShowDialog();

        // What was saved is what this station prints from now on.
        if (design.ViewModel.SavedAny)
        {
            _vm.ReloadCommand.Execute(null);
        }
    }

    /// <summary>
    /// Stations (D14), behind the settings PIN, on the station this computer is. It opens
    /// when the configuration has errors, as the Design screen does, since a station's list
    /// or values are often what needs fixing.
    /// </summary>
    private void OnStations(object sender, RoutedEventArgs e) => OpenStations(null);

    /// <summary>A screen that can put right what stops the station, opened on it (D65).</summary>
    private void OnFix(object sender, RoutedEventArgs e)
    {
        switch ((sender as FrameworkElement)?.DataContext)
        {
            case LoadFix { Screen: FixScreen.Stations } fix: OpenStations(fix); break;
            case LoadFix { Screen: FixScreen.Design } fix: OpenDesign(fix); break;
            case LoadFix { Screen: FixScreen.Settings }: OnSettings(sender, e); break;
            case LoadFix { Screen: FixScreen.Sharing }: OnSharedSite(sender, e); break;
        }
    }

    private void OpenStations(LoadFix? fix)
    {
        _vm.IsMenuOpen = false;
        LabelConfig? config = _session.Config ?? ConfigLoader.Load(_session.ConfigPath).Config;
        if (config is not null &&
            !PinWindow.Allows(this, LocalSettings.Load(_session.LocalSettingsPath, out _), config, "Enter the settings PIN to change stations"))
        {
            return;
        }

        DesignerViewModel stations = _designer();
        stations.Start(_session.Station is { } station ? new DesignContext(station.Id, _session.Products, _vm.SelectedTemplate?.Id, _vm.SelectedProduct?.Code) : null);
        if (fix is not null)
        {
            stations.OpenAt(fix);
        }

        new StationsWindow(stations, ownsWorkingCopy: true) { Owner = this, AtPassword = fix?.Password ?? false }.ShowDialog();

        // What was saved is what this station prints from now on.
        if (stations.SavedAny)
        {
            _vm.ReloadCommand.Execute(null);
        }
    }

    /// <summary>
    /// Where this computer's setup comes from (D8), behind the settings PIN. It opens when
    /// nothing has loaded too, since a shared site that cannot be reached is what it fixes;
    /// then the PIN is the one in the last copy this machine installed, or in its own site.
    /// </summary>
    private async void OnSharedSite(object sender, RoutedEventArgs e)
    {
        _vm.IsMenuOpen = false;
        if (OpenSharedSite(this, _session))
        {
            await _vm.LoadAsync(); // with the new settings
        }
    }

    /// <summary>The Sharing screen over <paramref name="owner"/>, after the PIN; true when it saved.</summary>
    internal static bool OpenSharedSite(Window owner, LabelSession session)
    {
        if (!PinWindow.Allows(owner, LocalSettings.Load(session.LocalSettingsPath, out _), PinConfig(session), "Enter the settings PIN to change where designs come from"))
        {
            return false;
        }

        return new SharedSiteWindow(new SharedSiteViewModel(session)) { Owner = owner }.ShowDialog() == true;
    }

    /// <summary>
    /// The configuration whose settings PIN is asked, even when nothing has loaded: the last
    /// copy of a shared site this machine installed, or its own site. A shared site that
    /// cannot be reached is what Sharing fixes, and a newer Gumption may be what fixes a
    /// site that does not load.
    /// </summary>
    private static LabelConfig PinConfig(LabelSession session) =>
        session.Config
        ?? (session.Following?.InstalledConfig is { } installed ? ConfigLoader.Load(installed).Config : null)
        ?? ConfigLoader.Load(session.OwnSite().Path).Config
        ?? new LabelConfig();

    /// <summary>The notice of a newer Gumption: About, which offers it (D11).</summary>
    private void OnUpdateNotice(object sender, RoutedEventArgs e) => OpenAbout();

    /// <summary>This machine's settings, behind the PIN if the configuration sets one.</summary>
    private async void OnSettings(object sender, RoutedEventArgs e)
    {
        _vm.IsMenuOpen = false;
        if (_session.Config is null)
        {
            MessageBox.Show(this, "The configuration has to load before this machine's settings can be changed.", "Settings");
            return;
        }

        LabelConfig config = _session.Config;
        if (_session.Local.PinRequired(config) &&
            new PinWindow("Enter the settings PIN", pin => _session.Local.PinMatches(config, pin)) { Owner = this }.ShowDialog() != true)
        {
            return;
        }

        var model = new SettingsViewModel(_session);
        var settings = new SettingsWindow(model, _session) { Owner = this };
        if (settings.ShowDialog() == true || settings.SharedSiteChanged)
        {
            await _vm.LoadAsync(); // with the new settings
        }
    }
}

/// <summary>Rows of the on-screen keyboards.</summary>
public static class KeyboardRows
{
    public static string[] Digits { get; } = ["1", "2", "3", "4", "5", "6", "7", "8", "9", "0"];

    public static string[] Top { get; } = ["Q", "W", "E", "R", "T", "Y", "U", "I", "O", "P"];

    public static string[] Middle { get; } = ["A", "S", "D", "F", "G", "H", "J", "K", "L"];

    public static string[] Bottom { get; } = ["Z", "X", "C", "V", "B", "N", "M", "-"];
}
