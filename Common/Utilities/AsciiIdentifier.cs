// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Utilities;

/// <summary>Provides SQLite's ASCII-only identifier folding for runtime and compiler validation.</summary>
internal static class AsciiIdentifier
{
    /// <summary>Compares identifiers without changing the case of non-ASCII characters.</summary>
    /// <param name="left">The first identifier.</param>
    /// <param name="right">The second identifier.</param>
    /// <returns>Whether the identifiers match.</returns>
    internal static bool Equals(string? left, string? right)
    {
        if (ReferenceEquals(left, right))
        {
            return true;
        }

        if (left is null || right is null || left.Length != right.Length)
        {
            return false;
        }

        for (var index = 0; index < left.Length; index++)
        {
            if (Fold(left[index]) != Fold(right[index]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Folds an ASCII uppercase letter to lowercase.</summary>
    /// <param name="value">The identifier character.</param>
    /// <returns>The folded character.</returns>
    internal static char Fold(char value) => value is >= 'A' and <= 'Z' ? (char)(value + ('a' - 'A')) : value;
}
