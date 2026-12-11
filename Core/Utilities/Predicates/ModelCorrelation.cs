// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Utilities.Predicates;

using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Interfaces.Caching;
using SqlQueryBuilderAot.Models.Predicates;
using SqlQueryBuilderAot.Models.Schema;
using SqlQueryBuilderAot.Utilities.Metadata;
using SqlQueryBuilderAot.Utilities.Validation;

/// <summary>Gets or sets the ModelCorrelation value.</summary>
internal static class ModelCorrelation
{
    /// <summary>
    /// Parses a conjunction of equalities between direct properties on two models.
    /// </summary>
    /// <param name="on">The composite join predicate.</param>
    /// <param name="leftAlias">The left source alias.</param>
    /// <param name="rightAlias">The right source alias.</param>
    /// <param name="cache">The metadata cache.</param>
    /// <typeparam name="TLeft">The left model type.</typeparam>
    /// <typeparam name="TRight">The right model type.</typeparam>
    /// <returns>The joined column predicate.</returns>
    internal static WherePredicate ParsePredicate<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TLeft,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TRight>(
        Expression<Func<TLeft, TRight, bool>> on,
        string leftAlias,
        string rightAlias,
        IMetadataCache cache)
    {
        Guard.NotNull(on);
        var terms = new List<WhereTerm>();
        AppendEqualities<TLeft, TRight>(
            on.Body, on.Parameters[0], on.Parameters[1], leftAlias, rightAlias, cache, terms);
        return terms.Count == 1
            ? terms[0].Predicate
            : new WherePredicateGroup(terms.ToArray());
    }

    /// <summary>
    /// Parses an equality between two model properties into qualified column references.
    /// </summary>
    /// <returns>The operation result.</returns>
    /// <param name="on">The on value.</param>
    /// <param name="leftAlias">The left alias value.</param>
    /// <param name="rightAlias">The right alias value.</param>
    /// <param name="cache">The cache value.</param>
    /// <typeparam name="TLeft">The tleft type.</typeparam>
    /// <typeparam name="TRight">The tright type.</typeparam>
    internal static (ColumnReference Left, ColumnReference Right) Parse<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TLeft,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TRight>(
        Expression<Func<TLeft, TRight, bool>> on, string leftAlias, string rightAlias, IMetadataCache cache)
    {
        Guard.NotNull(on);
        if (on.Body is not BinaryExpression { NodeType: ExpressionType.Equal } equality
            || (equality.Method is not null
                && equality.Method.DeclaringType != typeof(string)
                && equality.Method.DeclaringType != typeof(Guid)))
        {
            throw new ArgumentException("Compare two direct model properties for equality.", nameof(on));
        }

        var left = PredicateParser.Unwrap(equality.Left);
        var right = PredicateParser.Unwrap(equality.Right);
        var leftIsLeftParameter = IsPropertyOf(left, on.Parameters[0]);
        var leftIsRightParameter = IsPropertyOf(left, on.Parameters[1]);
        var rightIsLeftParameter = IsPropertyOf(right, on.Parameters[0]);
        var rightIsRightParameter = IsPropertyOf(right, on.Parameters[1]);

        if (leftIsRightParameter && rightIsLeftParameter)
        {
            (left, right) = (right, left);
        }
        else if (!leftIsLeftParameter || !rightIsRightParameter)
        {
            throw new ArgumentException("Compare two direct model properties for equality.", nameof(on));
        }

        return (
            new ColumnReference(ModelMetadata<TLeft>.GetColumnName(left, on.Parameters[0], cache), leftAlias),
            new ColumnReference(ModelMetadata<TRight>.GetColumnName(right, on.Parameters[1], cache), rightAlias));
    }

    private static bool IsPropertyOf(Expression expression, ParameterExpression parameter) =>
        expression is MemberExpression
        {
            Expression: ParameterExpression owner,
            Member: System.Reflection.PropertyInfo,
        }
        && owner == parameter;

    private static void AppendEqualities<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TLeft,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TRight>(
        Expression expression,
        ParameterExpression leftParameter,
        ParameterExpression rightParameter,
        string leftAlias,
        string rightAlias,
        IMetadataCache cache,
        List<WhereTerm> terms)
    {
        if (expression is BinaryExpression andAlso && andAlso.NodeType == ExpressionType.AndAlso)
        {
            AppendEqualities<TLeft, TRight>(
                andAlso.Left, leftParameter, rightParameter, leftAlias, rightAlias, cache, terms);
            AppendEqualities<TLeft, TRight>(
                andAlso.Right, leftParameter, rightParameter, leftAlias, rightAlias, cache, terms);
            return;
        }

        if (expression is not BinaryExpression { NodeType: ExpressionType.Equal } equality
            || (equality.Method is not null
                && equality.Method.DeclaringType != typeof(string)
                && equality.Method.DeclaringType != typeof(Guid)))
        {
            throw new ArgumentException(
                "Compare direct model properties with equality and combine keys with AND.",
                nameof(expression));
        }

        var left = PredicateParser.Unwrap(equality.Left);
        var right = PredicateParser.Unwrap(equality.Right);
        var leftIsLeftParameter = IsPropertyOf(left, leftParameter);
        var leftIsRightParameter = IsPropertyOf(left, rightParameter);
        var rightIsLeftParameter = IsPropertyOf(right, leftParameter);
        var rightIsRightParameter = IsPropertyOf(right, rightParameter);
        if (leftIsRightParameter && rightIsLeftParameter)
        {
            (left, right) = (right, left);
        }
        else if (!leftIsLeftParameter || !rightIsRightParameter)
        {
            throw new ArgumentException(
                "Compare direct model properties with equality and combine keys with AND.",
                nameof(expression));
        }

        terms.Add(new WhereTerm(false, new WhereColumnsPredicate(
            new ColumnReference(
                ModelMetadata<TLeft>.GetColumnName(left, leftParameter, cache),
                leftAlias),
            "=",
            new ColumnReference(
                ModelMetadata<TRight>.GetColumnName(right, rightParameter, cache),
                rightAlias))));
    }
}
