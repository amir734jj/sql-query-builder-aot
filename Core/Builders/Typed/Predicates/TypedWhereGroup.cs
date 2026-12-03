// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Builders.Typed.Predicates;

using System.Linq.Expressions;
using SqlQueryBuilderAot.Builders.Untyped.Predicates;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Builders.Predicates;
using SqlQueryBuilderAot.Interfaces.Builders.Queries;
using SqlQueryBuilderAot.Models.Predicates;
using SqlQueryBuilderAot.Models.Schema;
using SqlQueryBuilderAot.States;
using SqlQueryBuilderAot.Utilities.Metadata;
using SqlQueryBuilderAot.Utilities.Predicates;
using SqlQueryBuilderAot.Utilities.Queries;
using SqlQueryBuilderAot.Utilities.Validation;

/// <summary>Gets or sets the TypedWhereGroup value.</summary>
/// <typeparam name="T">The t type.</typeparam>
internal sealed class TypedWhereGroup<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T> : IWhereGroup<T>
{
    private readonly QueryBuilderContext context;

    private readonly Func<Type, string> getAlias;

    /// <summary>
    /// Initializes a new instance of the <see cref="TypedWhereGroup{T}"/> class.
    /// Initializes a condition group with the shared query context.
    /// </summary>
    /// <param name="context">The context value.</param>
    /// <param name="getAlias">The get alias value.</param>
    internal TypedWhereGroup(QueryBuilderContext context, Func<Type, string> getAlias)
    {
        this.context = context;
        this.getAlias = getAlias;
        this.Conditions = new WhereGroup(context);
    }

    /// <summary>Gets the Conditions value.</summary>
    internal WhereGroup Conditions { get; }

    /// <inheritdoc />
    public IWhereGroup<T> WhereJsonText(
        Expression<Func<T, object?>> property, string path, WhereOperator @operator, object? value = null, object? upperBound = null, bool or = false)
    {
        return this.WhereJsonText<T>(property, path, @operator, value, upperBound, or);
    }

    /// <inheritdoc />
    public IWhereGroup<T> WhereJsonText<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource>(
        Expression<Func<TSource, object?>> property, string path, WhereOperator @operator, object? value = null, object? upperBound = null, bool or = false)
    {
        var column = new ColumnReference(ModelMetadata<TSource>.GetColumnName(property, this.context.Cache), this.getAlias(typeof(TSource)));
        this.Conditions.AddJsonCondition(column, path, @operator, value, upperBound, or);
        return this;
    }

