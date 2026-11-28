using System.Linq.Expressions;
using SqlQueryBuilderAot.Builders;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces;
using SqlQueryBuilderAot.Models;
using SqlQueryBuilderAot.Utilities;

namespace SqlQueryBuilderAot.States;

internal sealed class WriteQueryState
{
    internal QueryBuilderContext Context { get; }
    private string? _table;
    private bool _allowAllRows;

    /// <summary>
    /// Initializes write state and its condition group.
    /// </summary>
    internal WriteQueryState(QueryBuilderContext context)
    {
        Context = context;
        Conditions = new WhereGroup(context);
    }

    internal WhereGroup Conditions { get; }
    internal bool HasFilterOrAllRows => Conditions.Terms.Count > 0 || _allowAllRows;

    /// <summary>
    /// Sets the target table for the write.
    /// </summary>
    internal void SetTable(string table)
    {
        Guard.NotNullOrWhiteSpace(table);
        _table = table;
    }

    /// <summary>
    /// Explicitly permits a write without row filters.
    /// </summary>
    internal void AllowAllRows()
    {
        _allowAllRows = true;
    }

    /// <summary>
    /// Returns the target table or throws if none was specified.
    /// </summary>
    internal string RequireTable()
    {
        return _table ?? throw new InvalidOperationException("A table must be specified.");
    }

    /// <summary>
    /// Requires a target table and either a filter or explicit all-rows permission.
    /// </summary>
    internal string ValidateFilteredWrite()
    {
        var table = RequireTable();
        if (Conditions.Terms.Count == 0 && !_allowAllRows)
        {
            throw new InvalidOperationException("UPDATE and DELETE require a WHERE filter. Call AllowAllRows() to explicitly modify all rows.");
        }

        return table;
    }

    /// <summary>
    /// Configures and adds a write-filter group.
    /// </summary>
    internal void AddGroup(Action<IWhereGroup> configure, bool isOr)
    {
        Guard.NotNull(configure);
        var group = new WhereGroup(Context);
        configure(group);
        Conditions.AddGroup(group, isOr);
    }
}

internal sealed class TypedWriteQueryState<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>
{
    /// <summary>
    /// Initializes write state for the mapped model&apos;s table.
    /// </summary>
    internal TypedWriteQueryState(QueryBuilderContext context)
    {
        State = new WriteQueryState(context);
        State.SetTable(ModelMetadata<T>.GetTableName(context.Cache));
    }

    internal WriteQueryState State { get; }

    /// <summary>
    /// Adds a condition on a mapped target property.
    /// </summary>
    internal void Where<TValue>(Expression<Func<T, TValue>> property,
        WhereOperator @operator, object? value, object? upperBound, bool isOr)
    {
        var column = new ColumnReference(ModelMetadata<T>.GetColumnName(property, State.Context.Cache), State.RequireTable());
        State.Conditions.AddCondition(column, @operator, value, upperBound, isOr);
    }

    /// <summary>
    /// Configures and adds a typed write-filter group.
    /// </summary>
    internal void AddGroup(Action<IWhereGroup<T>> configure, bool isOr)
    {
        Guard.NotNull(configure);
        var group = new WhereGroup<T>(State.Context, GetAlias);
        configure(group);
        State.Conditions.AddGroup(group.Conditions, isOr);
    }

    /// <summary>
    /// Returns the target table name for a supported write-filter model.
    /// </summary>
    private string GetAlias(Type model)
    {
        return model == typeof(T)
            ? State.RequireTable()
            : throw new InvalidOperationException(
                "Write filters can only reference the target model directly; use EXISTS for other models.");
    }
}
