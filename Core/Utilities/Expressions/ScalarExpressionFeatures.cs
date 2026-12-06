// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Utilities.Expressions;

using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using SqlQueryBuilderAot.Models.Expressions;

/// <summary>Translates scalar features shared by projections and predicates without executing user code.</summary>
internal static class ScalarExpressionFeatures
{
    /// <summary>Checks whether a value consists only of constants, instance fields, and numeric conversions.</summary>
    /// <param name="expression">The value expression.</param>
    /// <returns>Whether the value can be read without invoking user code.</returns>
    internal static bool IsCapturedValue(Expression expression) => expression switch
    {
        ConstantExpression => true,
        MemberExpression { Member.DeclaringType: var owner, Member.Name: nameof(string.Empty) } when owner == typeof(string) => true,
        MemberExpression { Member: FieldInfo { IsStatic: false }, Expression: not null } member => IsCapturedValue(member.Expression),
        UnaryExpression { NodeType: ExpressionType.Convert, Method: null } conversion
            when ArithmeticTypes.IsNumeric(conversion.Type) && ArithmeticTypes.IsNumeric(conversion.Operand.Type)
                && IsSafeNumericConversion(conversion.Operand.Type, conversion.Type) => IsCapturedValue(conversion.Operand),
        UnaryExpression { NodeType: ExpressionType.Convert, Method.DeclaringType: var owner } conversion
            when owner == typeof(decimal) && ArithmeticTypes.IsIntegral(conversion.Operand.Type)
                && conversion.Type == typeof(decimal) => IsCapturedValue(conversion.Operand),
        _ => false,
    };

    /// <summary>Reads constants and captured fields, rejecting getters and arbitrary method calls.</summary>
    /// <param name="expression">The value expression.</param>
    /// <returns>The captured value.</returns>
    internal static object? ReadValue(Expression expression) => expression switch
    {
        ConstantExpression constant => constant.Value,
        MemberExpression { Member.DeclaringType: var owner, Member.Name: nameof(string.Empty) } when owner == typeof(string) => string.Empty,
        MemberExpression { Member: FieldInfo { IsStatic: false } field, Expression: not null } member =>
            field.GetValue(ReadValue(member.Expression)),
        UnaryExpression conversion when IsCapturedValue(conversion) =>
            Convert.ChangeType(ReadValue(conversion.Operand), conversion.Type, CultureInfo.InvariantCulture),
        _ => throw new ArgumentException("Values must be constants or captured fields; getters and method calls are not evaluated.", nameof(expression)),
    };

