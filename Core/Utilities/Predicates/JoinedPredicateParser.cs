// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Utilities.Predicates;

using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Caching;
using SqlQueryBuilderAot.Interfaces.Dialects;
using SqlQueryBuilderAot.Models.Joins;
using SqlQueryBuilderAot.Models.Predicates;
using SqlQueryBuilderAot.Models.Schema;
using SqlQueryBuilderAot.Utilities.Metadata;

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
    /// <param name="leftAlias">The explicit left-side alias, when the model type is repeated.</param>
    /// <param name="rightAlias">The explicit right-side alias, when the model type is repeated.</param>
    /// <param name="dialect">The SQL dialect for translated expressions.</param>
    /// <returns>The SQL predicate.</returns>
    internal static WherePredicate Parse(
        Expression body,
        ParameterExpression parameter,
        IMetadataCache cache,
        Func<Type, string> alias,
        string? leftAlias = null,
        string? rightAlias = null,
        ISqlDialect? dialect = null)
        => PredicateParser.Parse(body, expression => Column(expression, parameter, cache, alias, leftAlias, rightAlias), dialect);

    /// <summary>Resolves a direct property on either side of a join.</summary>
    /// <param name="body">The selector body.</param>
    /// <param name="parameter">The joined parameter.</param>
    /// <param name="cache">The metadata cache.</param>
    /// <param name="alias">The model alias resolver.</param>
    /// <param name="leftAlias">The explicit left-side alias, when the model type is repeated.</param>
    /// <param name="rightAlias">The explicit right-side alias, when the model type is repeated.</param>
    /// <returns>The mapped column, or null if the expression is not a joined property.</returns>
    internal static ColumnReference? Column(
        Expression body,
        ParameterExpression parameter,
        IMetadataCache cache,
        Func<Type, string> alias,
        string? leftAlias = null,
        string? rightAlias = null)
        => Column(
            body,
            parameter,
            cache,
            alias,
            nameof(JoinedRow<TLeft, TRight>.Left),
            nameof(JoinedRow<TLeft, TRight>.Right),
            leftAlias,
            rightAlias);

    /// <summary>Resolves a direct property on either named side of a join.</summary>
    /// <param name="body">The selector body.</param>
    /// <param name="parameter">The joined parameter.</param>
    /// <param name="cache">The metadata cache.</param>
    /// <param name="alias">The model alias resolver.</param>
    /// <param name="leftName">The source side name.</param>
    /// <param name="rightName">The joined side name.</param>
    /// <param name="leftAlias">The explicit left-side alias, when the model type is repeated.</param>
    /// <param name="rightAlias">The explicit right-side alias, when the model type is repeated.</param>
    /// <returns>The mapped column, or null if the expression is not a joined property.</returns>
    internal static ColumnReference? Column(
        Expression body,
        ParameterExpression parameter,
        IMetadataCache cache,
        Func<Type, string> alias,
        string leftName,
        string rightName,
        string? leftAlias = null,
        string? rightAlias = null)
    {
        body = PredicateParser.Unwrap(body);
        if (body is not MemberExpression { Expression: MemberExpression side } member || side.Expression != parameter)
        {
            return null;
        }

        if (side.Member.Name == leftName && side.Type == typeof(TLeft))
        {
            var model = Expression.Parameter(typeof(TLeft));
            var column = ModelMetadata<TLeft>.GetColumnName(Expression.MakeMemberAccess(model, member.Member), model, cache);
            return new ColumnReference(column, leftAlias ?? alias(typeof(TLeft)));
        }

        if (side.Member.Name == rightName && side.Type == typeof(TRight))
        {
            var model = Expression.Parameter(typeof(TRight));
            var column = ModelMetadata<TRight>.GetColumnName(Expression.MakeMemberAccess(model, member.Member), model, cache);
            return new ColumnReference(column, rightAlias ?? alias(typeof(TRight)));
        }

        return null;
    }
}
