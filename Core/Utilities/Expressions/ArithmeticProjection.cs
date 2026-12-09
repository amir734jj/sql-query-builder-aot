// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Utilities.Expressions;

using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Caching;
using SqlQueryBuilderAot.Interfaces.Dialects;
using SqlQueryBuilderAot.Models.Expressions;
using SqlQueryBuilderAot.Models.Schema;
using SqlQueryBuilderAot.Utilities.Metadata;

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
        body = Unwrap(body);

        if (body is BinaryExpression { NodeType: ExpressionType.Add, Type: var addType, Method: not null } addition
            && addType == typeof(string) && addition.Method.DeclaringType == typeof(string))
        {
            if (dialect is not IArithmeticProjectionDialect)
            {
                throw new NotSupportedException("This projection expression is not supported by the selected dialect.");
            }

            return new ArithmeticFunction(
                "STR_CONCAT",
                [ParseStringOperand(addition.Left, parameter, cache, dialect), ParseStringOperand(addition.Right, parameter, cache, dialect)]);
        }

        if (body is BinaryExpression { NodeType: ExpressionType.Add or ExpressionType.Subtract or ExpressionType.Multiply or ExpressionType.Divide } binary
            && ArithmeticTypes.IsNumeric(binary.Type)
            && (binary.Method is null || binary.Method.DeclaringType == typeof(decimal)))
        {
            var op = binary.NodeType switch
            {
                ExpressionType.Add => "+",
                ExpressionType.Subtract => "-",
                ExpressionType.Multiply => "*",
                ExpressionType.Divide => ArithmeticTypes.IsIntegral(binary.Type) ? "DIV" : "/",
                _ => throw new InvalidOperationException(),
            };
            return ParseBinary(op, binary.Left, binary.Right, parameter, cache, dialect);
        }

        if (body is ConstantExpression { Value: not null } constant && ArithmeticTypes.IsNumeric(constant.Type))
        {
            return new ArithmeticValue(constant.Value);
        }

        if ((ArithmeticTypes.IsNumeric(body.Type) || body.Type == typeof(bool)) && ScalarExpressionFeatures.IsCapturedValue(body))
        {
            return new ArithmeticValue(ScalarExpressionFeatures.ReadValue(body));
        }

        if ((body is MemberExpression { Expression: var memberExpression } && memberExpression == parameter
                && (IsSupportedScalar(body.Type) || ArithmeticTypes.IsNumeric(body.Type)
                    || (Nullable.GetUnderlyingType(body.Type) ?? body.Type) == typeof(Guid)))
            || (ArithmeticTypes.IsNumeric(body.Type) && body is UnaryExpression { NodeType: ExpressionType.Convert, Method: null } nullable
                && Nullable.GetUnderlyingType(nullable.Type) == nullable.Operand.Type))
        {
            var name = ModelMetadata<T>.GetColumnName(body, parameter, cache);
            return new ArithmeticColumn(new ColumnReference(name, ProjectionSource: typeof(T)));
        }

        if (dialect is not IArithmeticProjectionDialect)
        {
            throw new NotSupportedException("This projection expression is not supported by the selected dialect.");
        }

        return ParseSafe(body, parameter, cache, dialect);
    }

    /// <summary>
    /// Parses expressions whose supported forms preserve C# semantics for mapped values.
    /// </summary>
    /// <param name="body">The body value.</param>
    /// <param name="parameter">The parameter value.</param>
    /// <param name="cache">The cache value.</param>
    /// <param name="dialect">The SQL dialect.</param>
    /// <returns>The operation result.</returns>
    private static ArithmeticExpression ParseSafe(Expression body, ParameterExpression parameter, IMetadataCache cache, ISqlDialect dialect)
    {
        body = Unwrap(body);
        if ((ArithmeticTypes.IsNumeric(body.Type) || body.Type == typeof(bool)) && ScalarExpressionFeatures.IsCapturedValue(body))
        {
            return new ArithmeticValue(ScalarExpressionFeatures.ReadValue(body));
        }

        if (ScalarExpressionFeatures.TryParse(body, expression => Parse(expression, parameter, cache, dialect), out var feature))
        {
            return feature;
        }

        if (body is BinaryExpression { NodeType: ExpressionType.Add or ExpressionType.Subtract or ExpressionType.Multiply or ExpressionType.Divide } binary
            && ((ArithmeticTypes.IsNumeric(binary.Type) && (binary.Method is null || binary.Method.DeclaringType == typeof(decimal)))
                || (binary is { NodeType: ExpressionType.Add, Type: var addType, Method.DeclaringType: var declaringType }
                    && addType == typeof(string) && declaringType == typeof(string))))
        {
            return Parse(body, parameter, cache, dialect);
        }

        if (body is MemberExpression && !ReferencesParameter(body, parameter)
            && (body.Type == typeof(DateTime) || body.Type == typeof(DateTimeOffset)))
        {
            return new ArithmeticValue(ReadCapturedValue(body));
        }

        if (body is BinaryExpression { NodeType: ExpressionType.Modulo, Method: null } modulo
            && IsSignedInteger(modulo.Type) && IsSimpleInteger(modulo.Left)
            && IsPositiveConstant(modulo.Right))
        {
            return ParseBinary("%", modulo.Left, modulo.Right, parameter, cache, dialect);
        }

        if (body is UnaryExpression { NodeType: ExpressionType.Negate or ExpressionType.NegateChecked, Method: null } negate
            && IsSafeToNegate(negate.Operand))
        {
            return new ArithmeticUnary("-", ParseSafe(negate.Operand, parameter, cache, dialect));
        }

        if (body is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked, Method: null } conversion
            && ArithmeticTypes.GetWideningIntegerCastType(conversion) is { } castType)
        {
            return new ArithmeticCast(
                ParseSafe(conversion.Operand, parameter, cache, dialect),
                castType);
        }

        if (body is MethodCallExpression { Method.DeclaringType: not null, Arguments.Count: 1 } call
            && call.Method.DeclaringType == typeof(Math) && call.Method.Name == nameof(Math.Abs)
            && IsSignedInteger(call.Type) && IsSafeToNegate(call.Arguments[0]))
        {
            return new ArithmeticFunction("ABS", ParseSafe(call.Arguments[0], parameter, cache, dialect));
        }

        if (body is MethodCallExpression callMethod
            && TryParseStringMethod(callMethod, parameter, cache, dialect, out var stringFunction))
        {
            return stringFunction;
        }

        if (body is MethodCallExpression dateCall
            && TryParseDateMethod(dateCall, parameter, cache, dialect, out var dateFunction))
        {
            return dateFunction;
        }

        if (body is BinaryExpression { NodeType: ExpressionType.Coalesce, Conversion: null } coalesce
            && IsSupportedScalar(coalesce.Type))
        {
            return new ArithmeticCoalesce(
                ParseSafe(coalesce.Left, parameter, cache, dialect),
                ParseSafe(coalesce.Right, parameter, cache, dialect));
        }

        if (body is ConstantExpression constant && IsSupportedScalar(constant.Type))
        {
            return new ArithmeticValue(constant.Value);
        }

        if (body is MemberExpression datePart && TryParseDatePart(datePart, parameter, cache, dialect, out var part))
        {
            return part;
        }

        if (body is MemberExpression && ReferencesParameter(body, parameter) && IsSupportedScalar(body.Type))
        {
            var name = ModelMetadata<T>.GetColumnName(body, parameter, cache);
            return new ArithmeticColumn(new ColumnReference(name, ProjectionSource: typeof(T)));
        }

        throw new ArgumentException("The projection cannot be translated with C# semantics.", nameof(body));
    }

    private static bool TryParseStringMethod(
        MethodCallExpression call,
        ParameterExpression parameter,
        IMetadataCache cache,
        ISqlDialect dialect,
        out ArithmeticExpression result)
    {
        result = null!;
        if (call.Object is null && call.Method.DeclaringType == typeof(string)
            && call.Method.Name == nameof(string.Concat))
        {
            var operands = call.Arguments.ToArray();
            if (operands is [NewArrayExpression { NodeType: ExpressionType.NewArrayInit } array]
                && array.Type == typeof(string[]))
            {
                operands = array.Expressions.ToArray();
            }
            else if (operands.Length < 2)
            {
                throw new ArgumentException("Concatenation requires string operands or an inline string array.", nameof(call));
            }

            if (operands.Any(operand => operand.Type != typeof(string)))
            {
                throw new ArgumentException("Concatenation requires string operands.", nameof(call));
            }

            if (operands.Length == 0)
            {
                result = new ArithmeticValue(string.Empty);
                return true;
            }

            if (operands.Length == 1)
            {
                result = new ArithmeticCoalesce(
                    ParseStringOperand(operands[0], parameter, cache, dialect), new ArithmeticValue(string.Empty));
                return true;
            }

            result = new ArithmeticFunction(
                "STR_CONCAT",
                operands.Select(operand => ParseStringOperand(operand, parameter, cache, dialect)).ToArray());
            return true;
        }

        if (ScalarExpressionFeatures.TryParseStringPredicate(
            call, expression => Parse(expression, parameter, cache, dialect), out result))
        {
            return true;
        }

        if (call.Object is null || call.Object.Type != typeof(string) || call.Method.DeclaringType != typeof(string))
        {
            return false;
        }

        return ScalarExpressionFeatures.TryParseStringMethod(
            call, expression => Parse(expression, parameter, cache, dialect), out result);
    }

    private static ArithmeticExpression ParseStringOperand(
        Expression operand, ParameterExpression parameter, IMetadataCache cache, ISqlDialect dialect)
    {
        if (operand.Type != typeof(string))
        {
            throw new ArgumentException("Concatenation supports only strings; object formatting is not portable.", nameof(operand));
        }

        return operand is MemberExpression && !ReferencesParameter(operand, parameter)
            ? new ArithmeticValue(ReadCapturedValue(operand))
            : Parse(operand, parameter, cache, dialect);
    }

    private static ArithmeticExpression ParseBinary(
        string op,
        Expression left,
        Expression right,
        ParameterExpression parameter,
        IMetadataCache cache,
        ISqlDialect dialect)
    {
        if (dialect is not IArithmeticProjectionDialect arithmeticDialect
            || !arithmeticDialect.SupportsArithmeticBinaryOperator(op))
        {
            throw new NotSupportedException($"The SQL dialect does not support the {op} arithmetic projection operator.");
        }

        return new ArithmeticBinary(op, Parse(left, parameter, cache, dialect), Parse(right, parameter, cache, dialect));
    }

    private static bool TryParseDatePart(
        MemberExpression member,
        ParameterExpression parameter,
        IMetadataCache cache,
        ISqlDialect dialect,
        out ArithmeticExpression result)
    {
        result = null!;
        if (member.Expression is null || member.Member.DeclaringType is not { } declaringType
            || (declaringType != typeof(DateTime) && declaringType != typeof(DateTimeOffset) && !IsDateOnly(declaringType)))
        {
            return false;
        }

        var part = member.Member.Name switch
        {
            nameof(DateTime.Year) => "YEAR",
            nameof(DateTime.Month) => "MONTH",
            nameof(DateTime.Day) => "DAY",
            nameof(DateTime.Hour) when !IsDateOnly(declaringType) => "HOUR",
            nameof(DateTime.Minute) when !IsDateOnly(declaringType) => "MINUTE",
            nameof(DateTime.Second) when !IsDateOnly(declaringType) => "SECOND",
            _ => null,
        };
        if (part is null)
        {
            return false;
        }

        result = new ArithmeticFunction(
            "DATEPART_" + part,
            ParseDateOperand(member.Expression, parameter, cache, dialect, declaringType));
        return true;
    }

    private static bool TryParseDateMethod(
        MethodCallExpression call,
        ParameterExpression parameter,
        IMetadataCache cache,
        ISqlDialect dialect,
        out ArithmeticExpression result)
    {
        result = null!;
        if (call.Object is null || call.Method.DeclaringType is not { } declaringType
            || (declaringType != typeof(DateTime) && declaringType != typeof(DateTimeOffset) && !IsDateOnly(declaringType))
            || call.Arguments.Count != 1)
        {
            return false;
        }

        var method = call.Method.Name switch
        {
            nameof(DateTime.AddDays) => "DAYS",
            nameof(DateTime.AddMonths) => "MONTHS",
            nameof(DateTime.AddYears) => "YEARS",
            nameof(DateTime.AddHours) when !IsDateOnly(declaringType) => "HOURS",
            nameof(DateTime.AddMinutes) when !IsDateOnly(declaringType) => "MINUTES",
            nameof(DateTime.AddSeconds) when !IsDateOnly(declaringType) => "SECONDS",
            _ => null,
        };
        if (method is null)
        {
            return false;
        }

        var amount = ReadCapturedValue(call.Arguments[0]);
        var dateOnly = IsDateOnly(declaringType);
        if (method is "MONTHS" or "YEARS" || dateOnly)
        {
            if (amount is not int)
            {
                throw new ArgumentException("DateOnly arithmetic and AddMonths/AddYears require an integer argument.", nameof(call));
            }
        }
        else if (amount is not (int or double))
        {
            throw new ArgumentException("DateTime/DateTimeOffset date arithmetic requires an integer or double argument.", nameof(call));
        }

        if (amount is double number && (double.IsNaN(number) || double.IsInfinity(number)))
        {
            throw new ArgumentOutOfRangeException(nameof(call), "Date arithmetic requires a finite amount.");
        }

        result = new ArithmeticFunction(
            $"DATEADD_{method}_{(dateOnly ? "DATEONLY" : "DATETIME")}",
            [ParseDateOperand(call.Object, parameter, cache, dialect, declaringType), new ArithmeticValue(amount)]);
        if (declaringType == typeof(DateTimeOffset))
        {
            result = new ArithmeticFunction("DATE_OFFSET_RESULT", result);
        }

        return true;
    }

    private static ArithmeticExpression ParseDateOperand(
        Expression operand, ParameterExpression parameter, IMetadataCache cache, ISqlDialect dialect, Type declaringType)
    {
        if (declaringType == typeof(DateTimeOffset)
            && dialect is not IArithmeticProjectionDialect { SupportsDateTimeOffsetArithmetic: true })
        {
            throw new NotSupportedException("The SQL dialect does not support DateTimeOffset date operations with UTC semantics.");
        }

        var result = Parse(operand, parameter, cache, dialect);
        return declaringType == typeof(DateTimeOffset)
            ? new ArithmeticFunction("DATE_OFFSET_UTC", result)
            : result;
    }

    private static object? ReadCapturedValue(Expression expression) => ScalarExpressionFeatures.ReadValue(Unwrap(expression));

    private static bool ReferencesParameter(Expression expression, ParameterExpression parameter)
    {
        var found = false;
        new ParameterFinder(parameter, () => found = true).Visit(expression);
        return found;
    }

    private static Expression Unwrap(Expression expression)
    {
        while (expression is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked, Method: null } conversion
            && (conversion.Type == typeof(object) || Nullable.GetUnderlyingType(conversion.Type) == conversion.Operand.Type))
        {
            expression = conversion.Operand;
        }

        return expression;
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
    private static bool IsWideningIntegerConversion(UnaryExpression conversion) =>
        ArithmeticTypes.GetWideningIntegerCastType(conversion) is not null;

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
        return ArithmeticTypes.IsNumeric(type) || type == typeof(bool) || type == typeof(string) || type == typeof(DateTime)
            || type == typeof(DateTimeOffset) || IsDateOnly(type);
    }

    private static bool IsDateOnly(Type type) => type.FullName == "System.DateOnly";

    private sealed class ParameterFinder(ParameterExpression parameter, Action found) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node)
        {
            if (node == parameter)
            {
                found();
            }

            return node;
        }
    }
}
