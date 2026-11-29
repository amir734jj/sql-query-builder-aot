// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Utilities;

using System.Linq.Expressions;
using System.Reflection;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces;
using SqlQueryBuilderAot.Models;

/// <summary>Translates joined expression shapes into existing SQL predicates without compiling expressions.</summary>
/// <typeparam name="TLeft">The source model.</typeparam>
/// <typeparam name="TRight">The joined model.</typeparam>
internal static class JoinedPredicateParser<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TLeft,
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TRight>
{
    /// <summary>Parses a joined boolean filter.</summary>
    /// <param name="body">The predicate body.</param>
    /// <param name="parameter">The joined parameter.</param>
    /// <param name="cache">The metadata cache.</param>
    /// <param name="alias">The model alias resolver.</param>
    /// <returns>The SQL predicate.</returns>
    internal static WherePredicate Parse(Expression body, ParameterExpression parameter, IMetadataCache cache, Func<Type, string> alias)
        => Parse(body, expression => Column(expression, parameter, cache, alias));

    /// <summary>Parses a joined boolean filter using the supplied column resolver.</summary>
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

    /// <summary>Resolves a direct property on either side of a join.</summary>
    /// <param name="body">The selector body.</param>
    /// <param name="parameter">The joined parameter.</param>
    /// <param name="cache">The metadata cache.</param>
    /// <param name="alias">The model alias resolver.</param>
    /// <returns>The mapped column, or null if the expression is not a joined property.</returns>
    internal static ColumnReference? Column(Expression body, ParameterExpression parameter, IMetadataCache cache, Func<Type, string> alias)
        => Column(body, parameter, cache, alias, nameof(JoinedRow<TLeft, TRight>.Left), nameof(JoinedRow<TLeft, TRight>.Right));

    /// <summary>Resolves a direct property on either named side of a join.</summary>
    /// <param name="body">The selector body.</param>
    /// <param name="parameter">The joined parameter.</param>
    /// <param name="cache">The metadata cache.</param>
    /// <param name="alias">The model alias resolver.</param>
    /// <param name="leftName">The source side name.</param>
    /// <param name="rightName">The joined side name.</param>
    /// <returns>The mapped column, or null if the expression is not a joined property.</returns>
    internal static ColumnReference? Column(
        Expression body,
        ParameterExpression parameter,
        IMetadataCache cache,
        Func<Type, string> alias,
        string leftName,
        string rightName)
    {
        body = Unwrap(body);
        if (body is not MemberExpression { Expression: MemberExpression side } member || side.Expression != parameter)
        {
            return null;
        }

        if (side.Member.Name == leftName && side.Type == typeof(TLeft))
        {
            var model = Expression.Parameter(typeof(TLeft));
            var column = ModelMetadata<TLeft>.GetColumnName(Expression.MakeMemberAccess(model, member.Member), model, cache);
            return new ColumnReference(column, alias(typeof(TLeft)));
        }

        if (side.Member.Name == rightName && side.Type == typeof(TRight))
        {
            var model = Expression.Parameter(typeof(TRight));
            var column = ModelMetadata<TRight>.GetColumnName(Expression.MakeMemberAccess(model, member.Member), model, cache);
            return new ColumnReference(column, alias(typeof(TRight)));
        }

        return null;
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

    private static Expression Unwrap(Expression expression)
    {
        if (expression is UnaryExpression { NodeType: ExpressionType.Convert, Method: null } conversion
            && (conversion.Type == typeof(object) || Nullable.GetUnderlyingType(conversion.Type) == conversion.Operand.Type))
        {
            return conversion.Operand;
        }

        return expression;
    }

    private static ArgumentException Unsupported()
        => new("Joined predicates support direct side property comparisons with constants, captured fields, or other columns, combined with && or ||.");
}
