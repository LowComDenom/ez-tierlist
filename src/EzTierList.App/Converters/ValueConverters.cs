using EzTierList.App.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Data;

namespace EzTierList.App.Converters;

public sealed class BoolToVisibilityConverter : IValueConverter
{
    public object Convert(object v, Type t, object p, string l) => v is true ? Visibility.Visible : Visibility.Collapsed;
    public object ConvertBack(object v, Type t, object p, string l) => v is Visibility.Visible;
}

public sealed class InverseBoolToVisibilityConverter : IValueConverter
{
    public object Convert(object v, Type t, object p, string l) => v is true ? Visibility.Collapsed : Visibility.Visible;
    public object ConvertBack(object v, Type t, object p, string l) => v is not Visibility.Visible;
}

public sealed class NotEmptyStringToVisibilityConverter : IValueConverter
{
    public object Convert(object v, Type t, object p, string l) => v is string s && !string.IsNullOrWhiteSpace(s) ? Visibility.Visible : Visibility.Collapsed;
    public object ConvertBack(object v, Type t, object p, string l) => throw new NotSupportedException();
}

public sealed class HexToBrushConverter : IValueConverter
{
    public object Convert(object v, Type t, object p, string l) => ColorHelperEx.ToBrush(v as string);
    public object ConvertBack(object v, Type t, object p, string l) => throw new NotSupportedException();
}

public sealed class HexToContrastBrushConverter : IValueConverter
{
    public object Convert(object v, Type t, object p, string l) => ColorHelperEx.GetContrastBrush(v as string);
    public object ConvertBack(object v, Type t, object p, string l) => throw new NotSupportedException();
}
