using System;
using System.Globalization;
using Avalonia.Data.Converters;

namespace DayflowSharp.Avalonia.Converters;

public sealed class DateTimeToDateTimeOffsetConverter : IValueConverter
{
    public static DateTimeToDateTimeOffsetConverter Instance { get; } = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is DateTime dt)
        {
            // Treat as local date.
            return new DateTimeOffset(dt);
        }

        return null;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is DateTimeOffset dto)
        {
            return dto.DateTime.Date;
        }

        if (value is DateTime dt)
        {
            return dt.Date;
        }

        return DateTime.Today;
    }
}