    /// <summary>Parses an additional scalar form using the caller's column resolver.</summary>
    /// <param name="expression">The expression to translate.</param>
    /// <param name="parse">The recursive scalar parser.</param>
    /// <param name="result">The translated expression.</param>
    /// <param name="readCapturedValue">Optional reader for caller-approved captured values.</param>
    /// <param name="allowAdditionalMathFunctions">Whether to translate the extended math whitelist.</param>
    /// <returns>Whether the expression has a supported feature shape.</returns>
    internal static bool TryParse(
        Expression expression,
        Func<Expression, ArithmeticExpression> parse,
        out ArithmeticExpression result,
        Func<Expression, object?>? readCapturedValue = null,
        bool allowAdditionalMathFunctions = false)
    {
        result = null!;
        if (expression is MemberExpression { Expression: not null } member
            && Nullable.GetUnderlyingType(member.Expression.Type) is not null)
        {
            if (member.Member.Name == nameof(Nullable<int>.HasValue))
            {
                result = Function("NULL_HAS_VALUE", parse(member.Expression));
                return true;
            }

            if (member.Member.Name == nameof(Nullable<int>.Value))
            {
                result = parse(member.Expression);
                return true;
            }
        }

        if (expression is MethodCallExpression { Object: not null } nullableCall
            && Nullable.GetUnderlyingType(nullableCall.Object.Type) is { } underlying
            && nullableCall.Method.DeclaringType == nullableCall.Object.Type
            && nullableCall.Method.Name == nameof(Nullable<int>.GetValueOrDefault)
            && nullableCall.Arguments.Count <= 1
            && (ArithmeticTypes.IsNumeric(underlying) || underlying == typeof(bool)
                || underlying == typeof(DateTime) || underlying == typeof(DateTimeOffset)))
        {
            var fallback = nullableCall.Arguments.Count == 1
                ? parse(nullableCall.Arguments[0])
                : new ArithmeticValue(DefaultValue(underlying));
            result = new ArithmeticCoalesce(parse(nullableCall.Object), fallback);
            return true;
        }

        if (expression is MemberExpression
            {
                Member: PropertyInfo { Name: nameof(string.Length), DeclaringType: var declaringType },
                Expression: { Type: var expressionType } instance,
            }
            && declaringType == typeof(string) && expressionType == typeof(string))
        {
            result = Function("STR_LENGTH", parse(instance));
            return true;
        }

        if (expression is MethodCallExpression stringEquals
            && TryParseStringEquals(stringEquals, parse, out result, readCapturedValue))
        {
            return true;
        }

        if (expression is MethodCallExpression stringMethod
            && TryParseStringMethod(stringMethod, parse, out result, readCapturedValue))
        {
            return true;
        }

        if (expression is BinaryExpression { NodeType: ExpressionType.And or ExpressionType.Or or ExpressionType.ExclusiveOr, Method: null } bits
            && IsSignedInteger(bits.Type))
        {
            var operation = bits.NodeType == ExpressionType.And ? "AND" : bits.NodeType == ExpressionType.Or ? "OR" : "XOR";
            result = new ArithmeticFunction(
                $"BIT_{operation}_{IntegerWidth(bits.Type)}", [parse(bits.Left), parse(bits.Right)]);
            return true;
        }

        if (expression is UnaryExpression { NodeType: ExpressionType.Not, Method: null } complement && IsSignedInteger(complement.Type))
        {
            result = Function($"BIT_NOT_{IntegerWidth(complement.Type)}", parse(complement.Operand));
            return true;
        }

        if (expression is ConditionalExpression conditional)
        {
            result = new ArithmeticConditional(
                ParseBoolean(conditional.Test, parse), parse(conditional.IfTrue), parse(conditional.IfFalse));
            return true;
        }

        if (expression.Type == typeof(bool)
            && expression is
                (BinaryExpression
                {
                    NodeType: ExpressionType.AndAlso
                        or ExpressionType.OrElse
                        or ExpressionType.Equal
                        or ExpressionType.NotEqual
                        or ExpressionType.LessThan
                        or ExpressionType.LessThanOrEqual
                        or ExpressionType.GreaterThan
                        or ExpressionType.GreaterThanOrEqual,
                }

                or UnaryExpression
                {
                    NodeType: ExpressionType.Not,
                    Method: null,
                }))
        {
            result = ParseBoolean(expression, parse);
            return true;
        }

        if (expression is MethodCallExpression math && math.Method.DeclaringType == typeof(Math))
        {
            if (allowAdditionalMathFunctions && TryGetMathFunction(math, out var function))
            {
                result = new ArithmeticFunction(function, math.Arguments.Select(parse).ToArray());
                return true;
            }

            if (math.Method.Name is nameof(Math.Floor) or nameof(Math.Ceiling) or nameof(Math.Truncate)
                && math.Arguments.Count == 1)
            {
                result = Function("NUM_" + math.Method.Name.ToUpperInvariant(), parse(math.Arguments[0]));
                return true;
            }

            if (math.Method.Name is nameof(Math.Min) or nameof(Math.Max)
                && math.Arguments.Count == 2
                && ArithmeticTypes.IsNumeric(math.Type)
                && math.Arguments.All(argument => ArithmeticTypes.IsNumeric(argument.Type)))
            {
                var name = math.Method.Name == nameof(Math.Min) ? "NUM_MIN" : "NUM_MAX";
                result = new ArithmeticFunction(name, math.Arguments.Select(parse).ToArray());
                return true;
            }

            if (math.Method.Name == nameof(Math.Round))
            {
                result = ParseRound(math, parse);
                return true;
            }
        }

        if (expression is MethodCallExpression nullStringCheck
            && nullStringCheck.Method.DeclaringType == typeof(string)
            && nullStringCheck.Object is null
            && nullStringCheck.Arguments is [{ Type: var argumentType }]
            && argumentType == typeof(string)
            && nullStringCheck.Method.Name is nameof(string.IsNullOrEmpty) or nameof(string.IsNullOrWhiteSpace))
        {
            var name = nullStringCheck.Method.Name == nameof(string.IsNullOrEmpty)
                ? "STR_IS_NULL_OR_EMPTY"
                : "STR_IS_NULL_OR_WHITESPACE";
            result = new ArithmeticFunction(name, parse(nullStringCheck.Arguments[0]));
            return true;
        }

        if (expression is MethodCallExpression stringPredicate
            && TryParseStringPredicate(stringPredicate, parse, out result, readCapturedValue))
        {
            return true;
        }

        if (expression is MethodCallExpression replace
            && replace.Method.DeclaringType == typeof(string) && replace.Object is not null
            && replace.Method.Name == nameof(string.Replace) && replace.Arguments.Count == 2
            && replace.Arguments[0].Type == replace.Arguments[1].Type
            && (replace.Arguments[0].Type == typeof(string) || replace.Arguments[0].Type == typeof(char)))
        {
            var oldValue = ReadValue(replace.Arguments[0])?.ToString();
            var newValue = ReadValue(replace.Arguments[1])?.ToString() ?? string.Empty;
            if (string.IsNullOrEmpty(oldValue))
            {
                throw new ArgumentException("Replace requires a non-empty, non-null search value.", nameof(expression));
            }

            result = new ArithmeticFunction("STR_REPLACE", [parse(replace.Object), new ArithmeticValue(oldValue), new ArithmeticValue(newValue)]);
            return true;
        }

        return false;
    }

