using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace SqlQueryBuilderAot.Utilities;

internal static class Guard
{
    internal static void NotNull([NotNull] object? value,
        [CallerArgumentExpression(nameof(value))] string? paramName = null)
    {
        if (value is null)
        {
            throw new ArgumentNullException(paramName);
        }
    }

    internal static void NotNullOrWhiteSpace([NotNull] string? value,
        [CallerArgumentExpression(nameof(value))] string? paramName = null)
    {
        NotNull(value, paramName);
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("The value cannot be empty or composed entirely of whitespace.", paramName);
        }
    }

    internal static void NotNegative(int value,
        [CallerArgumentExpression(nameof(value))] string? paramName = null)
    {
        if (value < 0)
        {
            throw new ArgumentOutOfRangeException(paramName, value, "The value must be non-negative.");
        }
    }
}
