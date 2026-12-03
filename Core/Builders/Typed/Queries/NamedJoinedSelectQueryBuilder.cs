// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Builders.Typed.Queries;

using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Builders.Queries;
using SqlQueryBuilderAot.Models.Predicates;
using SqlQueryBuilderAot.Models.Schema;
using SqlQueryBuilderAot.Utilities.Predicates;
using SqlQueryBuilderAot.Utilities.Validation;

/// <summary>Exposes user-named join sides while sharing the original SELECT state.</summary>
/// <typeparam name="T">The root model.</typeparam>
/// <typeparam name="TLeft">The source model.</typeparam>
/// <typeparam name="TRight">The joined model.</typeparam>
/// <typeparam name="TShape">The named shape.</typeparam>
internal sealed class NamedJoinedSelectQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T,
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TLeft,
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TRight,
    TShape> : TypedSelectQueryBuilder<T>, INamedJoinedSelectQueryBuilder<T, TShape>
{
    private readonly string leftName;
    private readonly string rightName;
    private readonly string leftAlias;
    private readonly string rightAlias;

    /// <summary>Initializes a new instance of the <see cref="NamedJoinedSelectQueryBuilder{T, TLeft, TRight, TShape}"/> class.</summary>
    /// <param name="source">The existing builder.</param>
    /// <param name="shape">The shape mapping.</param>
    /// <param name="leftAlias">The SQL alias for the left model.</param>
    /// <param name="rightAlias">The SQL alias for the right model.</param>
    internal NamedJoinedSelectQueryBuilder(
        TypedSelectQueryBuilder<T> source,
        Expression<Func<TLeft, TRight, TShape>> shape,
        string leftAlias,
        string rightAlias)
        : base(source)
    {
        Guard.NotNull(shape);
        this.leftAlias = leftAlias;
        this.rightAlias = rightAlias;
        if (shape.Body is not NewExpression { Members.Count: 2, Arguments.Count: 2 } creation
            || creation.Members.Any(member => member is not System.Reflection.PropertyInfo))
        {
            throw new ArgumentException("Use an anonymous object containing each join parameter exactly once.", nameof(shape));
        }

        var leftIndex = creation.Arguments[0] == shape.Parameters[0] ? 0 : creation.Arguments[1] == shape.Parameters[0] ? 1 : -1;
        var rightIndex = creation.Arguments[0] == shape.Parameters[1] ? 0 : creation.Arguments[1] == shape.Parameters[1] ? 1 : -1;
        if (leftIndex < 0 || rightIndex < 0 || leftIndex == rightIndex)
        {
            throw new ArgumentException("Use an anonymous object containing each join parameter exactly once.", nameof(shape));
        }

        this.leftName = creation.Members[leftIndex].Name;
        this.rightName = creation.Members[rightIndex].Name;
    }

    /// <inheritdoc />
    public INamedJoinedSelectQueryBuilder<T, TShape> OrderBy<TValue>(Expression<Func<TShape, TValue>> property)
        => this.AddOrderBy(property, SortDirection.Ascending);

    /// <inheritdoc />
    public INamedJoinedSelectQueryBuilder<T, TShape> OrderByDescending<TValue>(Expression<Func<TShape, TValue>> property)
        => this.AddOrderBy(property, SortDirection.Descending);

    /// <inheritdoc />
    public INamedJoinedSelectQueryBuilder<T, TShape> Where(Expression<Func<TShape, bool>> predicate)
        => this.AddPredicate(predicate, false);

    /// <inheritdoc />
    public INamedJoinedSelectQueryBuilder<T, TShape> AndWhere(Expression<Func<TShape, bool>> predicate)
        => this.AddPredicate(predicate, false);

    /// <inheritdoc />
    public INamedJoinedSelectQueryBuilder<T, TShape> OrWhere(Expression<Func<TShape, bool>> predicate)
        => this.AddPredicate(predicate, true);

    /// <inheritdoc />
    public INamedJoinedSelectQueryBuilder<T, TShape> Where(
        Expression<Func<TShape, object?>> property,
        WhereOperator @operator,
        object? value = null,
        object? upperBound = null)
        => this.AddCondition(property, @operator, value, upperBound, false);

    /// <inheritdoc />
    public INamedJoinedSelectQueryBuilder<T, TShape> AndWhere(
        Expression<Func<TShape, object?>> property,
        WhereOperator @operator,
        object? value = null,
        object? upperBound = null)
        => this.AddCondition(property, @operator, value, upperBound, false);

    /// <inheritdoc />
    public INamedJoinedSelectQueryBuilder<T, TShape> OrWhere(
        Expression<Func<TShape, object?>> property,
        WhereOperator @operator,
        object? value = null,
        object? upperBound = null)
        => this.AddCondition(property, @operator, value, upperBound, true);

    private INamedJoinedSelectQueryBuilder<T, TShape> AddPredicate(Expression<Func<TShape, bool>> predicate, bool or)
    {
        Guard.NotNull(predicate);
        var parsed = PredicateParser.Parse(
            predicate.Body,
            body => this.Column(body, predicate.Parameters[0]),
            this.Context.Dialect);
        this.AddJoinedPredicate(parsed, or);
        return this;
    }

    private INamedJoinedSelectQueryBuilder<T, TShape> AddCondition(
        Expression<Func<TShape, object?>> property,
        WhereOperator @operator,
        object? value,
        object? upperBound,
        bool or)
    {
        Guard.NotNull(property);
        var column = this.Column(property.Body, property.Parameters[0])
            ?? throw new ArgumentException("Select a direct model property of a named join side.", nameof(property));
        this.AddJoinedPredicate(WhereCondition.Create(column, @operator, value, upperBound), or);
        return this;
    }

    private ColumnReference? Column(Expression body, ParameterExpression parameter)
    {
        return JoinedPredicateParser<TLeft, TRight>.Column(
            body,
            parameter,
            this.Context.Cache,
            this.GetAlias,
            this.leftName,
            this.rightName,
            this.leftAlias,
            this.rightAlias);
    }

    private INamedJoinedSelectQueryBuilder<T, TShape> AddOrderBy<TValue>(
        Expression<Func<TShape, TValue>> property,
        SortDirection direction)
    {
        Guard.NotNull(property);
        var column = this.Column(property.Body, property.Parameters[0])
            ?? throw new ArgumentException("Select a direct model property of a named join side.", nameof(property));
        this.AddOrderBy(column, direction);
        return this;
    }
}
