// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Utilities.Predicates;

using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Interfaces.Caching;
using SqlQueryBuilderAot.Interfaces.Dialects;
using SqlQueryBuilderAot.Models.Predicates;
using SqlQueryBuilderAot.Models.Schema;
using SqlQueryBuilderAot.Utilities.Metadata;

/// <summary>Translates join predicates using explicit aliases for both model parameters.</summary>
internal static class JoinPredicateParser
{
    /// <summary>Parses a join predicate without compiling it.</summary>
    /// <typeparam name="TLeft">The left-side model.</typeparam>
    /// <typeparam name="TRight">The right-side model.</typeparam>
    /// <param name="predicate">The join predicate.</param>
    /// <param name="cache">The metadata cache.</param>
    /// <param name="leftAlias">The left-side SQL alias.</param>
    /// <param name="rightAlias">The right-side SQL alias.</param>
    /// <param name="dialect">The SQL dialect.</param>
    /// <returns>The translated SQL predicate.</returns>
    internal static WherePredicate Parse<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TLeft,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TRight>(
        Expression<Func<TLeft, TRight, bool>> predicate,
        IMetadataCache cache,
        string leftAlias,
        string rightAlias,
        ISqlDialect dialect)
    {
        var left = predicate.Parameters[0];
        var right = predicate.Parameters[1];
        return PredicateParser.Parse(
            predicate.Body,
            expression =>
            {
                expression = PredicateParser.Unwrap(expression);
                if (expression is not MemberExpression member)
                {
                    return null;
                }

                if (member.Expression == left)
                {
                    return new ColumnReference(ModelMetadata<TLeft>.GetColumnName(expression, left, cache), leftAlias);
                }

                if (member.Expression == right)
                {
                    return new ColumnReference(ModelMetadata<TRight>.GetColumnName(expression, right, cache), rightAlias);
                }

                return null;
            },
            dialect);
    }
}
