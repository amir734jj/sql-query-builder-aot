using System.Globalization;

namespace SqlQueryBuilderAot.Compatibility;

internal static class PlatformScalarTypes
{
    /// <summary>
    /// Checks whether a type is the runtime&apos;s DateOnly type.
    /// </summary>
    internal static bool IsDateOnly(Type type)
    {
        return IsCoreType(type, "System.DateOnly");
    }

    /// <summary>
    /// Checks whether a type is the runtime&apos;s TimeOnly type.
    /// </summary>
    internal static bool IsTimeOnly(Type type)
    {
        return IsCoreType(type, "System.TimeOnly");
    }

    /// <summary>
    /// Checks whether a type is the runtime&apos;s Half type.
    /// </summary>
    internal static bool IsHalf(Type type)
    {
        return IsCoreType(type, "System.Half");
    }

    /// <summary>
    /// Checks a type&apos;s full name and core assembly.
    /// </summary>
    private static bool IsCoreType(Type type, string name)
    {
        return type.Assembly == typeof(object).Assembly && type.FullName == name;
    }

    /// <summary>
    /// Formats a finite Half value using invariant round-trip formatting.
    /// </summary>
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
