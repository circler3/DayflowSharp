using System;
using System.Globalization;
using System.Windows.Data;
using DayflowSharp.Models;

namespace DayflowSharp.Converters
{
    public sealed class ActivityDurationTextConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is not TimelineActivity a) return string.Empty;

            var dur = a.End - a.Start;
            if (dur.TotalSeconds < 0) dur = TimeSpan.Zero;

            var totalMinutes = (int)Math.Round(dur.TotalMinutes);
            if (totalMinutes <= 0) return "<1分钟";

            if (totalMinutes < 60) return $"{totalMinutes}分钟";

            var hours = totalMinutes / 60;
            var minutes = totalMinutes % 60;
            return minutes == 0 ? $"{hours}小时" : $"{hours}小时{minutes:D2}分钟";
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }
}
