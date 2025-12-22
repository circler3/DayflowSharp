using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace DayflowSharp.Converters
{
    public sealed class PathToOpenFolderVisibilityConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            var path = value as string;
            if (string.IsNullOrWhiteSpace(path)) return Visibility.Collapsed;
            if (path.StartsWith("memimg://", StringComparison.OrdinalIgnoreCase)) return Visibility.Collapsed;
            return Visibility.Visible;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }
}
