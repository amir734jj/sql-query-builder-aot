// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Utilities.Expressions;

using System.Linq.Expressions;
using SqlQueryBuilderAot.Enums;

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

    /// <summary>Gets the SQL cast type for a supported widening numeric conversion.</summary>
    /// <param name="expression">The conversion expression.</param>
    /// <returns>The SQL cast type, or <see langword="null"/> when the conversion is not supported.</returns>
    internal static ColumnType? GetWideningNumericCastType(Expression expression)
    {
        if (expression is not UnaryExpression conversion
            || conversion.NodeType is not (ExpressionType.Convert or ExpressionType.ConvertChecked)
            || conversion.Method is not null)
        {
            return null;
        }

        var source = conversion.Operand.Type;
        if (conversion.Type == typeof(int) && (source == typeof(byte) || source == typeof(sbyte)
            || source == typeof(short) || source == typeof(ushort)))
        {
            return ColumnType.Integer;
        }

        if (conversion.Type == typeof(long) && (source == typeof(byte) || source == typeof(sbyte)
            || source == typeof(short) || source == typeof(ushort) || source == typeof(int) || source == typeof(uint)))
        {
            return ColumnType.BigInt;
        }

        if (conversion.Type == typeof(float) && IsIntegral(source))
        {
            return ColumnType.Real;
        }

        if (conversion.Type == typeof(double) && (IsIntegral(source) || source == typeof(float)))
        {
            return ColumnType.Double;
        }

        if (conversion.Type == typeof(decimal) && IsIntegral(source))
        {
            return ColumnType.Decimal;
        }

        return null;
    }

    /// <summary>Gets the SQL cast type for the integer widening casts used in projections.</summary>
    /// <param name="expression">The conversion expression.</param>
    /// <returns>The SQL cast type, or <see langword="null"/> when the conversion is not supported.</returns>
    internal static ColumnType? GetWideningIntegerCastType(Expression expression)
    {
        if (expression is not UnaryExpression conversion
            || conversion.NodeType is not (ExpressionType.Convert or ExpressionType.ConvertChecked)
            || conversion.Method is not null)
        {
            return null;
        }

        var source = conversion.Operand.Type;
        if (conversion.Type == typeof(int) && (source == typeof(byte) || source == typeof(sbyte)
            || source == typeof(short) || source == typeof(ushort)))
        {
            return ColumnType.Integer;
        }

        if (conversion.Type == typeof(long) && (source == typeof(byte) || source == typeof(sbyte)
            || source == typeof(short) || source == typeof(ushort) || source == typeof(int) || source == typeof(uint)))
        {
            return ColumnType.BigInt;
        }

        return null;
    }
}
