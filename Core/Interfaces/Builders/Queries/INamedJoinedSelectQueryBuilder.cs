// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Interfaces.Builders.Queries;

using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;

/// <summary>A SELECT builder with named join sides available in filters.</summary>
/// <typeparam name="T">The root model.</typeparam>
/// <typeparam name="TShape">The inferred join shape.</typeparam>
public interface INamedJoinedSelectQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T,
    TShape> : ISelectQueryBuilder<T>
{
    /// <summary>Adds an ascending ordering on a named join-side property.</summary>
    /// <typeparam name="TValue">The selected property's type.</typeparam>
    /// <param name="property">The named join-side property selector.</param>
    /// <returns>The named builder.</returns>
    INamedJoinedSelectQueryBuilder<T, TShape> OrderBy<TValue>(Expression<Func<TShape, TValue>> property);

    /// <summary>Adds a descending ordering on a named join-side property.</summary>
    /// <typeparam name="TValue">The selected property's type.</typeparam>
    /// <param name="property">The named join-side property selector.</param>
    /// <returns>The named builder.</returns>
    INamedJoinedSelectQueryBuilder<T, TShape> OrderByDescending<TValue>(Expression<Func<TShape, TValue>> property);

    /// <summary>Adds an AND filter over the named join sides.</summary>
    /// <param name="predicate">The joined predicate.</param>
    /// <returns>The named builder.</returns>
    INamedJoinedSelectQueryBuilder<T, TShape> Where(Expression<Func<TShape, bool>> predicate);

    /// <summary>Adds an AND filter over the named join sides.</summary>
    /// <param name="predicate">The joined predicate.</param>
    /// <returns>The named builder.</returns>
    INamedJoinedSelectQueryBuilder<T, TShape> AndWhere(Expression<Func<TShape, bool>> predicate);

    /// <summary>Adds an OR filter over the named join sides.</summary>
    /// <param name="predicate">The joined predicate.</param>
    /// <returns>The named builder.</returns>
    INamedJoinedSelectQueryBuilder<T, TShape> OrWhere(Expression<Func<TShape, bool>> predicate);

    /// <summary>Adds an AND condition on a named join-side property.</summary>
    /// <param name="property">The joined property selector.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The comparison value.</param>
    /// <param name="upperBound">The upper bound for BETWEEN.</param>
    /// <returns>The named builder.</returns>
    INamedJoinedSelectQueryBuilder<T, TShape> Where(
        Expression<Func<TShape, object?>> property,
        WhereOperator @operator,
        object? value = null,
        object? upperBound = null);

    /// <summary>Adds an AND condition on a named join-side property.</summary>
    /// <param name="property">The joined property selector.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The comparison value.</param>
    /// <param name="upperBound">The upper bound for BETWEEN.</param>
    /// <returns>The named builder.</returns>
    INamedJoinedSelectQueryBuilder<T, TShape> AndWhere(
        Expression<Func<TShape, object?>> property,
        WhereOperator @operator,
        object? value = null,
        object? upperBound = null);

    /// <summary>Adds an OR condition on a named join-side property.</summary>
    /// <param name="property">The joined property selector.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The comparison value.</param>
    /// <param name="upperBound">The upper bound for BETWEEN.</param>
    /// <returns>The named builder.</returns>
    INamedJoinedSelectQueryBuilder<T, TShape> OrWhere(
        Expression<Func<TShape, object?>> property,
        WhereOperator @operator,
        object? value = null,
        object? upperBound = null);
}
