// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Interfaces.Builders.Schema;

using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Output;
using SqlQueryBuilderAot.Interfaces.Plans;
using SqlQueryBuilderAot.Models.Plans;

/// <summary>Defines an index using literal table and column names.</summary>
public interface ICreateIndexQueryBuilder : IQueryPlanBuilder
{
    /// <summary>Specifies the indexed table and optional schema once per statement.</summary>
    /// <param name="table">The literal table name.</param>
    /// <param name="schema">The optional literal schema name.</param>
    /// <returns>The index builder.</returns>
    ICreateIndexQueryBuilder Table(string table, string? schema = null);

    /// <summary>Adds an indexed column.</summary>
    /// <param name="column">The column name.</param>
    /// <param name="direction">The column sort direction.</param>
    /// <returns>The index builder.</returns>
    ICreateIndexQueryBuilder Column(string column, SortDirection direction = SortDirection.Ascending);

    /// <summary>Creates a unique index.</summary>
    /// <returns>The index builder.</returns>
    ICreateIndexQueryBuilder Unique();

    /// <summary>Creates the index only if it does not exist, when supported.</summary>
    /// <returns>The index builder.</returns>
    ICreateIndexQueryBuilder IfNotExists();

    /// <summary>Adds a literal partial-index predicate combined using AND.</summary>
    /// <param name="column">The column to compare.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The value or lower bound.</param>
    /// <param name="upperBound">The upper bound for BETWEEN.</param>
    /// <returns>The index builder.</returns>
    ICreateIndexQueryBuilder Where(string column, WhereOperator @operator, object? value = null, object? upperBound = null);

    /// <summary>Adds a literal partial-index predicate combined using OR.</summary>
    /// <param name="column">The column to compare.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The value or lower bound.</param>
    /// <param name="upperBound">The upper bound for BETWEEN.</param>
    /// <returns>The index builder.</returns>
    ICreateIndexQueryBuilder OrWhere(string column, WhereOperator @operator, object? value = null, object? upperBound = null);

    /// <summary>Builds the CREATE INDEX statement.</summary>
    /// <returns>The rendered query.</returns>
    IBuiltQuery Build();
}

/// <summary>Defines an index using mapped model properties.</summary>
/// <typeparam name="T">The indexed model.</typeparam>
public interface ICreateIndexQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T> : IQueryPlanBuilder
{
    /// <summary>Adds an indexed property.</summary>
    /// <typeparam name="TValue">The property type.</typeparam>
    /// <param name="property">The indexed property.</param>
    /// <param name="direction">The column sort direction.</param>
    /// <returns>The index builder.</returns>
    ICreateIndexQueryBuilder<T> Column<TValue>(Expression<Func<T, TValue>> property, SortDirection direction = SortDirection.Ascending);

    /// <summary>Creates a unique index.</summary>
    /// <returns>The index builder.</returns>
    ICreateIndexQueryBuilder<T> Unique();

    /// <summary>Creates the index only if it does not exist, when supported.</summary>
    /// <returns>The index builder.</returns>
    ICreateIndexQueryBuilder<T> IfNotExists();

    /// <summary>Adds a literal partial-index predicate combined using AND.</summary>
    /// <typeparam name="TValue">The property type.</typeparam>
    /// <param name="property">The property to compare.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The value or lower bound.</param>
    /// <param name="upperBound">The upper bound for BETWEEN.</param>
    /// <returns>The index builder.</returns>
    ICreateIndexQueryBuilder<T> Where<TValue>(Expression<Func<T, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null);

    /// <summary>Adds a literal partial-index predicate combined using OR.</summary>
    /// <typeparam name="TValue">The property type.</typeparam>
    /// <param name="property">The property to compare.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The value or lower bound.</param>
    /// <param name="upperBound">The upper bound for BETWEEN.</param>
    /// <returns>The index builder.</returns>
    ICreateIndexQueryBuilder<T> OrWhere<TValue>(Expression<Func<T, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null);

    /// <summary>Builds the CREATE INDEX statement.</summary>
    /// <returns>The rendered query.</returns>
    IBuiltQuery Build();
}
