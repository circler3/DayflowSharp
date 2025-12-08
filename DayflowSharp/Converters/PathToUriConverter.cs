using System;
using System.Globalization;
using System.IO;
using System.Windows.Data;

namespace DayflowSharp.Converters
{
    public class PathToUriConverter : IValueConverter
    {
        public object? Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            var path = value as string;
            if (string.IsNullOrEmpty(path)) return null;
            try
            {
                if (File.Exists(path))
                {
                    return new Uri(path);
                }
                return null;
            }
            catch
            {
                return null;
            }
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }
}
