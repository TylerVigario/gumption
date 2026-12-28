using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using Gumption.Station.Services;

namespace Gumption.Station;

/// <summary>About Gumption: its build, copyright, licence and notices, over an <see cref="ViewModels.AboutViewModel"/>.</summary>
public partial class AboutPanel : UserControl
{
    public AboutPanel() => InitializeComponent();
}

/// <summary>
/// Text to read, such as the licence, as a document to show: each run of lines between
/// blank ones a paragraph, its lines kept apart, in the screen's own font, left-aligned.
/// The text comes flowed (<see cref="LegalNotices.Flow"/>), so each paragraph wraps to the
/// width it is shown at. Bound to the text and its title: the title names the document for
/// a screen reader, which UI Automation holds as an element of its own inside the viewer
/// showing it, and must name differently from the viewer.
/// </summary>
public sealed class ReadingDocument : IMultiValueConverter
{
    public static ReadingDocument Instance { get; } = new();

    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        string text = values.Length > 0 ? values[0] as string ?? string.Empty : string.Empty;
        string title = values.Length > 1 ? values[1] as string ?? string.Empty : string.Empty;
        var document = new FlowDocument
        {
            FontFamily = new FontFamily("Segoe UI"),
            TextAlignment = TextAlignment.Left,
            PagePadding = new Thickness(0, 12, 16, 12),
        };
        document.SetResourceReference(FlowDocument.FontSizeProperty, "Text15");
        AutomationProperties.SetName(document, title);
        Paragraph? paragraph = null;
        foreach (string line in text.ReplaceLineEndings("\n").Split('\n'))
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                paragraph = null;
                continue;
            }

            if (paragraph is null)
            {
                paragraph = new Paragraph { Margin = new Thickness(0, 0, 0, 12) };
                document.Blocks.Add(paragraph);
            }
            else
            {
                paragraph.Inlines.Add(new LineBreak());
            }

            paragraph.Inlines.Add(new Run(line));
        }

        return document;
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
