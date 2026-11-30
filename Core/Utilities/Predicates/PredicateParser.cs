// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Utilities.Predicates;

using System.Linq.Expressions;
using System.Reflection;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Models.Expressions;
using SqlQueryBuilderAot.Models.Predicates;
using SqlQueryBuilderAot.Models.Schema;
using SqlQueryBuilderAot.Utilities.Expressions;
using SqlQueryBuilderAot.Utilities.Queries;

/// <summary>Translates boolean expression trees without compiling or invoking predicates.</summary>
/// <param name="column">The mapped or projected column resolver.</param>
internal sealed class PredicateParser(Func<Expression, ColumnReference?> column) : ExpressionVisitor
{
    private WherePredicate? result;

    /// <inheritdoc />
    public override Expression? Visit(Expression? node)
    {
        if (node is not (BinaryExpression or UnaryExpression or MemberExpression or MethodCallExpression))
        {
            throw Unsupported();
        }

        return base.Visit(node);
    }

    /// <summary>Parses a predicate using a column resolver.</summary>
    /// <param name="body">The predicate body.</param>
    /// <param name="column">The column resolver.</param>
    /// <returns>The SQL predicate.</returns>
    internal static WherePredicate Parse(Expression body, Func<Expression, ColumnReference?> column)
        => new PredicateParser(column).Read(body);

    /// <summary>Unwraps boxing and nullable conversions.</summary>
    /// <param name="expression">The expression to inspect.</param>
    /// <returns>The underlying expression.</returns>
    internal static Expression Unwrap(Expression expression)
    {
        while (expression is UnaryExpression { NodeType: ExpressionType.Convert, Method: null } conversion
            && (conversion.Type == typeof(object) || Nullable.GetUnderlyingType(conversion.Type) == conversion.Operand.Type))
        {
            expression = conversion.Operand;
        }

        return expression;
    }

    /// <inheritdoc />
    protected override Expression VisitBinary(BinaryExpression node)
    {
        if (node is { NodeType: ExpressionType.AndAlso or ExpressionType.OrElse, Method: null })
        {
            this.result = new WherePredicateGroup([
                new WhereTerm(false, this.Read(node.Left)),
                new WhereTerm(node.NodeType == ExpressionType.OrElse, this.Read(node.Right)),
            ]);
            return node;
        }

        if (node.Method is not null && node.Method.DeclaringType != typeof(string)
            && node.Method.DeclaringType != typeof(decimal))
        {
            throw Unsupported();
        }

        var op = node.NodeType switch
        {
            ExpressionType.Equal => WhereOperator.Equal,
            ExpressionType.NotEqual => WhereOperator.NotEqual,
            ExpressionType.GreaterThan => WhereOperator.GreaterThan,
            ExpressionType.GreaterThanOrEqual => WhereOperator.GreaterThanOrEqual,
            ExpressionType.LessThan => WhereOperator.LessThan,
            ExpressionType.LessThanOrEqual => WhereOperator.LessThanOrEqual,
            _ => throw Unsupported(),
        };
        if (node.Left.Type == typeof(bool) && op is WhereOperator.Equal or WhereOperator.NotEqual)
        {
            var predicateBody = IsPredicate(node.Left) && CanReadValue(node.Right)
                ? node.Left
                : IsPredicate(node.Right) && CanReadValue(node.Left) ? node.Right : null;
            if (predicateBody is not null
                && Value(predicateBody == node.Left ? node.Right : node.Left) is bool expected)
            {
                var predicate = this.Read(predicateBody);
                this.result = expected == (op == WhereOperator.Equal) ? predicate : Negate(predicate);
                return node;
            }
        }

        var left = this.Scalar(node.Left);
        var right = this.Scalar(node.Right);
        if (left is ArithmeticValue && right is ArithmeticValue)
        {
            throw Unsupported();
        }

        this.result = (left, right) switch
        {
            (ArithmeticColumn first, ArithmeticColumn second) =>
                new WhereColumnsPredicate(first.Column, SubqueryFactory.Comparison(op), second.Column),
            (_, ArithmeticValue value) => Condition(left, op, value.Value),
            (ArithmeticValue value, _) => Condition(right, Reverse(op), value.Value),
            _ => new WhereExpressionComparison(left, SubqueryFactory.Comparison(op), right),
        };
        return node;
    }

