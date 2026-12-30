using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia.Data.Converters;

namespace PasswordManager.Converters;

public class PasswordMaskConverter : IMultiValueConverter
{
    public object? Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture)
    {
        if (values.Count < 2)
            return string.Empty;

        var password = values[0] as string ?? string.Empty;
        var isVisible = values[1] is bool b && b;

        if (string.IsNullOrEmpty(password))
            return string.Empty;

        return isVisible ? password : "••••••••";
    }
}
