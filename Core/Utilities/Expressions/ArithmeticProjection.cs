// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Utilities.Expressions;

using System.Linq.Expressions;
using System.Reflection;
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
            && IsNumeric(binary.Type)
            && (binary.Method is null || binary.Method.DeclaringType == typeof(decimal)))
        {
            var op = binary.NodeType switch
            {
                ExpressionType.Add => "+",
                ExpressionType.Subtract => "-",
                ExpressionType.Multiply => "*",
                ExpressionType.Divide => IsIntegral(binary.Type) ? "DIV" : "/",
                _ => throw new InvalidOperationException(),
            };
            return new ArithmeticBinary(op, Parse(binary.Left, parameter, cache, dialect), Parse(binary.Right, parameter, cache, dialect));
        }

        if (body is ConstantExpression { Value: not null } constant && IsNumeric(constant.Type))
        {
            return new ArithmeticValue(constant.Value);
        }

        if ((body is MemberExpression { Expression: var memberExpression } && memberExpression == parameter
                && (IsSupportedScalar(body.Type) || IsNumeric(body.Type)))
            || (IsNumeric(body.Type) && body is UnaryExpression { NodeType: ExpressionType.Convert, Method: null } nullable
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
        if (body is BinaryExpression { NodeType: ExpressionType.Add or ExpressionType.Subtract or ExpressionType.Multiply or ExpressionType.Divide } binary
            && ((IsNumeric(binary.Type) && (binary.Method is null || binary.Method.DeclaringType == typeof(decimal)))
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
            return new ArithmeticBinary("%", ParseSafe(modulo.Left, parameter, cache, dialect), ParseSafe(modulo.Right, parameter, cache, dialect));
        }

        if (body is UnaryExpression { NodeType: ExpressionType.Negate or ExpressionType.NegateChecked, Method: null } negate
            && IsSafeToNegate(negate.Operand))
        {
            return new ArithmeticUnary("-", ParseSafe(negate.Operand, parameter, cache, dialect));
        }

        if (body is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked, Method: null } conversion
            && IsWideningIntegerConversion(conversion))
        {
            return new ArithmeticCast(
                ParseSafe(conversion.Operand, parameter, cache, dialect),
                conversion.Type == typeof(long) ? ColumnType.BigInt : ColumnType.Integer);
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

        if (body is ConditionalExpression conditional && IsSupportedScalar(conditional.Type))
        {
            return new ArithmeticConditional(
                ParseTest(conditional.Test, parameter, cache, dialect),
                ParseSafe(conditional.IfTrue, parameter, cache, dialect),
                ParseSafe(conditional.IfFalse, parameter, cache, dialect));
        }

        if (body is ConstantExpression constant && IsSupportedScalar(constant.Type))
        {
            return new ArithmeticValue(constant.Value);
        }

        if (body is MemberExpression length && length.Member.Name == nameof(string.Length)
            && length.Expression?.Type == typeof(string))
        {
            return new ArithmeticFunction("STR_LENGTH", ParseSafe(length.Expression, parameter, cache, dialect));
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

    /// <summary>
    /// Parses integral comparisons used by conditional projections.
    /// </summary>
    /// <param name="test">The test value.</param>
    /// <param name="parameter">The parameter value.</param>
    /// <param name="cache">The cache value.</param>
    /// <param name="dialect">The SQL dialect.</param>
    /// <returns>The operation result.</returns>
    private static ArithmeticExpression ParseTest(Expression test, ParameterExpression parameter, IMetadataCache cache, ISqlDialect dialect)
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
            return new ArithmeticBinary(
                op,
                ParseSafe(binary.Left, parameter, cache, dialect),
                ParseSafe(binary.Right, parameter, cache, dialect));
        }

        throw new ArgumentException("Conditional tests require a comparison of non-nullable int or long values.", nameof(test));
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
            if (operands.Length == 1 && operands[0] is NewArrayExpression { NodeType: ExpressionType.NewArrayInit } array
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

        if (call.Object is null || call.Object.Type != typeof(string) || call.Method.DeclaringType != typeof(string))
        {
            return false;
        }

        var name = call.Method.Name switch
        {
            nameof(string.ToUpper) when call.Arguments.Count == 0 => "STR_UPPER",
            nameof(string.ToLower) when call.Arguments.Count == 0 => "STR_LOWER",
            nameof(string.Trim) when call.Arguments.Count == 0 => "STR_TRIM",
            nameof(string.Substring) when call.Arguments.Count is 1 or 2 => "STR_SUBSTRING",
            nameof(string.Contains) when call.Arguments.Count == 1 && call.Arguments[0].Type == typeof(string) => "STR_CONTAINS",
            nameof(string.StartsWith) when call.Arguments.Count == 1 && call.Arguments[0].Type == typeof(string) => "STR_STARTS_WITH",
            nameof(string.EndsWith) when call.Arguments.Count == 1 && call.Arguments[0].Type == typeof(string) => "STR_ENDS_WITH",
            _ => null,
        };
        if (name is null)
        {
            return false;
        }

        var arguments = new List<ArithmeticExpression> { Parse(call.Object, parameter, cache, dialect) };
        if (name == "STR_SUBSTRING")
        {
            var start = ReadNonNegativeInt(call.Arguments[0]);
            arguments.Add(new ArithmeticValue(checked(start + 1)));
            if (call.Arguments.Count == 2)
            {
                arguments.Add(new ArithmeticValue(ReadNonNegativeInt(call.Arguments[1])));
            }
        }
        else if (call.Arguments.Count > 0)
        {
            var value = ReadCapturedValue(call.Arguments[0]);
            if (value is not string)
            {
                throw new ArgumentException("String functions require a non-null string argument.", nameof(call));
            }

            arguments.Add(new ArithmeticValue(value));
        }

        result = new ArithmeticFunction(name, arguments.ToArray());
        return true;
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
            throw new ArgumentException("DateTime/DateTimeOffset.AddDays requires an integer or double argument.", nameof(call));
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

    private static int ReadNonNegativeInt(Expression expression)
    {
        var value = ReadCapturedValue(expression);
        return value is int { } integer && integer >= 0
            ? integer
            : throw new ArgumentException("Substring indexes and lengths must be non-negative integer constants.", nameof(expression));
    }

    private static object? ReadCapturedValue(Expression expression)
    {
        expression = Unwrap(expression);
        return expression switch
        {
            ConstantExpression constant => constant.Value,
            UnaryExpression { NodeType: ExpressionType.Convert, Method: null, Type: var targetType, Operand.Type: var sourceType } conversion
                when targetType == typeof(double) && sourceType == typeof(int) =>
                    Convert.ToDouble(ReadCapturedValue(conversion.Operand), System.Globalization.CultureInfo.InvariantCulture),
            MemberExpression { Member: FieldInfo field, Expression: not null } member =>
                field.GetValue(ReadCapturedValue(member.Expression)),
            _ => throw new ArgumentException("Function arguments must be constants or captured fields.", nameof(expression)),
        };
    }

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

    private static bool IsIntegral(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        return type == typeof(byte) || type == typeof(sbyte)
            || type == typeof(short) || type == typeof(ushort)
            || type == typeof(int) || type == typeof(uint)
            || type == typeof(long) || type == typeof(ulong);
    }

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
            || type == typeof(uint) || type == typeof(long) || type == typeof(DateTime)
            || type == typeof(DateTimeOffset) || IsDateOnly(type);
    }

    private static bool IsDateOnly(Type type) => type.FullName == "System.DateOnly";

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