    /// <inheritdoc />
    protected override Expression VisitUnary(UnaryExpression node)
    {
        if (node is not { NodeType: ExpressionType.Not, Method: null, Type: var type } || type != typeof(bool))
        {
            throw Unsupported();
        }

        this.result = Negate(this.Read(node.Operand));
        return node;
    }

    /// <inheritdoc />
    protected override Expression VisitMember(MemberExpression node)
    {
        if (IsNullableMember(node, nameof(Nullable<int>.HasValue)))
        {
            this.result = Condition(this.Scalar(node.Expression!), WhereOperator.IsNotNull, null);
        }
        else if (node.Type == typeof(bool))
        {
            this.result = Condition(this.Scalar(node), WhereOperator.Equal, true);
        }
        else
        {
            throw Unsupported();
        }

        return node;
    }

    /// <inheritdoc />
    protected override Expression VisitMethodCall(MethodCallExpression node)
    {
        if (TryMembership(node, out var collection, out var item))
        {
            var operand = this.Scalar(item);
            if (operand is not ArithmeticColumn)
            {
                throw Unsupported();
            }

            var values = collection is NewArrayExpression { NodeType: ExpressionType.NewArrayInit } array
                ? array.Expressions.Select(Value).ToArray()
                : Value(collection);
            this.result = Condition(operand, WhereOperator.In, values);
        }
        else if (IsStringPredicate(node))
        {
            this.result = Condition(this.Scalar(node), WhereOperator.Equal, true);
        }
        else
        {
            throw new ArgumentException($"Unsupported predicate method '{node.Method}' in '{node}'.", nameof(node));
        }

        return node;
    }

    private static bool IsPredicate(Expression expression) =>
        expression is UnaryExpression { NodeType: ExpressionType.Not }
        or BinaryExpression { NodeType: ExpressionType.AndAlso or ExpressionType.OrElse }
        || (expression is MemberExpression member && IsNullableMember(member, nameof(Nullable<int>.HasValue)))
        || expression is MethodCallExpression;

    private static bool IsNullableMember(MemberExpression member, string name) =>
        member.Member.Name == name && member.Expression is not null
        && Nullable.GetUnderlyingType(member.Expression.Type) is not null;

    private static bool IsStringPredicate(MethodCallExpression call) =>
        call.Method.DeclaringType == typeof(string) && call.Object is not null
        && call.Method.Name is nameof(string.Contains) or nameof(string.StartsWith) or nameof(string.EndsWith)
        && call.Arguments is [{ Type: var type }] && type == typeof(string);

    private static bool TryMembership(MethodCallExpression call, out Expression collection, out Expression item)
    {
        collection = null!;
        item = null!;
        if (call.Method.Name != nameof(Enumerable.Contains))
        {
            return false;
        }

        if (call.Method.DeclaringType == typeof(Enumerable) && call.Arguments.Count == 2)
        {
            collection = call.Arguments[0];
            item = call.Arguments[1];
        }
        else if (call.Method.DeclaringType == typeof(MemoryExtensions)
            && (call.Arguments.Count == 2 || (call.Arguments.Count == 3 && call.Arguments[2] is ConstantExpression { Value: null }))
            && call.Arguments[0] is MethodCallExpression { Method.Name: "op_Implicit", Arguments.Count: 1 } conversion
            && conversion.Method.DeclaringType is { IsGenericType: true } spanType
            && spanType.GetGenericTypeDefinition() == typeof(ReadOnlySpan<>)
            && conversion.Arguments[0].Type.IsArray)
        {
            collection = conversion.Arguments[0];
            item = call.Arguments[1];
        }
        else if (call.Object is not null && call.Arguments.Count == 1
            && call.Method.DeclaringType is { IsGenericType: true } declaringType
            && (declaringType.GetGenericTypeDefinition() == typeof(List<>)
                || declaringType.GetGenericTypeDefinition() == typeof(HashSet<>)
                || declaringType.GetGenericTypeDefinition() == typeof(ICollection<>)
                || declaringType.GetGenericTypeDefinition() == typeof(ISet<>)))
        {
            collection = call.Object;
            item = call.Arguments[0];
        }

        return collection is not null;
    }

    private static WhereCondition Condition(ArithmeticExpression expression, WhereOperator op, object? value) =>
        expression is ArithmeticColumn member
            ? WhereCondition.Create(member.Column, op, value, null)
            : WhereCondition.Create(expression, op, value, null);

