// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Compatibility;

using System.Globalization;

/// <summary>
/// Recognizes scalar types unavailable at compile time on the target framework.
/// </summary>
internal static class PlatformScalarTypes
{
    /// <summary>
    /// Checks whether a type is the runtime&apos;s DateOnly type.
    /// </summary>
    /// <param name="type">The runtime type to inspect.</param>
    /// <returns>Whether the type is the runtime's DateOnly type.</returns>
    internal static bool IsDateOnly(Type type)
    {
        return IsCoreType(type, "System.DateOnly");
    }

    /// <summary>
    /// Checks whether a type is the runtime&apos;s TimeOnly type.
    /// </summary>
    /// <param name="type">The runtime type to inspect.</param>
    /// <returns>Whether the type is the runtime's TimeOnly type.</returns>
    internal static bool IsTimeOnly(Type type)
    {
        return IsCoreType(type, "System.TimeOnly");
    }

    /// <summary>
    /// Checks whether a type is the runtime&apos;s Half type.
    /// </summary>
    /// <param name="type">The runtime type to inspect.</param>
    /// <returns>Whether the type is the runtime's Half type.</returns>
    internal static bool IsHalf(Type type)
    {
        return IsCoreType(type, "System.Half");
    }

    /// <summary>
    /// Formats a finite Half value using invariant round-trip formatting.
    /// </summary>
    /// <param name="value">The Half value to format.</param>
    /// <returns>The invariant round-trip representation.</returns>
    internal static string FormatHalf(IFormattable value)
    {
        var text = value.ToString("R", CultureInfo.InvariantCulture);
        if (text is "NaN" or "Infinity" or "-Infinity")
        {
            throw new NotSupportedException("Non-finite Half values are not supported as SQL literals.");
        }

        return text;
    }

    /// <summary>
    /// Checks a type&apos;s full name and core assembly.
    /// </summary>
    /// <param name="type">The type value.</param>
    /// <param name="name">The name value.</param>
    /// <returns>The operation result.</returns>
    private static bool IsCoreType(Type type, string name)
    {
        return type.Assembly == typeof(object).Assembly && type.FullName == name;
    }
}
