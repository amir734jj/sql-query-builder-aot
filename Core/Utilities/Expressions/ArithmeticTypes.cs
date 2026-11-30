// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Utilities.Expressions;

/// <summary>Identifies numeric types shared by projection and predicate translation.</summary>
internal static class ArithmeticTypes
{
    /// <summary>Checks whether a type is a supported integral type.</summary>
    /// <param name="type">The operand type.</param>
    /// <returns>Whether the type is integral.</returns>
    internal static bool IsIntegral(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        return type == typeof(byte) || type == typeof(sbyte)
            || type == typeof(short) || type == typeof(ushort)
            || type == typeof(int) || type == typeof(uint)
            || type == typeof(long) || type == typeof(ulong);
    }

    /// <summary>Checks whether a type supports numeric translation.</summary>
    /// <param name="type">The operand type.</param>
    /// <returns>Whether the type is numeric.</returns>
    internal static bool IsNumeric(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        return IsIntegral(type) || type == typeof(float) || type == typeof(double) || type == typeof(decimal);
    }
}
