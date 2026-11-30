// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Utilities.Predicates;

using System.Linq.Expressions;
using System.Reflection;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Models.Predicates;
using SqlQueryBuilderAot.Models.Schema;
using SqlQueryBuilderAot.Utilities.Queries;

/// <summary>Translates supported boolean predicates without compiling expressions.</summary>
internal static class PredicateParser
{
    /// <summary>Parses a predicate using a column resolver.</summary>
    /// <param name="body">The predicate body.</param>
    /// <param name="column">The column resolver.</param>
    /// <returns>The SQL predicate.</returns>
    internal static WherePredicate Parse(Expression body, Func<Expression, ColumnReference?> column)
    {
        if (body is BinaryExpression { NodeType: ExpressionType.AndAlso or ExpressionType.OrElse, Method: null } logical)
        {
            return new WherePredicateGroup([
                new WhereTerm(false, Parse(logical.Left, column)),
                new WhereTerm(logical.NodeType == ExpressionType.OrElse, Parse(logical.Right, column)),
            ]);
        }

        if (body is BinaryExpression comparison
            && (comparison.Method is null || comparison.Method.DeclaringType == typeof(string)))
        {
            var op = comparison.NodeType switch
            {
                ExpressionType.Equal => WhereOperator.Equal,
                ExpressionType.NotEqual => WhereOperator.NotEqual,
                ExpressionType.GreaterThan => WhereOperator.GreaterThan,
                ExpressionType.GreaterThanOrEqual => WhereOperator.GreaterThanOrEqual,
                ExpressionType.LessThan => WhereOperator.LessThan,
                ExpressionType.LessThanOrEqual => WhereOperator.LessThanOrEqual,
                _ => throw Unsupported(),
            };
            var left = column(comparison.Left);
            var right = column(comparison.Right);
            if (left is not null && right is not null)
            {
                return new WhereColumnsPredicate(left, SubqueryFactory.Comparison(op), right);
            }

            if (left is not null)
            {
                return WhereCondition.Create(left, op, Value(comparison.Right), null);
            }

            if (right is not null)
            {
                op = op switch
                {
                    WhereOperator.GreaterThan => WhereOperator.LessThan,
                    WhereOperator.GreaterThanOrEqual => WhereOperator.LessThanOrEqual,
                    WhereOperator.LessThan => WhereOperator.GreaterThan,
                    WhereOperator.LessThanOrEqual => WhereOperator.GreaterThanOrEqual,
                    _ => op,
                };
                return WhereCondition.Create(right, op, Value(comparison.Left), null);
            }
        }

        throw Unsupported();
    }

    /// <summary>Unwraps boxing and nullable conversions.</summary>
    /// <param name="expression">The expression to inspect.</param>
    /// <returns>The underlying expression.</returns>
    internal static Expression Unwrap(Expression expression)
    {
        if (expression is UnaryExpression { NodeType: ExpressionType.Convert, Method: null } conversion
            && (conversion.Type == typeof(object) || Nullable.GetUnderlyingType(conversion.Type) == conversion.Operand.Type))
        {
            return conversion.Operand;
        }

        return expression;
    }

    private static object? Value(Expression expression)
    {
        expression = Unwrap(expression);
        return expression switch
        {
            ConstantExpression constant => constant.Value,
            MemberExpression { Member: FieldInfo field, Expression: not null } member => field.GetValue(Value(member.Expression)),
            _ => throw Unsupported(),
        };
    }

    private static ArgumentException Unsupported()
        => new("Predicates support direct property comparisons with constants, captured fields, or other columns, combined with && or ||.");
}
