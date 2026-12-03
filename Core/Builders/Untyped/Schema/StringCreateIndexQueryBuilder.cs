// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Builders.Untyped.Schema;

using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Builders.Schema;
using SqlQueryBuilderAot.Interfaces.Output;
using SqlQueryBuilderAot.Models.Plans;
using SqlQueryBuilderAot.Models.Predicates;
using SqlQueryBuilderAot.Models.Schema;
using SqlQueryBuilderAot.States;
using SqlQueryBuilderAot.States.Schema;
using SqlQueryBuilderAot.Utilities.Validation;

/// <summary>Builds a name-based index definition.</summary>
internal sealed class StringCreateIndexQueryBuilder : ICreateIndexQueryBuilder
{
    private readonly QueryBuilderContext context;
    private readonly CreateIndexQueryState state;

    /// <summary>Initializes a new instance of the <see cref="StringCreateIndexQueryBuilder"/> class.</summary>
    /// <param name="context">The shared context.</param>
    /// <param name="name">The index name.</param>
    internal StringCreateIndexQueryBuilder(QueryBuilderContext context, string name)
    {
        Guard.NotNullOrWhiteSpace(name);
        this.context = context;
        this.state = new CreateIndexQueryState(name);
    }

    /// <inheritdoc />
    public ICreateIndexQueryBuilder Table(string table, string? schema = null)
    {
        return this.Table(new TableName(table, schema));
    }

    /// <inheritdoc />
    public ICreateIndexQueryBuilder Column(string column, SortDirection direction = SortDirection.Ascending)
    {
        Guard.NotNullOrWhiteSpace(column);
        if (!Enum.IsDefined(typeof(SortDirection), direction))
        {
            throw new ArgumentOutOfRangeException(nameof(direction), direction, "Unknown sort direction.");
        }

        if (this.state.Columns.Any(existing => string.Equals(existing.Name, column, StringComparison.OrdinalIgnoreCase)))
        {
            throw new ArgumentException("Duplicate index columns are not supported.", nameof(column));
        }

        this.state.Columns.Add((column, direction));
        return this;
    }

    /// <inheritdoc />
    public ICreateIndexQueryBuilder Unique()
    {
        this.state.Unique = true;
        return this;
    }

    /// <inheritdoc />
    public ICreateIndexQueryBuilder IfNotExists()
    {
        this.state.IfNotExists = true;
        return this;
    }

    /// <inheritdoc />
    public ICreateIndexQueryBuilder Where(string column, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        return this.AddCondition(column, @operator, value, upperBound, false);
    }

    /// <inheritdoc />
    public ICreateIndexQueryBuilder OrWhere(string column, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        return this.AddCondition(column, @operator, value, upperBound, true);
    }

    /// <inheritdoc />
    public IBuiltQuery Build()
    {
        return this.context.BuildCreateIndex(this.state);
    }

    /// <inheritdoc />
    public QueryPlan BuildPlan()
    {
        return this.context.BuildCreateIndexPlan(this.state);
    }

    /// <summary>Sets the mapped table.</summary>
    /// <param name="table">The mapped table.</param>
    /// <returns>The index builder.</returns>
    internal StringCreateIndexQueryBuilder Table(TableName table)
    {
        if (this.state.Table is not null)
        {
            throw new InvalidOperationException("The index table can only be specified once per query.");
        }

        this.state.Table = table;
        return this;
    }

    private ICreateIndexQueryBuilder AddCondition(string column, WhereOperator @operator, object? value, object? upperBound, bool or)
    {
        var condition = WhereCondition.Create(new ColumnReference(column), @operator, value, upperBound);
        condition = condition with { Values = condition.Values.Select(item => item is byte[] bytes ? bytes.ToArray() : item).ToArray() };
        this.state.Conditions.Add((or, condition));
        return this;
    }
}