    /// <summary>Checks whether a string search call has a supported argument shape.</summary>
    /// <param name="call">The method call.</param>
    /// <returns>Whether the method is a string search predicate.</returns>
    internal static bool IsStringPredicate(MethodCallExpression call) =>
        call.Method.DeclaringType == typeof(string) && call.Object?.Type == typeof(string)
        && call.Method.Name is nameof(string.Contains) or nameof(string.StartsWith) or nameof(string.EndsWith)
        && ((call.Arguments is [{ Type: var argumentType }] && argumentType == typeof(string))
            || (call.Arguments is [{ Type: var valueType }, { Type: var comparisonType }]
                && valueType == typeof(string) && comparisonType == typeof(StringComparison)));

    /// <summary>Translates supported string equality overloads.</summary>
    /// <param name="call">The method call.</param>
    /// <param name="parse">The recursive scalar parser.</param>
    /// <param name="result">The translated expression.</param>
    /// <param name="readCapturedValue">Optional reader for caller-approved captured values.</param>
    /// <returns>Whether the call was translated.</returns>
    internal static bool TryParseStringEquals(
        MethodCallExpression call,
        Func<Expression, ArithmeticExpression> parse,
        out ArithmeticExpression result,
        Func<Expression, object?>? readCapturedValue = null)
    {
        result = null!;
        if (call.Method.DeclaringType != typeof(string) || call.Method.Name != nameof(string.Equals) || call.Type != typeof(bool))
        {
            return false;
        }

        var isStatic = call.Object is null;
        var arguments = call.Arguments;
        if (isStatic
            ? arguments.Count is not (2 or 3) || arguments[0].Type != typeof(string) || arguments[1].Type != typeof(string)
            : call.Object!.Type != typeof(string) || arguments.Count is not (1 or 2) || arguments[0].Type != typeof(string))
        {
            return false;
        }

        var comparisonIndex = isStatic ? 2 : 1;
        var comparison = arguments.Count == comparisonIndex
            ? StringComparison.Ordinal
            : (readCapturedValue ?? ReadValue)(arguments[comparisonIndex]) is StringComparison mode
                ? mode
                : throw new ArgumentException("String comparison requires a captured StringComparison value.", nameof(call));
        var suffix = comparison switch
        {
            StringComparison.Ordinal => string.Empty,
            StringComparison.OrdinalIgnoreCase => "_ORDINAL_IGNORE_CASE",
            _ => throw new NotSupportedException("String equality supports only Ordinal and OrdinalIgnoreCase comparisons."),
        };
        var left = isStatic ? arguments[0] : call.Object!;
        var right = isStatic ? arguments[1] : arguments[0];
        result = new ArithmeticFunction(
            $"STR_EQUALS{(isStatic ? "_NULL_SAFE" : string.Empty)}{suffix}", [parse(left), parse(right)]);
        return true;
    }

