// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Builders;

using System.Linq.Expressions;
using System.Reflection;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Interfaces;
using SqlQueryBuilderAot.Models;
using SqlQueryBuilderAot.Rendering;
using SqlQueryBuilderAot.States;
using SqlQueryBuilderAot.Utilities;

/// <summary>Gets or sets the StringInsertQueryBuilder value.</summary>
internal sealed class StringInsertQueryBuilder : IInsertQueryBuilder, IInsertTargetQueryBuilder,
    ISingleRowInsertQueryBuilder, IInsertColumnsQueryBuilder, IMultiRowInsertQueryBuilder, IInsertReturningQueryBuilder
{
    /// <summary>Gets or sets the field value.</summary>
    private readonly QueryBuilderContext context;

    /// <summary>Gets or sets the field value.</summary>
    private readonly List<string> columns = [];

    /// <summary>Gets or sets the field value.</summary>
    private readonly List<object?[]> rows = [];

    /// <summary>Gets or sets the field value.</summary>
    private readonly List<(string Column, object? Value)> assignments = [];

    /// <summary>Gets or sets the field value.</summary>
    private readonly List<string> returning = [];

    /// <summary>Gets or sets the field value.</summary>
    private TableName? table;

    /// <summary>
    /// Initializes a new instance of the <see cref="StringInsertQueryBuilder"/> class.
    /// Initializes a name-based INSERT builder with the shared query context.
    /// </summary>
    /// <param name="context">The context value.</param>
    internal StringInsertQueryBuilder(QueryBuilderContext context)
    {
        this.context = context;
    }

    /// <inheritdoc />
    /// <param name="table">The table value.</param>
    /// <returns>The operation result.</returns>
    public IInsertTargetQueryBuilder Into(string table)
    {
        return this.Into(new TableName(table));
    }

    /// <inheritdoc />
    /// <param name="columns">The columns value.</param>
    /// <returns>The operation result.</returns>
    public IInsertColumnsQueryBuilder Columns(params string[] columns)
    {
        if (this.rows.Count > 0 || this.returning.Count > 0)
        {
            throw new InvalidOperationException("Insert columns cannot be changed after adding rows.");
        }

        if (this.assignments.Count > 0)
        {
            throw new InvalidOperationException("Value cannot be combined with Columns or Values.");
        }

        Guard.NotNull(columns);
        if (columns.Length == 0)
        {
            throw new ArgumentException("At least one insert column is required.", nameof(columns));
        }

        var names = new HashSet<string>(this.columns, StringComparer.Ordinal);
        foreach (var column in columns)
        {
            Guard.NotNullOrWhiteSpace(column);
            if (!names.Add(column))
            {
                throw new ArgumentException("Duplicate insert columns are not supported.", nameof(columns));
            }
        }

        this.columns.AddRange(columns);
        return this;
    }

    /// <inheritdoc />
    /// <param name="values">The values value.</param>
    /// <returns>The operation result.</returns>
    public IMultiRowInsertQueryBuilder Values(params object?[] values)
    {
        if (this.assignments.Count > 0)
        {
            throw new InvalidOperationException("Value cannot be combined with Columns or Values.");
        }

        Guard.NotNull(values);
        if (this.columns.Count == 0)
        {
            throw new InvalidOperationException("Insert columns must be specified before adding rows.");
        }

        if (this.returning.Count > 0)
        {
            throw new InvalidOperationException("Insert rows cannot be added after RETURNING.");
        }

        if (values.Length == 0)
        {
            throw new ArgumentException("At least one value is required.", nameof(values));
        }

        if (values.Length != this.columns.Count)
        {
            throw new ArgumentException("Every values row must match the number of insert columns.", nameof(values));
        }

        this.rows.Add(values.ToArray());
        return this;
    }

    /// <inheritdoc />
    /// <param name="column">The column value.</param>
    /// <param name="value">The value value.</param>
    /// <returns>The operation result.</returns>
    public ISingleRowInsertQueryBuilder Value(string column, object? value)
    {
        if (this.returning.Count > 0)
        {
            throw new InvalidOperationException("Insert values cannot be added after RETURNING.");
        }

        if (this.columns.Count > 0 || this.rows.Count > 0)
        {
            throw new InvalidOperationException("Value cannot be combined with Columns or Values.");
        }

        Guard.NotNullOrWhiteSpace(column);
        if (this.assignments.Any(assignment => assignment.Column == column))
        {
            throw new ArgumentException("Duplicate insert columns are not supported.", nameof(column));
        }

        this.assignments.Add((column, value));
        return this;
    }

    /// <inheritdoc />
    public ISingleRowInsertQueryBuilder ValueJson(string column, string? json)
    {
        JsonExpressions.ValidateWrite(json, this.context.Dialect);
        return this.Value(column, new JsonExpression.Document(json));
    }

    /// <inheritdoc />
    /// <param name="columns">The columns value.</param>
    /// <returns>The operation result.</returns>
    public IInsertReturningQueryBuilder Returning(params string[] columns)
    {
        ReturningColumns.Add(this.returning, columns);
        return this;
    }

    /// <inheritdoc />
    /// <returns>The operation result.</returns>
    public IBuiltQuery Build()
    {
        if (this.table is null)
        {
            throw new InvalidOperationException("A table must be specified.");
        }

        if (this.assignments.Count > 0)
        {
            return this.context.BuildInsert(
                this.table,
                this.assignments.Select(assignment => assignment.Column).ToArray(),
                [this.assignments.Select(assignment => assignment.Value).ToArray()],
                this.returning);
        }

        if (this.columns.Count == 0 || this.rows.Count == 0)
        {
            throw new InvalidOperationException("INSERT requires columns and at least one values row.");
        }

        if (this.rows.Any(row => row.Length != this.columns.Count))
        {
            throw new InvalidOperationException("Every values row must match the number of insert columns.");
        }

        return this.context.BuildInsert(this.table, this.columns, this.rows, this.returning);
    }

    /// <summary>Sets an explicitly mapped insert target.</summary>
    /// <param name="table">The table mapping.</param>
    /// <returns>The insert target builder.</returns>
    internal IInsertTargetQueryBuilder Into(TableName table)
    {
        if (this.table is not null)
        {
            throw new InvalidOperationException("The insert table has already been specified.");
        }

        this.table = table;
        return this;
    }
}
