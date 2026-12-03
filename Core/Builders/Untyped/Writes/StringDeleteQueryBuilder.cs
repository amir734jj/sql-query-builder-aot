// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Builders.Untyped.Writes;

using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Builders.Predicates;
using SqlQueryBuilderAot.Interfaces.Builders.Writes;
using SqlQueryBuilderAot.Interfaces.Output;
using SqlQueryBuilderAot.Models.Plans;
using SqlQueryBuilderAot.States;
using SqlQueryBuilderAot.States.Writes;

/// <summary>Gets or sets the StringDeleteQueryBuilder value.</summary>
internal sealed class StringDeleteQueryBuilder : IDeleteQueryBuilder, IDeleteReadyQueryBuilder
{
    /// <summary>Gets or sets the field value.</summary>
    private readonly WriteQueryState state;

    /// <summary>
    /// Initializes a new instance of the <see cref="StringDeleteQueryBuilder"/> class.
    /// Initializes a name-based DELETE builder.
    /// </summary>
    /// <param name="context">The context value.</param>
    internal StringDeleteQueryBuilder(QueryBuilderContext context)
    {
        this.state = new WriteQueryState(context);
    }

    /// <inheritdoc />
    /// <param name="table">The table value.</param>
    /// <returns>The operation result.</returns>
    public IDeleteFilterQueryBuilder From(string table)
    {
        this.state.SetTable(table);
        return this;
    }

    /// <inheritdoc />
    public IDeleteReadyQueryBuilder WhereJsonText(
        string column, string path, WhereOperator @operator, object? value = null, object? upperBound = null, bool or = false)
    {
        this.state.Conditions.WhereJsonText(column, path, @operator, value, upperBound, or);
        return this;
    }

    /// <inheritdoc />
    /// <param name="column">The column value.</param>
    /// <param name="operator">The operator value.</param>
    /// <param name="value">The value value.</param>
    /// <param name="upperBound">The upper bound value.</param>
    /// <returns>The operation result.</returns>
    public IDeleteReadyQueryBuilder Where(string column, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        return this.AndWhere(column, @operator, value, upperBound);
    }

    /// <inheritdoc />
    /// <param name="column">The column value.</param>
    /// <param name="operator">The operator value.</param>
    /// <param name="value">The value value.</param>
    /// <param name="upperBound">The upper bound value.</param>
    /// <returns>The operation result.</returns>
    public IDeleteReadyQueryBuilder AndWhere(string column, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        this.state.Conditions.Where(column, @operator, value, upperBound);
        return this;
    }

    /// <inheritdoc />
    /// <param name="column">The column value.</param>
    /// <param name="operator">The operator value.</param>
    /// <param name="value">The value value.</param>
    /// <param name="upperBound">The upper bound value.</param>
    /// <returns>The operation result.</returns>
    public IDeleteReadyQueryBuilder OrWhere(string column, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        this.state.Conditions.OrWhere(column, @operator, value, upperBound);
        return this;
    }

    /// <inheritdoc />
    /// <param name="configure">The configure value.</param>
    /// <returns>The operation result.</returns>
    public IDeleteReadyQueryBuilder Where(Action<IWhereGroup> configure)
    {
        return this.AndWhere(configure);
    }

    /// <inheritdoc />
    /// <param name="configure">The configure value.</param>
    /// <returns>The operation result.</returns>
    public IDeleteReadyQueryBuilder AndWhere(Action<IWhereGroup> configure)
    {
        this.state.AddGroup(configure, false);
        return this;
    }

    /// <inheritdoc />
    /// <param name="configure">The configure value.</param>
    /// <returns>The operation result.</returns>
    public IDeleteReadyQueryBuilder OrWhere(Action<IWhereGroup> configure)
    {
        this.state.AddGroup(configure, true);
        return this;
    }

    /// <inheritdoc />
    /// <returns>The operation result.</returns>
    public IDeleteReadyQueryBuilder AllowAllRows()
    {
        this.state.AllowAllRows();
        return this;
    }

    /// <inheritdoc />
    /// <returns>The operation result.</returns>
    public IBuiltQuery Build()
    {
        return this.state.Context.BuildDelete(
            this.state.ValidateFilteredWrite(),
            this.state.Conditions.Terms.ToArray(),
            this.state.Returning);
    }

    /// <inheritdoc />
    public QueryPlan BuildPlan()
    {
        return this.state.Context.BuildDeletePlan(
            this.state.ValidateFilteredWrite(),
            this.state.Conditions.Terms.ToArray(),
            this.state.Returning);
    }

    /// <inheritdoc />
    public IDeleteReadyQueryBuilder Returning(params string[] columns)
    {
        this.state.AddReturning(columns);
        return this;
    }
}