    /// <summary>Translates supported string search overloads.</summary>
    /// <param name="call">The string search call.</param>
    /// <param name="parse">The recursive scalar parser.</param>
    /// <param name="result">The translated expression.</param>
    /// <param name="readCapturedValue">Optional reader for caller-approved captured values.</param>
    /// <remarks>OrdinalIgnoreCase uses SQL uppercasing; Unicode mappings vary by dialect, and SQLite's built-in UPPER is ASCII-only.</remarks>
    /// <returns>Whether the call was translated.</returns>
    internal static bool TryParseStringPredicate(
        MethodCallExpression call,
        Func<Expression, ArithmeticExpression> parse,
        out ArithmeticExpression result,
        Func<Expression, object?>? readCapturedValue = null)
    {
        result = null!;
        if (!IsStringPredicate(call))
        {
            return false;
        }

        var readValue = readCapturedValue ?? ReadValue;
        var comparison = call.Arguments.Count == 1
            ? StringComparison.Ordinal
            : readValue(call.Arguments[1]) is StringComparison mode
                ? mode
                : throw new ArgumentException("String comparison requires a captured StringComparison value.", nameof(call));
        var suffix = comparison switch
        {
            StringComparison.Ordinal => string.Empty,
            StringComparison.OrdinalIgnoreCase => "_ORDINAL_IGNORE_CASE",
            _ => throw new NotSupportedException("String search supports only Ordinal and OrdinalIgnoreCase comparisons."),
        };
        if (readValue(call.Arguments[0]) is not string value)
        {
            throw new ArgumentException("String predicates require a non-null string argument.", nameof(call));
        }

        var name = call.Method.Name switch
        {
            nameof(string.Contains) => "STR_CONTAINS",
            nameof(string.StartsWith) => "STR_STARTS_WITH",
            _ => "STR_ENDS_WITH",
        };
        result = new ArithmeticFunction(name + suffix, [parse(call.Object!), new ArithmeticValue(value)]);
        return true;
    }

    /// <summary>Translates supported string scalar methods.</summary>
    /// <param name="call">The method call.</param>
    /// <param name="parse">The recursive scalar parser.</param>
    /// <param name="result">The translated expression.</param>
    /// <param name="readCapturedValue">Optional reader for caller-approved captured values.</param>
    /// <returns>Whether the call was translated.</returns>
    internal static bool TryParseStringMethod(
        MethodCallExpression call,
        Func<Expression, ArithmeticExpression> parse,
        out ArithmeticExpression result,
        Func<Expression, object?>? readCapturedValue = null)
    {
        result = null!;
        if (call.Object?.Type != typeof(string) || call.Method.DeclaringType != typeof(string))
        {
            return false;
        }

        var name = call.Method.Name switch
        {
            nameof(string.ToUpper) when call.Arguments.Count == 0 => "STR_UPPER",
            nameof(string.ToUpperInvariant) when call.Arguments.Count == 0 => "STR_UPPER",
            nameof(string.ToLower) when call.Arguments.Count == 0 => "STR_LOWER",
            nameof(string.ToLowerInvariant) when call.Arguments.Count == 0 => "STR_LOWER",
            nameof(string.Trim) when call.Arguments.Count == 0 => "STR_TRIM",
            nameof(string.Substring) when call.Arguments.Count is 1 or 2 => "STR_SUBSTRING",
            _ => null,
        };
        if (name is null)
        {
            return false;
        }

        var arguments = new List<ArithmeticExpression> { parse(call.Object) };
        if (name == "STR_SUBSTRING")
        {
            var readValue = readCapturedValue ?? ReadValue;
            var start = ReadNonNegativeInt(call.Arguments[0], readValue);
            arguments.Add(new ArithmeticValue(checked(start + 1)));
            if (call.Arguments.Count == 2)
            {
                arguments.Add(new ArithmeticValue(ReadNonNegativeInt(call.Arguments[1], readValue)));
            }
        }

        result = new ArithmeticFunction(name, arguments.ToArray());
        return true;
    }

