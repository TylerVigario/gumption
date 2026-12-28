using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using Gumption.Rendering;
using Gumption.Station.ViewModels;

namespace Gumption.Station;

/// <summary>
/// A message with the mark that says how much it matters, the marks of the product list
/// (D53): a red octagon for what stops something, an amber triangle for what is worth a look.
/// It takes no room when it has nothing to say, and is said when it changes (D55).
/// </summary>
/// <remarks>
/// Beside the field or the row it is about, it is a line of text. One that stands alone, away
/// from what it is about, is <see cref="IsBoxed"/>. Its text is a part of the screen and not
/// of a template, whose texts WPF leaves out of what a screen reader is shown.
/// </remarks>
public sealed class Notice : Border
{
    private const double MarkSize = 16;

    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(Notice), new PropertyMetadata(null, (d, _) => ((Notice)d).Show()));

    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(
        nameof(Kind), typeof(NoticeKind), typeof(Notice), new PropertyMetadata(NoticeKind.Problem, (d, _) => ((Notice)d).Dress()));

    public static readonly DependencyProperty IsBoxedProperty = DependencyProperty.Register(
        nameof(IsBoxed), typeof(bool), typeof(Notice), new PropertyMetadata(false, (d, _) => ((Notice)d).Dress()));

    public static readonly DependencyProperty SaidProperty = DependencyProperty.Register(
        nameof(Said), typeof(AutomationLiveSetting), typeof(Notice),
        new PropertyMetadata(AutomationLiveSetting.Polite, (d, e) => Announce.SetChanges(((Notice)d)._words, (AutomationLiveSetting)e.NewValue)));

    public static readonly DependencyProperty SaidAfterProperty = DependencyProperty.Register(
        nameof(SaidAfter), typeof(int), typeof(Notice), new PropertyMetadata(0, (d, e) => Announce.SetAfter(((Notice)d)._words, (int)e.NewValue)));

    private readonly TextBlock _words = new() { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    private readonly ContentControl _mark = new() { VerticalAlignment = VerticalAlignment.Top };

    public Notice()
    {
        _mark.SetResourceReference(StyleProperty, "StatusMark");
        DockPanel.SetDock(_mark, Dock.Left);
        Child = new DockPanel { Children = { _mark, _words } };
        Announce.SetChanges(_words, Said);
        Dress();
        Show();
        PlaceMark();
    }

    /// <summary>What it says; null or empty for nothing.</summary>
    public string? Text
    {
        get => (string?)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    /// <summary>What it asks of a person; a problem unless it is told otherwise.</summary>
    public NoticeKind Kind
    {
        get => (NoticeKind)GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    /// <summary>Whether it stands alone, and so is drawn in a box.</summary>
    public bool IsBoxed
    {
        get => (bool)GetValue(IsBoxedProperty);
        set => SetValue(IsBoxedProperty, value);
    }

    /// <summary>How a screen reader is told of it; Off in a row, which it is read with.</summary>
    public AutomationLiveSetting Said
    {
        get => (AutomationLiveSetting)GetValue(SaidProperty);
        set => SetValue(SaidProperty, value);
    }

    /// <summary>How long it must stand unchanged to be said, in milliseconds (<see cref="Announce"/>).</summary>
    public int SaidAfter
    {
        get => (int)GetValue(SaidAfterProperty);
        set => SetValue(SaidAfterProperty, value);
    }

    /// <summary>The mark of a kind of message, as <c>StatusMark</c> takes it: null for the ring of what is not known yet.</summary>
    public static PreflightStatus? MarkOf(NoticeKind kind) => kind switch
    {
        NoticeKind.Problem => PreflightStatus.Blocked,
        NoticeKind.Caution => PreflightStatus.Review,
        NoticeKind.Good => PreflightStatus.Ok,
        _ => null,
    };

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == TextElement.FontSizeProperty)
        {
            PlaceMark();
        }
    }

    private void Show()
    {
        Visibility = string.IsNullOrEmpty(Text) ? Visibility.Collapsed : Visibility.Visible;
        _words.Text = Text ?? string.Empty;
    }

    private void Dress()
    {
        _mark.Content = MarkOf(Kind);
        _mark.Visibility = Kind == NoticeKind.None ? Visibility.Collapsed : Visibility.Visible;
        if (Kind == NoticeKind.None)
        {
            _words.ClearValue(TextBlock.ForegroundProperty); // As the text around it.
        }
        else
        {
            _words.SetResourceReference(TextBlock.ForegroundProperty, IsBoxed ? "Ink" : Kind switch
            {
                NoticeKind.Problem => "Danger",
                NoticeKind.Caution => "Caution",
                NoticeKind.Good => "Go",
                _ => "Muted",
            });
        }

        if (!IsBoxed)
        {
            ClearValue(BackgroundProperty);
            ClearValue(BorderBrushProperty);
            (BorderThickness, Padding) = (default, default);
            return;
        }

        SetResourceReference(BackgroundProperty, Kind switch { NoticeKind.Problem => "DangerSoft", NoticeKind.Caution => "CautionSoft", _ => "Panel" });
        SetResourceReference(BorderBrushProperty, Kind switch { NoticeKind.Problem => "Danger", NoticeKind.Caution => "Amber", _ => "FieldLine" });
        (BorderThickness, CornerRadius, Padding) = (new Thickness(1), new CornerRadius(6), new Thickness(8, 5, 8, 5));
    }

    /// <summary>Beside the middle of the first line, at any size of text.</summary>
    private void PlaceMark()
    {
        if (_mark is not null)
        {
            double line = TextElement.GetFontSize(this) * _words.FontFamily.LineSpacing;
            _mark.Margin = new Thickness(0, Math.Max(0, (line - MarkSize) / 2), 8, 0);
        }
    }
}

/// <summary>The mark of a <see cref="NoticeKind"/>, for a message a screen draws itself.</summary>
public sealed class NoticeMark : IValueConverter
{
    public static NoticeMark Of { get; } = new();

    public object? Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is NoticeKind kind ? Notice.MarkOf(kind) : null;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>
/// The red octagon for a line that says what an action did, when it did not do it: such a
/// line begins with "Not" or "Could not", as in "NOT PRINTED: ..." and "Not saved: ...". Null for any other.
/// </summary>
public sealed class OutcomeMark : IValueConverter
{
    public static OutcomeMark Of { get; } = new();

    public object? Convert(object value, Type targetType, object parameter, CultureInfo culture) => Failed(value as string) ? PreflightStatus.Blocked : null;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();

    internal static bool Failed(string? outcome) => outcome is not null
        && (outcome.StartsWith("Not ", StringComparison.OrdinalIgnoreCase) || outcome.StartsWith("Could not ", StringComparison.Ordinal) || outcome.StartsWith("NOTHING PRINTED", StringComparison.Ordinal));
}
