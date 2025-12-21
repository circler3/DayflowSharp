using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace DayflowSharp.Converters
{
    // Returns Visibility.Visible when path starts with memimg:// (or hidden when inverted).
    // Pass parameter "invert" (case-insensitive) to invert.
    public sealed class MemImgPathToVisibilityConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            var path = value as string;
            var isMemImg = !string.IsNullOrWhiteSpace(path) && path.StartsWith("memimg://", StringComparison.OrdinalIgnoreCase);

            var invert = parameter is string s && s.Equals("invert", StringComparison.OrdinalIgnoreCase);
            if (invert) isMemImg = !isMemImg;

            return isMemImg ? Visibility.Visible : Visibility.Collapsed;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }
}
