using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Windows.Data;

namespace Mapper_v1.Converters;

public class TimespanFormatConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is TimeSpan ts)
        {
            return ts.TotalSeconds.ToString("0.###", culture);
        }
        return 5;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (double.TryParse(value?.ToString(), NumberStyles.Any, culture, out double result))
        {
            // Enforce a minimum of 1 second (or 1000 if using milliseconds)
            double clamped = Math.Max(1.0, result);
            return TimeSpan.FromSeconds(clamped);
        }

        // Optional: default to 5 second if the user clears the box completely
        return TimeSpan.FromSeconds(5);
    }
}
