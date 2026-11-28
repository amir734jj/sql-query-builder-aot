using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Interfaces;
using SqlQueryBuilderAot.Models;

namespace SqlQueryBuilderAot.Utilities;

internal static class ArithmeticProjection<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>
{
    /// <summary>
    /// Parses supported numeric operations, constants, and model properties into an arithmetic expression.
    /// </summary>
    internal static ArithmeticExpression Parse(Expression body, ParameterExpression parameter, IQueryCache cache)
    {
        if (body is BinaryExpression binary
            && binary.NodeType is ExpressionType.Add or ExpressionType.Subtract or ExpressionType.Multiply or ExpressionType.Divide
            && IsNumeric(binary.Type)
            && (binary.Method is null || binary.Method.DeclaringType == typeof(decimal)))
        {
            var op = binary.NodeType switch
            {
                ExpressionType.Add => "+",
                ExpressionType.Subtract => "-",
                ExpressionType.Multiply => "*",
                ExpressionType.Divide => "/",
                _ => throw new InvalidOperationException()
            };
            return new ArithmeticBinary(op, Parse(binary.Left, parameter, cache), Parse(binary.Right, parameter, cache));
        }

        if (body is ConstantExpression { Value: not null } constant && IsNumeric(constant.Type))
        {
            return new ArithmeticValue(constant.Value);
        }

        if (IsNumeric(body.Type))
        {
            var name = ModelMetadata<T>.GetColumnName(body, parameter, cache);
            return new ArithmeticColumn(new ColumnReference(name, ProjectionSource: typeof(T)));
        }

        throw new ArgumentException("Only numeric properties, numeric constants, and +, -, *, / are supported.", nameof(body));
    }

    /// <summary>
    /// Checks whether a type is supported in arithmetic projections.
    /// </summary>
    private static bool IsNumeric(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        return type == typeof(byte) || type == typeof(sbyte) || type == typeof(short) || type == typeof(ushort)
            || type == typeof(int) || type == typeof(uint) || type == typeof(long) || type == typeof(ulong)
            || type == typeof(float) || type == typeof(double) || type == typeof(decimal);
    }
}
