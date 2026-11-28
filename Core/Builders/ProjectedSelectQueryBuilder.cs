using System.Linq.Expressions;
using System.Reflection;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces;
using SqlQueryBuilderAot.Models;
using SqlQueryBuilderAot.Rendering;
using SqlQueryBuilderAot.States;
using SqlQueryBuilderAot.Utilities;

namespace SqlQueryBuilderAot.Builders;

internal sealed class ProjectedSelectQueryBuilder<T> : IProjectedSelectQueryBuilder<T>
{
    private readonly QueryState _source;
    private readonly ISqlDialect _dialect;
    private readonly HashSet<string> _aliases;
    private readonly List<SqlExpression> _columns = [];
    private readonly List<WhereTerm> _conditions = [];
    private readonly List<(ColumnReference Column, string Direction)> _orderBy = [];

    /// <summary>
    /// Initializes an outer SELECT over the supplied typed projection.
    /// </summary>
    internal ProjectedSelectQueryBuilder(QueryState source, string[] aliases, ISqlDialect dialect)
    {
        _source = source;
        _dialect = dialect;
        _aliases = new HashSet<string>(aliases, StringComparer.Ordinal);
    }

    /// <inheritdoc />
    public IProjectedSelectQueryBuilder<T> Select(params Expression<Func<T, object?>>[] properties)
    {
        Guard.NotNull(properties);
        if (properties.Length == 0)
        {
            throw new ArgumentException("At least one projected property is required.", nameof(properties));
        }

        var columns = properties.Select(GetColumn).Select(column => new SqlExpression(column)).ToArray();
        _columns.AddRange(columns);
        return this;
    }

    /// <inheritdoc />
    public IProjectedSelectQueryBuilder<T> Where<TValue>(Expression<Func<T, TValue>> property,
        WhereOperator @operator, object? value = null, object? upperBound = null) =>
        AddCondition(property, @operator, value, upperBound, false);

    /// <inheritdoc />
    public IProjectedSelectQueryBuilder<T> AndWhere<TValue>(Expression<Func<T, TValue>> property,
        WhereOperator @operator, object? value = null, object? upperBound = null) =>
        AddCondition(property, @operator, value, upperBound, false);

    /// <inheritdoc />
    public IProjectedSelectQueryBuilder<T> OrWhere<TValue>(Expression<Func<T, TValue>> property,
        WhereOperator @operator, object? value = null, object? upperBound = null) =>
        AddCondition(property, @operator, value, upperBound, true);

    /// <summary>
    /// Adds a condition on a projected property to the outer query.
    /// </summary>
    private IProjectedSelectQueryBuilder<T> AddCondition<TValue>(Expression<Func<T, TValue>> property,
        WhereOperator @operator, object? value, object? upperBound, bool isOr)
    {
        _conditions.Add(new WhereTerm(isOr, WhereCondition.Create(GetColumn(property), @operator, value, upperBound)));
        return this;
    }

    /// <inheritdoc />
    public IProjectedSelectQueryBuilder<T> OrderBy<TValue>(Expression<Func<T, TValue>> property,
        SortDirection direction = SortDirection.Ascending)
    {
        var column = GetColumn(property);
        var keyword = direction switch
        {
            SortDirection.Ascending => "ASC",
            SortDirection.Descending => "DESC",
            _ => throw new ArgumentOutOfRangeException(nameof(direction), direction, "Unknown sort direction.")
        };
        _orderBy.Add((column, keyword));
        return this;
    }

    /// <inheritdoc />
    public IBuiltQuery Build()
    {
        var columns = _columns.Count == 0
            ? _source.Columns.Select(expression => new SqlExpression(new ColumnReference(expression.Alias!))).ToArray()
            : _columns.ToArray();
        var query = new QueryState("", "projection", true, false, columns, [], _conditions.ToArray(), [], [],
            _orderBy.ToArray(), _source);
        return QueryRenderer.Build(query, _dialect);
    }

    /// <summary>
    /// Resolves and validates a property present in the projection.
    /// </summary>
    private ColumnReference GetColumn<TValue>(Expression<Func<T, TValue>> property)
    {
        Guard.NotNull(property);
        var body = property.Body;
        if (body is UnaryExpression { NodeType: ExpressionType.Convert, Method: null, Type: var type } unary
            && type == typeof(object))
        {
            body = unary.Operand;
        }

        if (body is not MemberExpression { Member: PropertyInfo member } selected
            || selected.Expression != property.Parameters[0] || !_aliases.Contains(member.Name))
        {
            throw new ArgumentException("Select a property present in the projection.", nameof(property));
        }

        return new ColumnReference(member.Name);
    }
}
