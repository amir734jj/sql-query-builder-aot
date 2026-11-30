// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Utilities.Queries;

using System.Linq.Expressions;
using SqlQueryBuilderAot.Builders.Typed.Queries;
using SqlQueryBuilderAot.Builders.Untyped.Queries;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Builders.Queries;
using SqlQueryBuilderAot.Models.Predicates;
using SqlQueryBuilderAot.Models.Schema;
using SqlQueryBuilderAot.States;
using SqlQueryBuilderAot.Utilities.Predicates;
using SqlQueryBuilderAot.Utilities.Validation;

/// <summary>Gets or sets the ExistsPredicateFactory value.</summary>
internal static class ExistsPredicateFactory
{
    /// <summary>
    /// Builds an EXISTS predicate from a configured subquery.
    /// </summary>
    /// <returns>The operation result.</returns>
    /// <param name="configure">The configure value.</param>
    /// <param name="negated">The negated value.</param>
    /// <param name="context">The context value.</param>
    internal static WhereExistsPredicate Create(Action<ISelectQueryBuilder> configure, bool negated, QueryBuilderContext context)
    {
        Guard.NotNull(configure);
        var builder = new StringSelectQueryBuilder(context);
        configure(builder);
        return new WhereExistsPredicate(builder.Snapshot(forExists: true), negated, false);
    }

    /// <summary>
    /// Builds an EXISTS predicate from a configured subquery.
    /// </summary>
    /// <returns>The operation result.</returns>
    /// <param name="configure">The configure value.</param>
    /// <param name="on">The on value.</param>
    /// <param name="getAlias">The get alias value.</param>
    /// <param name="negated">The negated value.</param>
    /// <param name="context">The context value.</param>
    /// <typeparam name="TOuter">The touter type.</typeparam>
    /// <typeparam name="TInner">The tinner type.</typeparam>
    internal static WhereExistsPredicate Create<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TOuter,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
            Action<ISelectQueryBuilder<TInner>> configure,
            Expression<Func<TOuter, TInner, bool>>? on,
            Func<Type, string> getAlias,
            bool negated,
            QueryBuilderContext context)
    {
        Guard.NotNull(configure);
        var outerAlias = getAlias(typeof(TOuter));
        var innerAlias = $"{outerAlias}e0";
        var builder = new TypedSelectQueryBuilder<TInner>(context, innerAlias);
        if (on is not null)
        {
            var (left, right) = ModelCorrelation.Parse(on, outerAlias, innerAlias, context.Cache);
            builder.AddCorrelation(left, right);
        }

        configure(builder);
        return new WhereExistsPredicate(builder.Snapshot(), negated, on is not null);
    }

    /// <summary>
    /// Validates and creates a comparison between two columns.
    /// </summary>
    /// <returns>The operation result.</returns>
    /// <param name="left">The left value.</param>
    /// <param name="operator">The operator value.</param>
    /// <param name="right">The right value.</param>
    internal static WhereColumnsPredicate Compare(
        ColumnReference left, WhereOperator @operator, ColumnReference right)
    {
        Guard.NotNullOrWhiteSpace(left.Name);
        Guard.NotNullOrWhiteSpace(right.Name);
        if (left.Alias is not null)
        {
            Guard.NotNullOrWhiteSpace(left.Alias);
        }

        if (right.Alias is not null)
        {
            Guard.NotNullOrWhiteSpace(right.Alias);
        }

        var keyword = @operator switch
        {
            WhereOperator.Equal => "=",
            WhereOperator.NotEqual => "<>",
            WhereOperator.GreaterThan => ">",
            WhereOperator.GreaterThanOrEqual => ">=",
            WhereOperator.LessThan => "<",
            WhereOperator.LessThanOrEqual => "<=",
            _ => throw new ArgumentOutOfRangeException(nameof(@operator), @operator, "Column comparisons require a comparison operator."),
        };
        return new WhereColumnsPredicate(left, keyword, right);
    }
}
