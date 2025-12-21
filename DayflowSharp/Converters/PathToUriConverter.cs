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
                if (path.StartsWith("mem://", StringComparison.OrdinalIgnoreCase))
                {
                    var id = path.Substring("mem://".Length);
                    if (System.Windows.Application.Current is App app)
                    {
                        var server = app.Services.GetService(typeof(Services.InMemoryMediaServer)) as Services.InMemoryMediaServer;
                        if (server != null && server.IsRunning) return server.GetVideoUri(id);
                    }
                    return null;
                }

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
