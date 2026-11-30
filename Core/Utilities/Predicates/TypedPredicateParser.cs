// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Utilities.Predicates;

using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Interfaces.Caching;
using SqlQueryBuilderAot.Models.Predicates;
using SqlQueryBuilderAot.Models.Schema;
using SqlQueryBuilderAot.Utilities.Metadata;
using SqlQueryBuilderAot.Utilities.Validation;

/// <summary>Translates predicates over a mapped model.</summary>
/// <typeparam name="T">The mapped model.</typeparam>
internal static class TypedPredicateParser<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>
{
    /// <summary>Parses a model predicate without compiling it.</summary>
    /// <param name="predicate">The predicate to translate.</param>
    /// <param name="cache">The metadata cache.</param>
    /// <param name="alias">The model alias.</param>
    /// <returns>The SQL predicate.</returns>
    internal static WherePredicate Parse(Expression<Func<T, bool>> predicate, IMetadataCache cache, string alias)
    {
        Guard.NotNull(predicate);
        var parameter = predicate.Parameters[0];
        return PredicateParser.Parse(predicate.Body, expression =>
        {
            var body = PredicateParser.Unwrap(expression);
            return body is MemberExpression member && member.Expression == parameter
                ? new ColumnReference(ModelMetadata<T>.GetColumnName(body, parameter, cache), alias)
                : null;
        });
    }
}
