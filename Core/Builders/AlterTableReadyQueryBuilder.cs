// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Builders;

using SqlQueryBuilderAot.Interfaces.Builders.Schema;
using SqlQueryBuilderAot.Interfaces.Output;
using SqlQueryBuilderAot.Models.Plans;
using SqlQueryBuilderAot.States;
using SqlQueryBuilderAot.States.Schema;
using SqlQueryBuilderAot.Utilities.Schema;

/// <summary>Builds an immutable schema operation.</summary>
/// <param name="context">The shared dialect and caches.</param>
/// <param name="state">The schema snapshot.</param>
internal sealed class AlterTableReadyQueryBuilder(QueryBuilderContext context, AlterTableQueryState state) : IAlterTableColumnQueryBuilder
{
    /// <inheritdoc />
    public IAlterTableColumnQueryBuilder Default(object? value)
    {
        if (state.Action is not AlterTableAction.ColumnChange change)
        {
            throw new InvalidOperationException("Defaults can only be configured on added or changed columns.");
        }

        var column = change.Column with
        {
            HasDefault = true,
            DefaultValue = value is byte[] bytes ? bytes.ToArray() : value,
        };
        ColumnDefinitionValidator.ValidateDefault(column, primaryKey: false);
        if (change.Column.HasDefault)
        {
            throw new InvalidOperationException("A default can only be specified once per column.");
        }

        return new AlterTableReadyQueryBuilder(context, state with { Action = change with { Column = column } });
    }

    /// <inheritdoc />
    public IBuiltQuery Build()
    {
        return context.BuildAlterTable(state);
    }

    /// <inheritdoc />
    public QueryPlan BuildPlan()
    {
        return context.BuildAlterTablePlan(state);
    }
}
