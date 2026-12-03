// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Builders.Untyped.Writes;

using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Builders.Predicates;
using SqlQueryBuilderAot.Interfaces.Builders.Writes;
using SqlQueryBuilderAot.Interfaces.Output;
using SqlQueryBuilderAot.Models.Expressions;
using SqlQueryBuilderAot.Models.Plans;
using SqlQueryBuilderAot.States;
using SqlQueryBuilderAot.States.Writes;
using SqlQueryBuilderAot.Utilities.Formatting;
using SqlQueryBuilderAot.Utilities.Json;
using SqlQueryBuilderAot.Utilities.Validation;

/// <summary>Gets or sets the StringUpdateQueryBuilder value.</summary>
internal sealed class StringUpdateQueryBuilder : IUpdateQueryBuilder, IUpdateSetQueryBuilder,
    IUpdateAssignmentsQueryBuilder, IUpdateReadyQueryBuilder
{
    /// <summary>Gets or sets the field value.</summary>
    private readonly WriteQueryState state;

    /// <summary>Gets or sets the field value.</summary>
    private readonly List<(string Column, object? Value)> assignments = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="StringUpdateQueryBuilder"/> class.
    /// Initializes a name-based UPDATE builder.
    /// </summary>
    /// <param name="context">The context value.</param>
    internal StringUpdateQueryBuilder(QueryBuilderContext context)
        : this(new WriteQueryState(context))
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="StringUpdateQueryBuilder"/> class.
    /// Initializes a name-based UPDATE builder.
    /// </summary>
    /// <param name="state">The state value.</param>
    internal StringUpdateQueryBuilder(WriteQueryState state)
    {
        this.state = state;
    }

    /// <inheritdoc />
    /// <param name="table">The table value.</param>
    /// <returns>The operation result.</returns>
    public IUpdateSetQueryBuilder Table(string table)
    {
        this.state.SetTable(table);
        return this;
    }

    /// <inheritdoc />
    /// <param name="column">The column value.</param>
    /// <param name="value">The value value.</param>
    /// <returns>The operation result.</returns>
    public IUpdateAssignmentsQueryBuilder Set(string column, object? value)
    {
        if (this.state.HasFilterOrAllRows)
        {
            throw new InvalidOperationException("SET assignments cannot be added after the update filter.");
        }

        Guard.NotNullOrWhiteSpace(column);
        if (this.assignments.Any(assignment => SqlIdentifier.ColumnComparer(this.state.Context.Dialect).Equals(assignment.Column, column)))
        {
            throw new ArgumentException("Duplicate SET columns are not supported.", nameof(column));
        }

        this.assignments.Add((column, value));
        return this;
    }

    /// <inheritdoc />
    public IUpdateAssignmentsQueryBuilder SetJson(string column, string? json)
    {
        JsonExpressions.ValidateWrite(json, this.state.Context.Dialect);
        return this.Set(column, new JsonExpression.Document(json));
    }

    /// <inheritdoc />
    public IUpdateAssignmentsQueryBuilder SetJsonPath(string column, string path, string json)
    {
        if (this.state.HasFilterOrAllRows)
        {
            throw new InvalidOperationException("SET assignments cannot be added after the update filter.");
        }

        Guard.NotNullOrWhiteSpace(column);
        JsonPath.Parse(path);
        Guard.NotNull(json);
        JsonExpressions.ValidateWrite(json, this.state.Context.Dialect);
        var index = this.assignments.FindIndex(assignment => SqlIdentifier.ColumnComparer(this.state.Context.Dialect).Equals(assignment.Column, column));
        JsonExpression? source = null;
        if (index >= 0)
        {
            if (this.assignments[index].Value is not JsonExpression existing)
            {
                throw new ArgumentException("JSON path updates cannot be combined with a non-JSON SET on the same column.", nameof(column));
            }

            source = existing;
        }

        JsonExpression expression = path == "$"
            ? new JsonExpression.Document(json)
            : new JsonExpression.SetPath(source, path, json);
        if (index >= 0)
        {
            this.assignments[index] = (this.assignments[index].Column, expression);
        }
        else
        {
            this.assignments.Add((column, expression));
        }

        return this;
    }

    /// <inheritdoc />
    public IUpdateReadyQueryBuilder WhereJsonText(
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
    public IUpdateReadyQueryBuilder Where(string column, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        return this.AndWhere(column, @operator, value, upperBound);
    }

    /// <inheritdoc />
    /// <param name="column">The column value.</param>
    /// <param name="operator">The operator value.</param>
    /// <param name="value">The value value.</param>
    /// <param name="upperBound">The upper bound value.</param>
    /// <returns>The operation result.</returns>
    public IUpdateReadyQueryBuilder AndWhere(string column, WhereOperator @operator, object? value = null, object? upperBound = null)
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
    public IUpdateReadyQueryBuilder OrWhere(string column, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        this.state.Conditions.OrWhere(column, @operator, value, upperBound);
        return this;
    }

    /// <inheritdoc />
    /// <param name="configure">The configure value.</param>
    /// <returns>The operation result.</returns>
    public IUpdateReadyQueryBuilder Where(Action<IWhereGroup> configure)
    {
        return this.AndWhere(configure);
    }

    /// <inheritdoc />
    /// <param name="configure">The configure value.</param>
    /// <returns>The operation result.</returns>
    public IUpdateReadyQueryBuilder AndWhere(Action<IWhereGroup> configure)
    {
        this.state.AddGroup(configure, false);
        return this;
    }

    /// <inheritdoc />
    /// <param name="configure">The configure value.</param>
    /// <returns>The operation result.</returns>
    public IUpdateReadyQueryBuilder OrWhere(Action<IWhereGroup> configure)
    {
        this.state.AddGroup(configure, true);
        return this;
    }

    /// <inheritdoc />
    /// <returns>The operation result.</returns>
    public IUpdateReadyQueryBuilder AllowAllRows()
    {
        this.state.AllowAllRows();
        return this;
    }

    /// <inheritdoc />
    /// <returns>The operation result.</returns>
    public IBuiltQuery Build()
    {
        var table = this.state.ValidateFilteredWrite();
        if (this.assignments.Count == 0)
        {
            throw new InvalidOperationException("UPDATE requires at least one SET assignment.");
        }

        return this.state.Context.BuildUpdate(table, this.assignments, this.state.Conditions.Terms.ToArray(), this.state.Returning);
    }

    /// <inheritdoc />
    public QueryPlan BuildPlan()
    {
        var table = this.state.ValidateFilteredWrite();
        if (this.assignments.Count == 0)
        {
            throw new InvalidOperationException("UPDATE requires at least one SET assignment.");
        }

        return this.state.Context.BuildUpdatePlan(table, this.assignments, this.state.Conditions.Terms.ToArray(), this.state.Returning);
    }

    /// <inheritdoc />
    public IUpdateReadyQueryBuilder Returning(params string[] columns)
    {
        this.state.AddReturning(columns);
        return this;
    }
}