    /// <summary>Translates C# boolean tests, including lifted comparisons, without propagating SQL UNKNOWN.</summary>
    /// <param name="expression">The boolean expression.</param>
    /// <param name="parse">The scalar parser.</param>
    /// <returns>The boolean SQL expression.</returns>
    internal static ArithmeticExpression ParseBoolean(Expression expression, Func<Expression, ArithmeticExpression> parse)
    {
        if (expression is UnaryExpression { NodeType: ExpressionType.Not, Method: null } not && not.Type == typeof(bool))
        {
            return Function("BOOL_NOT", ParseBoolean(not.Operand, parse));
        }

        if (expression is BinaryExpression { NodeType: ExpressionType.AndAlso or ExpressionType.OrElse, Method: null } logical)
        {
            var left = ParseBoolean(logical.Left, parse);
            var right = ParseBoolean(logical.Right, parse);
            return logical.NodeType == ExpressionType.AndAlso
                ? new ArithmeticConditional(left, right, new ArithmeticValue(false))
                : new ArithmeticConditional(left, new ArithmeticValue(true), right);
        }

        if (expression is BinaryExpression comparison
            && comparison.Left.Type != typeof(string)
            && comparison.Right.Type != typeof(string)
            && (comparison.Method is null || comparison.Method.DeclaringType == typeof(decimal)
                || comparison.Method.DeclaringType == typeof(DateTime) || comparison.Method.DeclaringType == typeof(DateTimeOffset)))
        {
            var op = comparison.NodeType switch
            {
                ExpressionType.Equal => "=",
                ExpressionType.NotEqual => "<>",
                ExpressionType.LessThan => "<",
                ExpressionType.LessThanOrEqual => "<=",
                ExpressionType.GreaterThan => ">",
                ExpressionType.GreaterThanOrEqual => ">=",
                _ => null,
            };
            if (op is not null)
            {
                var left = ComparisonOperand(comparison.Left, parse);
                var right = ComparisonOperand(comparison.Right, parse);
                if (comparison.IsLifted && op is "=" or "<>")
                {
                    var equal = new ArithmeticFunction("NULL_SAFE_EQUAL", [left, right]);
                    return op == "=" ? equal : Function("BOOL_NOT", equal);
                }

                var test = new ArithmeticBinary(op, left, right);
                return comparison.IsLifted
                    ? new ArithmeticCoalesce(test, new ArithmeticValue(false))
                    : test;
            }
        }

        if (expression.Type == typeof(bool) && expression is not BinaryExpression && expression is not UnaryExpression)
        {
            return new ArithmeticCoalesce(parse(expression), new ArithmeticValue(false));
        }

        throw new ArgumentException("Conditional tests require supported boolean expressions.", nameof(expression));
    }

    private static ArithmeticExpression ParseRound(MethodCallExpression call, Func<Expression, ArithmeticExpression> parse)
    {
        var digits = 0;
        var mode = MidpointRounding.ToEven;
        foreach (var argument in call.Arguments.Skip(1))
        {
            var value = ReadValue(argument);
            if (value is int precision)
            {
                digits = precision;
            }
            else if (value is MidpointRounding rounding)
            {
                mode = rounding;
            }
            else
            {
                throw new ArgumentException("Round requires captured or constant digits and midpoint mode.", nameof(call));
            }
        }

        if (digits < 0 || digits > (call.Type == typeof(decimal) ? 28 : 15)
            || mode is not (MidpointRounding.ToEven or MidpointRounding.AwayFromZero))
        {
            throw new ArgumentOutOfRangeException(nameof(call), "Round supports valid .NET digits with ToEven or AwayFromZero midpoint rounding.");
        }

        decimal factor = 1;
        for (var index = 0; index < digits; index++)
        {
            factor *= 10;
        }

        var scale = new ArithmeticValue(factor);
        var scaled = new ArithmeticBinary("*", parse(call.Arguments[0]), scale);
        var absolute = Function("ABS", scaled);
        var half = new ArithmeticValue(0.5m);
        var integral = Function("NUM_FLOOR", absolute);
        var fraction = new ArithmeticBinary("-", absolute, integral);
        ArithmeticExpression rounded = new ArithmeticConditional(
            new ArithmeticBinary(">=", fraction, Function("NUM_DECIMAL", half)),
            new ArithmeticBinary("+", integral, new ArithmeticValue(1)),
            integral);
        if (mode == MidpointRounding.ToEven)
        {
            var pairs = new ArithmeticBinary(
                "*", new ArithmeticValue(2), Function("NUM_FLOOR", new ArithmeticBinary("*", absolute, half)));
            var evenMidpoint = new ArithmeticBinary("=", new ArithmeticBinary("-", absolute, pairs), Function("NUM_DECIMAL", half));
            rounded = new ArithmeticConditional(evenMidpoint, integral, rounded);
        }

        var signed = new ArithmeticConditional(
            new ArithmeticBinary("<", scaled, new ArithmeticValue(0)),
            new ArithmeticBinary("*", new ArithmeticValue(-1), rounded),
            rounded);
        return new ArithmeticBinary("*", signed, new ArithmeticValue(1m / factor));
    }

