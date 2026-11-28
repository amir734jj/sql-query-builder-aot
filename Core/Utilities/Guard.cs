// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Utilities;

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

/// <summary>
/// Validates common argument requirements.
/// </summary>
internal static class Guard
{
    /// <summary>
    /// Throws if the supplied value is null.
    /// </summary>
    /// <param name="value">The value to validate.</param>
    /// <param name="paramName">The argument name used in an exception.</param>
    internal static void NotNull(
        [NotNull] object? value,
        [CallerArgumentExpression(nameof(value))] string? paramName = null)
    {
        if (value is null)
        {
            throw new ArgumentNullException(paramName);
        }
    }

    /// <summary>
    /// Throws if the supplied string is null, empty, or whitespace.
    /// </summary>
    /// <param name="value">The string to validate.</param>
    /// <param name="paramName">The argument name used in an exception.</param>
    internal static void NotNullOrWhiteSpace(
        [NotNull] string? value,
        [CallerArgumentExpression(nameof(value))] string? paramName = null)
    {
        NotNull(value, paramName);
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("The value cannot be empty or composed entirely of whitespace.", paramName);
        }
    }

    /// <summary>
    /// Throws if the supplied value is negative.
    /// </summary>
    /// <param name="value">The integer to validate.</param>
    /// <param name="paramName">The argument name used in an exception.</param>
    internal static void NotNegative(
        int value,
        [CallerArgumentExpression(nameof(value))] string? paramName = null)
    {
        if (value < 0)
        {
            throw new ArgumentOutOfRangeException(paramName, value, "The value must be non-negative.");
        }
    }
}
