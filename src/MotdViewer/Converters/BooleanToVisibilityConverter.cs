using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Data;

namespace MotdViewer.Converters;

/// <summary>
/// bool → Visibility. Set Invert="True" for the opposite mapping.
/// </summary>
public sealed class BooleanToVisibilityConverter : IValueConverter
{
    public bool Invert { get; set; }

    public object Convert(object value, Type targetType, object parameter, string language)
    {
        var flag = value is bool b && b;
        if (Invert)
        {
            flag = !flag;
        }

        return flag ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language)
        => value is Visibility.Visible;
}
