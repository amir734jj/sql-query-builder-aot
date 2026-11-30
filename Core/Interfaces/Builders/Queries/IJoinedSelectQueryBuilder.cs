// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Interfaces.Builders.Queries;

using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Models.Joins;

/// <summary>A SELECT builder that also accepts filters over the two sides of its latest join.</summary>
/// <typeparam name="T">The root model.</typeparam>
/// <typeparam name="TLeft">The source model of the join.</typeparam>
/// <typeparam name="TRight">The newly joined model.</typeparam>
public interface IJoinedSelectQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T,
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TLeft,
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TRight> : ISelectQueryBuilder<T>
{
    /// <summary>Names the join sides for subsequent filters without changing the SQL SELECT list.</summary>
    /// <param name="shape">An anonymous object containing each join parameter directly.</param>
    /// <typeparam name="TShape">The inferred anonymous shape.</typeparam>
    /// <returns>A builder accepting filters over the named shape.</returns>
    INamedJoinedSelectQueryBuilder<T, TShape> As<TShape>(Expression<Func<TLeft, TRight, TShape>> shape);

    /// <summary>Adds an AND filter using comparisons and logical AND/OR over Left and Right.</summary>
    /// <param name="predicate">The joined predicate.</param>
    /// <returns>The joined builder.</returns>
    IJoinedSelectQueryBuilder<T, TLeft, TRight> Where(Expression<Func<JoinedRow<TLeft, TRight>, bool>> predicate);

    /// <summary>Adds an AND filter using comparisons and logical AND/OR over Left and Right.</summary>
    /// <param name="predicate">The joined predicate.</param>
    /// <returns>The joined builder.</returns>
    IJoinedSelectQueryBuilder<T, TLeft, TRight> AndWhere(Expression<Func<JoinedRow<TLeft, TRight>, bool>> predicate);

    /// <summary>Adds an OR filter using comparisons and logical AND/OR over Left and Right.</summary>
    /// <param name="predicate">The joined predicate.</param>
    /// <returns>The joined builder.</returns>
    IJoinedSelectQueryBuilder<T, TLeft, TRight> OrWhere(Expression<Func<JoinedRow<TLeft, TRight>, bool>> predicate);

    /// <summary>Adds an AND condition on a direct property of Left or Right.</summary>
    /// <param name="property">The joined property selector.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The comparison value.</param>
    /// <param name="upperBound">The upper bound for BETWEEN.</param>
    /// <returns>The joined builder.</returns>
    IJoinedSelectQueryBuilder<T, TLeft, TRight> Where(
        Expression<Func<JoinedRow<TLeft, TRight>, object?>> property,
        WhereOperator @operator,
        object? value = null,
        object? upperBound = null);

    /// <summary>Adds an AND condition on a direct property of Left or Right.</summary>
    /// <param name="property">The joined property selector.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The comparison value.</param>
    /// <param name="upperBound">The upper bound for BETWEEN.</param>
    /// <returns>The joined builder.</returns>
    IJoinedSelectQueryBuilder<T, TLeft, TRight> AndWhere(
        Expression<Func<JoinedRow<TLeft, TRight>, object?>> property,
        WhereOperator @operator,
        object? value = null,
        object? upperBound = null);

    /// <summary>Adds an OR condition on a direct property of Left or Right.</summary>
    /// <param name="property">The joined property selector.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The comparison value.</param>
    /// <param name="upperBound">The upper bound for BETWEEN.</param>
    /// <returns>The joined builder.</returns>
    IJoinedSelectQueryBuilder<T, TLeft, TRight> OrWhere(
        Expression<Func<JoinedRow<TLeft, TRight>, object?>> property,
        WhereOperator @operator,
        object? value = null,
        object? upperBound = null);
}
