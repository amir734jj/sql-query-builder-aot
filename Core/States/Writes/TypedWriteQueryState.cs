// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.States.Writes;

using System.Linq.Expressions;
using SqlQueryBuilderAot.Builders.Typed.Predicates;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Builders.Predicates;
using SqlQueryBuilderAot.Models.Schema;
using SqlQueryBuilderAot.States;
using SqlQueryBuilderAot.Utilities.Metadata;
using SqlQueryBuilderAot.Utilities.Predicates;
using SqlQueryBuilderAot.Utilities.Validation;

/// <summary>
/// Adapts write-filter state to a mapped target model.
/// </summary>
/// <typeparam name="T">The model mapped to the target table.</typeparam>
internal sealed class TypedWriteQueryState<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TypedWriteQueryState{T}"/> class.
    /// Initializes write state for the mapped model's table.
    /// </summary>
    /// <param name="context">The shared dialect and metadata cache.</param>
    internal TypedWriteQueryState(QueryBuilderContext context)
    {
        this.State = new WriteQueryState(context);
        this.State.SetTable(ModelMetadata<T>.GetTableName(context.Cache));
    }

    /// <summary>
    /// Gets the underlying write state.
    /// </summary>
    internal WriteQueryState State { get; }

    /// <summary>Appends mapped returning properties.</summary>
    /// <param name="properties">The properties to return.</param>
    internal void AddReturning(Expression<Func<T, object?>>[] properties)
    {
        Guard.NotNull(properties);
        var columns = properties.Select(property => ModelMetadata<T>.GetColumnName(property, this.State.Context.Cache)).ToArray();
        this.State.AddReturning(columns);
    }

    /// <summary>Adds a predicate on the mapped target.</summary>
    /// <param name="predicate">The predicate to translate.</param>
    /// <param name="isOr">Whether to combine using OR.</param>
    internal void Where(Expression<Func<T, bool>> predicate, bool isOr)
    {
        var parsed = TypedPredicateParser<T>.Parse(
            predicate,
            this.State.Context.Cache,
            this.State.RequireTable().Name,
            this.State.Context.Dialect);
        this.State.Conditions.AddPredicate(parsed, isOr);
    }

    /// <summary>Adds a condition on a mapped target property.</summary>
    /// <typeparam name="TValue">The selected property's type.</typeparam>
    /// <param name="property">Selects the target property to compare.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The comparison value, or lower bound for BETWEEN.</param>
    /// <param name="upperBound">The upper bound for BETWEEN, when required.</param>
    /// <param name="isOr">Whether to combine the condition using OR instead of AND.</param>
    internal void Where<TValue>(
        Expression<Func<T, TValue>> property,
        WhereOperator @operator,
        object? value,
        object? upperBound,
        bool isOr)
    {
        var column = new ColumnReference(ModelMetadata<T>.GetColumnName(property, this.State.Context.Cache), this.State.RequireTable().Name);
        this.State.Conditions.AddCondition(column, @operator, value, upperBound, isOr);
    }

    /// <summary>Adds a JSON text condition on the target model.</summary>
    /// <param name="property">The JSON property.</param>
    /// <param name="path">The portable JSON path.</param>
    /// <param name="operator">The text comparison operator.</param>
    /// <param name="value">The string value, collection, or lower bound.</param>
    /// <param name="upperBound">The upper string bound.</param>
    /// <param name="isOr">Whether to combine using OR.</param>
    internal void WhereJsonText(
        Expression<Func<T, object?>> property, string path, WhereOperator @operator, object? value, object? upperBound, bool isOr)
    {
        var column = new ColumnReference(ModelMetadata<T>.GetColumnName(property, this.State.Context.Cache), this.State.RequireTable().Name);
        this.State.Conditions.AddJsonCondition(column, path, @operator, value, upperBound, isOr);
    }

    /// <summary>
    /// Configures and adds a typed write-filter group.
    /// </summary>
    /// <param name="configure">Configures the nested conditions.</param>
    /// <param name="isOr">Whether to combine the group using OR instead of AND.</param>
    internal void AddGroup(Action<IWhereGroup<T>> configure, bool isOr)
    {
        Guard.NotNull(configure);
        var group = new TypedWhereGroup<T>(this.State.Context, this.GetAlias);
        configure(group);
        this.State.Conditions.AddGroup(group.Conditions, isOr);
    }

    /// <summary>
    /// Returns the target table name for a supported write-filter model.
    /// </summary>
    /// <param name="model">The model value.</param>
    /// <returns>The operation result.</returns>
    private string GetAlias(Type model)
    {
        return model == typeof(T)
            ? this.State.RequireTable().Name
            : throw new InvalidOperationException(
                "Write filters can only reference the target model directly; use EXISTS for other models.");
    }
}
