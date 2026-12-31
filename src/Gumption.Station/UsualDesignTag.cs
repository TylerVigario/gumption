using System.Globalization;
using System.Windows.Data;
using Gumption.Configuration;

namespace Gumption.Station;

/// <summary>
/// Says of a design in the picker that it is the usual one for the product picked (D78):
/// "Usual", or nothing. With "named", its name first, for what UI Automation, and so a screen
/// reader, names its row.
/// </summary>
public sealed class UsualDesignTag : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        if (values.Length < 2 || values[0] is not TemplateSpec design)
        {
            return string.Empty;
        }

        bool usual = values[1] is TemplateSpec other && other.Id == design.Id;
        return parameter as string == "named" ? usual ? $"{design.Name}, usual" : design.Name
            : usual ? "Usual"
            : string.Empty;
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
