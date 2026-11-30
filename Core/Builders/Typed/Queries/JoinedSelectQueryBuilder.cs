// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Builders.Typed.Queries;

using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Builders.Queries;
using SqlQueryBuilderAot.Models.Joins;
using SqlQueryBuilderAot.Models.Predicates;
using SqlQueryBuilderAot.Utilities.Predicates;
using SqlQueryBuilderAot.Utilities.Validation;

/// <summary>Shares a typed SELECT's state while exposing joined filters.</summary>
/// <typeparam name="T">The root model.</typeparam>
/// <typeparam name="TLeft">The source model.</typeparam>
/// <typeparam name="TRight">The joined model.</typeparam>
internal sealed class JoinedSelectQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T,
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TLeft,
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TRight>
    : TypedSelectQueryBuilder<T>, IJoinedSelectQueryBuilder<T, TLeft, TRight>
{
    /// <summary>Initializes a new instance of the <see cref="JoinedSelectQueryBuilder{T, TLeft, TRight}"/> class.</summary>
    /// <param name="source">The existing builder.</param>
    internal JoinedSelectQueryBuilder(TypedSelectQueryBuilder<T> source)
        : base(source)
    {
    }

    /// <inheritdoc />
    public INamedJoinedSelectQueryBuilder<T, TShape> As<TShape>(Expression<Func<TLeft, TRight, TShape>> shape)
    {
        return new NamedJoinedSelectQueryBuilder<T, TLeft, TRight, TShape>(this, shape);
    }

    /// <inheritdoc />
    public IJoinedSelectQueryBuilder<T, TLeft, TRight> Where(Expression<Func<JoinedRow<TLeft, TRight>, bool>> predicate)
        => this.AddPredicate(predicate, false);

    /// <inheritdoc />
    public IJoinedSelectQueryBuilder<T, TLeft, TRight> AndWhere(Expression<Func<JoinedRow<TLeft, TRight>, bool>> predicate)
        => this.AddPredicate(predicate, false);

    /// <inheritdoc />
    public IJoinedSelectQueryBuilder<T, TLeft, TRight> OrWhere(Expression<Func<JoinedRow<TLeft, TRight>, bool>> predicate)
        => this.AddPredicate(predicate, true);

    /// <inheritdoc />
    public IJoinedSelectQueryBuilder<T, TLeft, TRight> Where(
        Expression<Func<JoinedRow<TLeft, TRight>, object?>> property,
        WhereOperator @operator,
        object? value = null,
        object? upperBound = null)
        => this.AddCondition(property, @operator, value, upperBound, false);

    /// <inheritdoc />
    public IJoinedSelectQueryBuilder<T, TLeft, TRight> AndWhere(
        Expression<Func<JoinedRow<TLeft, TRight>, object?>> property,
        WhereOperator @operator,
        object? value = null,
        object? upperBound = null)
        => this.AddCondition(property, @operator, value, upperBound, false);

    /// <inheritdoc />
    public IJoinedSelectQueryBuilder<T, TLeft, TRight> OrWhere(
        Expression<Func<JoinedRow<TLeft, TRight>, object?>> property,
        WhereOperator @operator,
        object? value = null,
        object? upperBound = null)
        => this.AddCondition(property, @operator, value, upperBound, true);

    private IJoinedSelectQueryBuilder<T, TLeft, TRight> AddPredicate(
        Expression<Func<JoinedRow<TLeft, TRight>, bool>> predicate,
        bool or)
    {
        Guard.NotNull(predicate);
        var parsed = JoinedPredicateParser<TLeft, TRight>.Parse(predicate.Body, predicate.Parameters[0], this.Context.Cache, this.GetAlias);
        this.AddJoinedPredicate(parsed, or);
        return this;
    }

    private IJoinedSelectQueryBuilder<T, TLeft, TRight> AddCondition(
        Expression<Func<JoinedRow<TLeft, TRight>, object?>> property,
        WhereOperator @operator,
        object? value,
        object? upperBound,
        bool or)
    {
        Guard.NotNull(property);
        var column = JoinedPredicateParser<TLeft, TRight>.Column(property.Body, property.Parameters[0], this.Context.Cache, this.GetAlias)
            ?? throw new ArgumentException("Select a direct model property of Left or Right.", nameof(property));
        this.AddJoinedPredicate(WhereCondition.Create(column, @operator, value, upperBound), or);
        return this;
    }
}