    private static WherePredicate Negate(WherePredicate predicate) => predicate switch
    {
        WhereNegatedPredicate negated => negated.Predicate,
        WhereCondition { Operator: WhereOperator.In, Keyword: "IN" } condition => condition with { Keyword = "NOT IN" },
        WhereCondition { Operator: WhereOperator.In, Keyword: "NOT IN" } condition => condition with { Keyword = "IN" },
        WhereCondition { Keyword: "IS NULL" } condition => condition with { Operator = WhereOperator.IsNotNull, Keyword = "IS NOT NULL" },
        WhereCondition { Keyword: "IS NOT NULL" } condition => condition with { Operator = WhereOperator.IsNull, Keyword = "IS NULL" },
        _ => new WhereNegatedPredicate(predicate),
    };

    private static WhereOperator Reverse(WhereOperator op) => op switch
    {
        WhereOperator.GreaterThan => WhereOperator.LessThan,
        WhereOperator.GreaterThanOrEqual => WhereOperator.LessThanOrEqual,
        WhereOperator.LessThan => WhereOperator.GreaterThan,
        WhereOperator.LessThanOrEqual => WhereOperator.GreaterThanOrEqual,
        _ => op,
    };

    private static bool CanReadValue(Expression expression) => Unwrap(expression) switch
    {
        ConstantExpression => true,
        MemberExpression { Expression: null, Member.DeclaringType: var type, Member.Name: nameof(string.Empty) } when type == typeof(string) => true,
        MemberExpression { Expression: not null } member => CanReadValue(member.Expression),
        _ => false,
    };

    private static object? Value(Expression expression) => Unwrap(expression) switch
    {
        ConstantExpression constant => constant.Value,
        MemberExpression { Expression: null, Member.DeclaringType: var type, Member.Name: nameof(string.Empty) } when type == typeof(string) => string.Empty,
        MemberExpression { Member: FieldInfo field, Expression: not null } member => field.GetValue(Value(member.Expression)),
        MemberExpression { Member: PropertyInfo { GetMethod.IsPublic: true, GetMethod.IsStatic: false } property, Expression: not null } member
            when property.GetIndexParameters().Length == 0 => property.GetValue(Value(member.Expression)),
        _ => throw Unsupported(),
    };

    private static ArgumentException Unsupported() =>
        new("The predicate contains an unsupported expression. Use mapped scalar properties, captured values, supported comparisons, arithmetic, coalescing, string predicates, collection Contains, and boolean operators.");

    private WherePredicate Read(Expression expression)
    {
        this.result = null;
        this.Visit(expression);
        return this.result ?? throw Unsupported();
    }

    private ArithmeticExpression Scalar(Expression expression)
    {
        expression = Unwrap(expression);
        if (column(expression) is { } member)
        {
            return new ArithmeticColumn(member);
        }

        if (CanReadValue(expression))
        {
            return new ArithmeticValue(Value(expression));
        }

        if (expression is MemberExpression nullable && IsNullableMember(nullable, nameof(Nullable<int>.Value)))
        {
            return this.Scalar(nullable.Expression!);
        }

        if (expression is BinaryExpression { NodeType: ExpressionType.Coalesce, Conversion: null } coalesce)
        {
            return new ArithmeticCoalesce(this.Scalar(coalesce.Left), this.Scalar(coalesce.Right));
        }

        if (expression is BinaryExpression binary && ArithmeticTypes.IsNumeric(binary.Type)
            && (binary.Method is null || binary.Method.DeclaringType == typeof(decimal)))
        {
            var op = binary.NodeType switch
            {
                ExpressionType.Add => "+",
                ExpressionType.Subtract => "-",
                ExpressionType.Multiply => "*",
                ExpressionType.Divide => ArithmeticTypes.IsIntegral(binary.Type) ? "DIV" : "/",
                _ => throw Unsupported(),
            };
            return new ArithmeticBinary(op, this.Scalar(binary.Left), this.Scalar(binary.Right));
        }

        if (expression is MethodCallExpression call && IsStringPredicate(call))
        {
            if (Value(call.Arguments[0]) is not string text)
            {
                throw new ArgumentException("String predicates require a non-null string argument.");
            }

            var name = call.Method.Name switch
            {
                nameof(string.Contains) => "STR_CONTAINS",
                nameof(string.StartsWith) => "STR_STARTS_WITH",
                _ => "STR_ENDS_WITH",
            };
            return new ArithmeticFunction(name, [this.Scalar(call.Object!), new ArithmeticValue(text)]);
        }

        throw Unsupported();
    }
}