    private static ArithmeticFunction Function(string name, ArithmeticExpression argument) => new(name, argument);

    private static bool TryGetMathFunction(MethodCallExpression call, out string function)
    {
        function = call.Method.Name switch
        {
            nameof(Math.Abs) when call.Arguments.Count == 1 => "NUM_ABS",
            nameof(Math.Sqrt) when call.Arguments.Count == 1 => "NUM_SQRT",
            nameof(Math.Pow) when call.Arguments.Count == 2 => "NUM_POW",
            nameof(Math.Sign) when call.Arguments.Count == 1 => "NUM_SIGN",
            nameof(Math.Exp) when call.Arguments.Count == 1 => "NUM_EXP",
            nameof(Math.Log) when call.Arguments.Count is 1 or 2 => "NUM_LOG",
            nameof(Math.Log10) when call.Arguments.Count == 1 => "NUM_LOG10",
            nameof(Math.Sin) when call.Arguments.Count == 1 => "NUM_SIN",
            nameof(Math.Cos) when call.Arguments.Count == 1 => "NUM_COS",
            nameof(Math.Tan) when call.Arguments.Count == 1 => "NUM_TAN",
            nameof(Math.Asin) when call.Arguments.Count == 1 => "NUM_ASIN",
            nameof(Math.Acos) when call.Arguments.Count == 1 => "NUM_ACOS",
            nameof(Math.Atan) when call.Arguments.Count == 1 => "NUM_ATAN",
            nameof(Math.Atan2) when call.Arguments.Count == 2 => "NUM_ATAN2",
            _ => string.Empty,
        };
        return function.Length > 0 && call.Arguments.All(argument => ArithmeticTypes.IsNumeric(argument.Type));
    }

    private static int ReadNonNegativeInt(Expression expression, Func<Expression, object?> readCapturedValue) =>
        readCapturedValue(expression) is int { } value and >= 0
            ? value
            : throw new ArgumentException("Substring indexes and lengths must be non-negative integer constants.", nameof(expression));

    private static ArithmeticExpression ComparisonOperand(Expression operand, Func<Expression, ArithmeticExpression> parse)
    {
        var result = parse(operand);
        return (Nullable.GetUnderlyingType(operand.Type) ?? operand.Type) == typeof(decimal) && result is ArithmeticValue
            ? Function("NUM_DECIMAL", result)
            : result;
    }

    private static bool IsSignedInteger(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        return type == typeof(int) || type == typeof(long);
    }

    private static int IntegerWidth(Type type) => (Nullable.GetUnderlyingType(type) ?? type) == typeof(int) ? 32 : 64;

    private static object DefaultValue(Type type)
    {
        if (type == typeof(DateTime))
        {
            return default(DateTime);
        }

        if (type == typeof(DateTimeOffset))
        {
            return default(DateTimeOffset);
        }

        return Convert.ChangeType(0, type, CultureInfo.InvariantCulture);
    }

    private static bool IsSafeNumericConversion(Type source, Type target) =>
        (ArithmeticTypes.IsIntegral(source) && (target == typeof(double) || target == typeof(float) || target == typeof(decimal)))
        || (source == typeof(float) && target == typeof(double));
}
