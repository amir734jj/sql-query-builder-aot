using System.Globalization;

namespace SqlQueryBuilderAot.Compatibility;

internal static class PlatformScalarTypes
{
    internal static bool IsDateOnly(Type type)
    {
        return IsCoreType(type, "System.DateOnly");
    }

    internal static bool IsTimeOnly(Type type)
    {
        return IsCoreType(type, "System.TimeOnly");
    }

    internal static bool IsHalf(Type type)
    {
        return IsCoreType(type, "System.Half");
    }

    private static bool IsCoreType(Type type, string name)
    {
        return type.Assembly == typeof(object).Assembly && type.FullName == name;
    }

    internal static string FormatHalf(IFormattable value)
    {
        var text = value.ToString("R", CultureInfo.InvariantCulture);
        if (text is "NaN" or "Infinity" or "-Infinity")
        {
            throw new NotSupportedException("Non-finite Half values are not supported as SQL literals.");
        }

        return text;
    }
}