    /// <inheritdoc />
    public IWhereGroup<T> WhereSubquery<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
            Expression<Func<T, object?>> property,
            WhereOperator @operator,
            Action<ISelectQueryBuilder<TInner>> configure,
            Expression<Func<T, TInner, bool>>? on = null,
            bool or = false)
    {
        var column = new ColumnReference(ModelMetadata<T>.GetColumnName(property, this.context.Cache), this.getAlias(typeof(T)));
        var keyword = SubqueryFactory.Comparison(@operator);
        var source = SubqueryFactory.SingleColumn(ExistsPredicateFactory.Create(configure, on, this.getAlias, false, this.context).Query);
        this.Conditions.AddPredicate(new WhereSubqueryPredicate(column, keyword, source, on is not null), or);
        return this;
    }

    /// <inheritdoc />
    public IWhereGroup<T> WhereInSubquery<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
            Expression<Func<T, object?>> property,
            Action<ISelectQueryBuilder<TInner>> configure,
            Expression<Func<T, TInner, bool>>? on = null,
            bool negated = false,
            bool or = false)
    {
        var column = new ColumnReference(ModelMetadata<T>.GetColumnName(property, this.context.Cache), this.getAlias(typeof(T)));
        var source = SubqueryFactory.SingleColumn(ExistsPredicateFactory.Create(configure, on, this.getAlias, false, this.context).Query);
        this.Conditions.AddPredicate(new WhereSubqueryPredicate(column, negated ? "NOT IN" : "IN", source, on is not null), or);
        return this;
    }

    /// <inheritdoc />
    public IWhereGroup<T> WhereExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on = null)
    {
        return this.AddExists(configure, on, false, false);
    }

    /// <inheritdoc />
    public IWhereGroup<T> OrWhereExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on = null)
    {
        return this.AddExists(configure, on, false, true);
    }

    /// <inheritdoc />
    public IWhereGroup<T> WhereNotExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on = null)
    {
        return this.AddExists(configure, on, true, false);
    }

    /// <inheritdoc />
    public IWhereGroup<T> OrWhereNotExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on = null)
    {
        return this.AddExists(configure, on, true, true);
    }

    /// <inheritdoc />
    public IWhereGroup<T> Where(Expression<Func<T, bool>> predicate)
        => this.AddPredicate(predicate, false);

    /// <inheritdoc />
    public IWhereGroup<T> AndWhere(Expression<Func<T, bool>> predicate)
        => this.AddPredicate(predicate, false);

    /// <inheritdoc />
    public IWhereGroup<T> OrWhere(Expression<Func<T, bool>> predicate)
        => this.AddPredicate(predicate, true);

    /// <inheritdoc />
    public IWhereGroup<T> Where<TValue>(
        Expression<Func<T, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        return this.Where<T, TValue>(property, @operator, value, upperBound);
    }

    /// <inheritdoc />
    public IWhereGroup<T> Where<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        Expression<Func<TSource, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        return this.AddCondition(property, @operator, value, upperBound, false);
    }

    /// <inheritdoc />
    public IWhereGroup<T> AndWhere<TValue>(
        Expression<Func<T, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        return this.Where<T, TValue>(property, @operator, value, upperBound);
    }

    /// <inheritdoc />
    public IWhereGroup<T> AndWhere<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        Expression<Func<TSource, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        return this.Where<TSource, TValue>(property, @operator, value, upperBound);
    }

    /// <inheritdoc />
    public IWhereGroup<T> OrWhere<TValue>(
        Expression<Func<T, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        return this.OrWhere<T, TValue>(property, @operator, value, upperBound);
    }

    /// <inheritdoc />
    public IWhereGroup<T> OrWhere<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        Expression<Func<TSource, TValue>> property, WhereOperator @operator, object? value = null, object? upperBound = null)
    {
        return this.AddCondition(property, @operator, value, upperBound, true);
    }

    /// <inheritdoc />
    public IWhereGroup<T> Where(Action<IWhereGroup<T>> configure)
    {
        return this.AndWhere(configure);
    }

    /// <inheritdoc />
    public IWhereGroup<T> AndWhere(Action<IWhereGroup<T>> configure)
    {
        return this.ConfigureGroup(configure, false);
    }

    /// <inheritdoc />
    public IWhereGroup<T> OrWhere(Action<IWhereGroup<T>> configure)
    {
        return this.ConfigureGroup(configure, true);
    }

    /// <summary>
    /// Adds an EXISTS or NOT EXISTS predicate to the group.
    /// </summary>
    /// <param name="configure">The configure value.</param>
    /// <param name="on">The on value.</param>
    /// <param name="negated">The negated value.</param>
    /// <param name="isOr">The is or value.</param>
    /// <typeparam name="TInner">The tinner type.</typeparam>
    /// <returns>The operation result.</returns>
    private IWhereGroup<T> AddExists<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInner>(
        Action<ISelectQueryBuilder<TInner>> configure, Expression<Func<T, TInner, bool>>? on, bool negated, bool isOr)
    {
        this.Conditions.AddPredicate(ExistsPredicateFactory.Create(configure, on, this.getAlias, negated, this.context), isOr);
        return this;
    }

    private IWhereGroup<T> AddPredicate(Expression<Func<T, bool>> predicate, bool or)
    {
        this.Conditions.AddPredicate(
            TypedPredicateParser<T>.Parse(predicate, this.context.Cache, this.getAlias(typeof(T)), this.context.Dialect), or);
        return this;
    }

    /// <summary>
    /// Adds a column condition to the group.
    /// </summary>
    /// <param name="property">The property value.</param>
    /// <param name="operator">The SQL comparison operator.</param>
    /// <param name="value">The value value.</param>
    /// <param name="upperBound">The upper bound value.</param>
    /// <param name="isOr">The is or value.</param>
    /// <typeparam name="TSource">The tsource type.</typeparam>
    /// <typeparam name="TValue">The tvalue type.</typeparam>
    /// <returns>The operation result.</returns>
    private IWhereGroup<T> AddCondition<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TSource, TValue>(
        Expression<Func<TSource, TValue>> property, WhereOperator @operator, object? value, object? upperBound, bool isOr)
    {
        var alias = this.getAlias(typeof(TSource));
        this.Conditions.AddCondition(new ColumnReference(ModelMetadata<TSource>.GetColumnName(property, this.context.Cache), alias), @operator, value, upperBound, isOr);
        return this;
    }

    /// <summary>
    /// Configures and adds a nested condition group.
    /// </summary>
    /// <param name="configure">The configure value.</param>
    /// <param name="isOr">The is or value.</param>
    /// <returns>The operation result.</returns>
    private IWhereGroup<T> ConfigureGroup(Action<IWhereGroup<T>> configure, bool isOr)
    {
        Guard.NotNull(configure);
        var group = new TypedWhereGroup<T>(this.context, this.getAlias);
        configure(group);
        this.Conditions.AddGroup(group.Conditions, isOr);
        return this;
    }
}
