// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Builders.Untyped.Writes;

using System.Linq.Expressions;
using System.Reflection;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Interfaces.Builders.Writes;
using SqlQueryBuilderAot.Interfaces.Dialects;
using SqlQueryBuilderAot.Interfaces.Dialects.Syntax;
using SqlQueryBuilderAot.Interfaces.Output;
using SqlQueryBuilderAot.Models.Expressions;
using SqlQueryBuilderAot.Models.Inserts;
using SqlQueryBuilderAot.Models.Plans;
using SqlQueryBuilderAot.Models.Schema;
using SqlQueryBuilderAot.States;
using SqlQueryBuilderAot.Utilities.Formatting;
using SqlQueryBuilderAot.Utilities.Json;
using SqlQueryBuilderAot.Utilities.Queries;
using SqlQueryBuilderAot.Utilities.Schema;
using SqlQueryBuilderAot.Utilities.Validation;

/// <summary>Gets or sets the StringInsertQueryBuilder value.</summary>
internal sealed class StringInsertQueryBuilder : IInsertQueryBuilder, IInsertTargetQueryBuilder,
    ISingleRowInsertQueryBuilder, IInsertColumnsQueryBuilder, IMultiRowInsertQueryBuilder, IInsertReturningQueryBuilder,
    IInsertConflictQueryBuilder, IUpsertSetQueryBuilder, IUpsertUpdateQueryBuilder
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

    private InsertConflictClause? conflict;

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
        if (this.rows.Count > 0 || this.returning.Count > 0 || this.conflict is not null)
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

        var names = new HashSet<string>(this.columns, SqlIdentifier.ColumnComparer(this.context.Dialect));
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

        if (this.returning.Count > 0 || this.conflict is not null)
        {
            throw new InvalidOperationException("Insert rows cannot be added after a conflict action or RETURNING.");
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
        if (this.returning.Count > 0 || this.conflict is not null)
        {
            throw new InvalidOperationException("Insert values cannot be added after a conflict action or RETURNING.");
        }

        if (this.columns.Count > 0 || this.rows.Count > 0)
        {
            throw new InvalidOperationException("Value cannot be combined with Columns or Values.");
        }

        Guard.NotNullOrWhiteSpace(column);
        if (this.assignments.Any(assignment => SqlIdentifier.ColumnComparer(this.context.Dialect).Equals(assignment.Column, column)))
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
    public IInsertConflictQueryBuilder OnConflict(params string[] columns)
    {
        this.ValidateConflictStart();
        if (this.context is
            {
                IsPlanningOnly: false,
                Dialect: not IDialectCapabilities
                {
                    InsertConflictSyntax: InsertConflictSyntax.OnConflict,
                },
            })
        {
            throw new NotSupportedException("The SQL dialect does not support ON CONFLICT.");
        }

        Guard.NotNull(columns);
        var target = columns.Length == 0 ? [] : ConstraintColumns.Validate(columns, SqlIdentifier.ColumnComparer(this.context.Dialect));
        this.conflict = new InsertConflictClause(target, InsertConflictAction.Pending, []);
        return this;
    }

    /// <inheritdoc />
    public IUpsertSetQueryBuilder OnDuplicateKeyUpdate()
    {
        this.ValidateConflictStart();
        if (this.context is
            {
                IsPlanningOnly: false,
                Dialect: not IDialectCapabilities
                {
                    InsertConflictSyntax: InsertConflictSyntax.OnDuplicateKey,
                },
            })
        {
            throw new NotSupportedException("The SQL dialect does not support ON DUPLICATE KEY UPDATE.");
        }

        this.conflict = new InsertConflictClause(null, InsertConflictAction.Update, []);
        return this;
    }

    /// <inheritdoc />
    public IInsertReturningQueryBuilder DoNothing()
    {
        var clause = this.PendingConflict();
        this.conflict = clause with { Action = InsertConflictAction.Nothing };
        return this;
    }

    /// <inheritdoc />
    public IUpsertSetQueryBuilder DoUpdate()
    {
        var clause = this.PendingConflict();
        if (clause.Columns is not { Length: > 0 })
        {
            throw new InvalidOperationException("DO UPDATE requires a nonempty conflict target.");
        }

        this.conflict = clause with { Action = InsertConflictAction.Update };
        return this;
    }

    /// <inheritdoc />
    public IUpsertUpdateQueryBuilder Set(string column, object? value)
    {
        var clause = this.UpdateConflict();
        Guard.NotNullOrWhiteSpace(column);
        this.ValidateUpdateColumns(clause, [column]);
        this.conflict = clause with { Assignments = clause.Assignments.Append(new InsertUpdateAssignment(column, value, false)).ToArray() };
        return this;
    }

    /// <inheritdoc />
    public IUpsertUpdateQueryBuilder SetFromInserted(params string[] columns)
    {
        var clause = this.UpdateConflict();
        var comparer = SqlIdentifier.ColumnComparer(this.context.Dialect);
        var names = ConstraintColumns.Validate(columns, comparer);
        this.ValidateUpdateColumns(clause, names);
        var inserted = this.InsertColumns();
        var additions = names.Select(name =>
        {
            var source = inserted.FirstOrDefault(column => comparer.Equals(column, name))
                ?? throw new ArgumentException($"Column '{name}' must appear in the INSERT list.", nameof(columns));
            return new InsertUpdateAssignment(source, null, true);
        }).ToArray();
        this.conflict = clause with { Assignments = clause.Assignments.Concat(additions).ToArray() };
        return this;
    }

    /// <inheritdoc />
    /// <param name="columns">The columns value.</param>
    /// <returns>The operation result.</returns>
    public IInsertReturningQueryBuilder Returning(params string[] columns)
    {
        this.ValidateConflictComplete();
        ReturningColumns.Add(this.returning, columns);
        return this;
    }

    /// <inheritdoc />
    /// <returns>The operation result.</returns>
    public IBuiltQuery Build()
    {
        var snapshot = this.Snapshot();
        return this.context.BuildInsert(snapshot.Table, snapshot.Columns, snapshot.Rows, this.returning, this.conflict);
    }

    /// <inheritdoc />
    public QueryPlan BuildPlan()
    {
        var snapshot = this.Snapshot();
        return this.context.BuildInsertPlan(snapshot.Table, snapshot.Columns, snapshot.Rows, this.returning, this.conflict);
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

    private (TableName Table, string[] Columns, object?[][] Rows) Snapshot()
    {
        if (this.table is null)
        {
            throw new InvalidOperationException("A table must be specified.");
        }

        this.ValidateConflictComplete();
        if (this.assignments.Count > 0)
        {
            return (
                this.table,
                this.assignments.Select(assignment => assignment.Column).ToArray(),
                [this.assignments.Select(assignment => assignment.Value).ToArray()]);
        }

        if (this.columns.Count == 0 || this.rows.Count == 0)
        {
            throw new InvalidOperationException("INSERT requires columns and at least one values row.");
        }

        if (this.rows.Any(row => row.Length != this.columns.Count))
        {
            throw new InvalidOperationException("Every values row must match the number of insert columns.");
        }

        return (this.table, this.columns.ToArray(), this.rows.Select(row => row.ToArray()).ToArray());
    }

    private IReadOnlyList<string> InsertColumns() =>
        this.assignments.Count > 0 ? this.assignments.Select(assignment => assignment.Column).ToArray() : this.columns;

    private void ValidateConflictStart()
    {
        if (this.conflict is not null || this.returning.Count > 0)
        {
            throw new InvalidOperationException("A conflict action must be selected once, before RETURNING.");
        }

        if (this.assignments.Count == 0 && this.rows.Count == 0)
        {
            throw new InvalidOperationException("Insert values must be supplied before selecting a conflict action.");
        }
    }

    private InsertConflictClause PendingConflict() =>
        this.conflict is { Action: InsertConflictAction.Pending } clause
            ? clause
            : throw new InvalidOperationException("Select ON CONFLICT before choosing its action.");

    private InsertConflictClause UpdateConflict() =>
        this.conflict is { Action: InsertConflictAction.Update } clause && this.returning.Count == 0
            ? clause
            : throw new InvalidOperationException("Update assignments require a conflict-update action before RETURNING.");

    private void ValidateUpdateColumns(InsertConflictClause clause, string[] columns)
    {
        var comparer = SqlIdentifier.ColumnComparer(this.context.Dialect);
        if (columns.Any(column => clause.Assignments.Any(assignment => comparer.Equals(assignment.Column, column))))
        {
            throw new ArgumentException("Duplicate conflict-update columns are not supported.", nameof(columns));
        }
    }

    private void ValidateConflictComplete()
    {
        if (this.conflict is { Action: InsertConflictAction.Pending })
        {
            throw new InvalidOperationException("ON CONFLICT requires DO NOTHING or DO UPDATE.");
        }

        if (this.conflict is { Action: InsertConflictAction.Update, Assignments.Length: 0 })
        {
            throw new InvalidOperationException("A conflict update requires at least one assignment.");
        }
    }
}
