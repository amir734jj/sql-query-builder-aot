// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Utilities;

using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Dialects;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces;
using SqlQueryBuilderAot.Models;

/// <summary>Gets or sets the ArithmeticProjection value.</summary>
/// <typeparam name="T">The t type.</typeparam>
internal static class ArithmeticProjection<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>
{
    /// <summary>
    /// Parses supported numeric operations, constants, and model properties into an arithmetic expression.
    /// </summary>
    /// <returns>The operation result.</returns>
    /// <param name="body">The body value.</param>
    /// <param name="parameter">The parameter value.</param>
    /// <param name="cache">The cache value.</param>
    /// <param name="dialect">The dialect value.</param>
    internal static ArithmeticExpression Parse(Expression body, ParameterExpression parameter, IMetadataCache cache, ISqlDialect dialect)
    {
        if (body is BinaryExpression { NodeType: ExpressionType.Add or ExpressionType.Subtract or ExpressionType.Multiply or ExpressionType.Divide } binary
            && IsNumeric(binary.Type)
            && (binary.Method is null || binary.Method.DeclaringType == typeof(decimal)))
        {
            var op = binary.NodeType switch
            {
                ExpressionType.Add => "+",
                ExpressionType.Subtract => "-",
                ExpressionType.Multiply => "*",
                ExpressionType.Divide => "/",
                _ => throw new InvalidOperationException(),
            };
            return new ArithmeticBinary(op, Parse(binary.Left, parameter, cache, dialect), Parse(binary.Right, parameter, cache, dialect));
        }

        if (body is ConstantExpression { Value: not null } constant && IsNumeric(constant.Type))
        {
            return new ArithmeticValue(constant.Value);
        }

        if (IsNumeric(body.Type) && (body is MemberExpression
            || (body is UnaryExpression { NodeType: ExpressionType.Convert, Method: null } nullable
                && Nullable.GetUnderlyingType(nullable.Type) == nullable.Operand.Type)))
        {
            var name = ModelMetadata<T>.GetColumnName(body, parameter, cache);
            return new ArithmeticColumn(new ColumnReference(name, ProjectionSource: typeof(T)));
        }

        if (dialect is not (SqliteDialect or PostgreSqlDialect or MySqlDialect or MariaDbDialect))
        {
            throw new NotSupportedException("This projection expression is not supported by the selected dialect.");
        }

        return ParseSafe(body, parameter, cache);
    }

    /// <summary>
    /// Parses expressions whose supported forms preserve C# semantics for mapped values.
    /// </summary>
    /// <param name="body">The body value.</param>
    /// <param name="parameter">The parameter value.</param>
    /// <param name="cache">The cache value.</param>
    /// <returns>The operation result.</returns>
    private static ArithmeticExpression ParseSafe(Expression body, ParameterExpression parameter, IMetadataCache cache)
    {
        if (body is BinaryExpression { NodeType: ExpressionType.Modulo, Method: null } modulo
            && IsSignedInteger(modulo.Type) && IsSimpleInteger(modulo.Left)
            && IsPositiveConstant(modulo.Right))
        {
            return new ArithmeticBinary("%", ParseSafe(modulo.Left, parameter, cache), ParseSafe(modulo.Right, parameter, cache));
        }

        if (body is UnaryExpression { NodeType: ExpressionType.Negate or ExpressionType.NegateChecked, Method: null } negate
            && IsSafeToNegate(negate.Operand))
        {
            return new ArithmeticUnary("-", ParseSafe(negate.Operand, parameter, cache));
        }

        if (body is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked, Method: null } conversion
            && IsWideningIntegerConversion(conversion))
        {
            return new ArithmeticCast(
                ParseSafe(conversion.Operand, parameter, cache),
                conversion.Type == typeof(long) ? ColumnType.BigInt : ColumnType.Integer);
        }

        if (body is MethodCallExpression { Method.DeclaringType: not null, Arguments.Count: 1 } call
            && call.Method.DeclaringType == typeof(Math) && call.Method.Name == nameof(Math.Abs)
            && IsSignedInteger(call.Type) && IsSafeToNegate(call.Arguments[0]))
        {
            return new ArithmeticFunction("ABS", ParseSafe(call.Arguments[0], parameter, cache));
        }

        if (body is BinaryExpression { NodeType: ExpressionType.Coalesce, Conversion: null } coalesce
            && IsSupportedScalar(coalesce.Type))
        {
            return new ArithmeticCoalesce(ParseSafe(coalesce.Left, parameter, cache), ParseSafe(coalesce.Right, parameter, cache));
        }

        if (body is ConditionalExpression conditional && IsSupportedScalar(conditional.Type))
        {
            return new ArithmeticConditional(
                ParseTest(conditional.Test, parameter, cache),
                ParseSafe(conditional.IfTrue, parameter, cache),
                ParseSafe(conditional.IfFalse, parameter, cache));
        }

        if (body is ConstantExpression constant && IsSupportedScalar(constant.Type))
        {
            return new ArithmeticValue(constant.Value);
        }

        if (body is MemberExpression && IsSupportedScalar(body.Type))
        {
            var name = ModelMetadata<T>.GetColumnName(body, parameter, cache);
            return new ArithmeticColumn(new ColumnReference(name, ProjectionSource: typeof(T)));
        }

        throw new ArgumentException("The projection cannot be translated with C# semantics.", nameof(body));
    }

    /// <summary>
    /// Parses integral comparisons used by conditional projections.
    /// </summary>
    /// <param name="test">The test value.</param>
    /// <param name="parameter">The parameter value.</param>
    /// <param name="cache">The cache value.</param>
    /// <returns>The operation result.</returns>
    private static ArithmeticExpression ParseTest(Expression test, ParameterExpression parameter, IMetadataCache cache)
    {
        if (test is BinaryExpression { Method: null } binary && IsSignedInteger(binary.Left.Type)
            && binary.Left.Type == binary.Right.Type && IsSimpleInteger(binary.Left) && IsSimpleInteger(binary.Right))
        {
            var op = binary.NodeType switch
            {
                ExpressionType.Equal => "=",
                ExpressionType.NotEqual => "<>",
                ExpressionType.GreaterThan => ">",
                ExpressionType.GreaterThanOrEqual => ">=",
                ExpressionType.LessThan => "<",
                ExpressionType.LessThanOrEqual => "<=",
                _ => throw new ArgumentException("The conditional test is not a supported comparison.", nameof(test)),
            };
            return new ArithmeticBinary(op, ParseSafe(binary.Left, parameter, cache), ParseSafe(binary.Right, parameter, cache));
        }

        throw new ArgumentException("Conditional tests require a comparison of non-nullable int or long values.", nameof(test));
    }

    /// <summary>
    /// Checks whether an integer expression is a direct property or literal.
    /// </summary>
    /// <param name="expression">The expression value.</param>
    /// <returns>The operation result.</returns>
    private static bool IsSimpleInteger(Expression expression) =>
        IsSignedInteger(expression.Type) && expression is MemberExpression or ConstantExpression;

    /// <summary>
    /// Checks whether a literal integer divisor is positive.
    /// </summary>
    /// <param name="expression">The expression value.</param>
    /// <returns>The operation result.</returns>
    private static bool IsPositiveConstant(Expression expression) =>
        expression is ConstantExpression { Value: int and > 0 }
        || expression is ConstantExpression { Value: long and > 0 };

    /// <summary>
    /// Checks whether negation and absolute value cannot overflow.
    /// </summary>
    /// <param name="expression">The expression value.</param>
    /// <returns>The operation result.</returns>
    private static bool IsSafeToNegate(Expression expression) => expression switch
    {
        UnaryExpression conversion when IsWideningIntegerConversion(conversion) => true,
        BinaryExpression { NodeType: ExpressionType.Modulo, Method: null } modulo =>
            IsSignedInteger(modulo.Type) && IsSimpleInteger(modulo.Left) && IsPositiveConstant(modulo.Right),
        ConstantExpression { Value: int value } => value != int.MinValue,
        ConstantExpression { Value: long value } => value != long.MinValue,
        _ => false,
    };

    /// <summary>
    /// Identifies conversions between integer types whose full source range fits the target.
    /// </summary>
    /// <param name="conversion">The conversion value.</param>
    /// <returns>The operation result.</returns>
    private static bool IsWideningIntegerConversion(UnaryExpression conversion)
    {
        if (conversion.NodeType is not (ExpressionType.Convert or ExpressionType.ConvertChecked) || conversion.Method is not null)
        {
            return false;
        }

        var source = conversion.Operand.Type;
        return (conversion.Type == typeof(int) && (source == typeof(byte) || source == typeof(sbyte)
                || source == typeof(short) || source == typeof(ushort)))
            || (conversion.Type == typeof(long) && (source == typeof(byte) || source == typeof(sbyte)
                || source == typeof(short) || source == typeof(ushort) || source == typeof(int) || source == typeof(uint)));
    }

    /// <summary>
    /// Checks supported integral types for operations with range restrictions.
    /// </summary>
    /// <param name="type">The type value.</param>
    /// <returns>The operation result.</returns>
    private static bool IsSignedInteger(Type type) => type == typeof(int) || type == typeof(long);

    /// <summary>
    /// Checks the scalar types supported by conditional and coalescing expressions.
    /// </summary>
    /// <param name="type">The type value.</param>
    /// <returns>The operation result.</returns>
    private static bool IsSupportedScalar(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        return type == typeof(string) || type == typeof(byte) || type == typeof(sbyte)
            || type == typeof(short) || type == typeof(ushort) || type == typeof(int)
            || type == typeof(uint) || type == typeof(long);
    }

    /// <summary>
    /// Checks whether a type is supported in arithmetic projections.
    /// </summary>
    /// <param name="type">The type value.</param>
    /// <returns>The operation result.</returns>
    private static bool IsNumeric(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        return type == typeof(byte) || type == typeof(sbyte) || type == typeof(short) || type == typeof(ushort)
            || type == typeof(int) || type == typeof(uint) || type == typeof(long) || type == typeof(ulong)
            || type == typeof(float) || type == typeof(double) || type == typeof(decimal);
    }
}
