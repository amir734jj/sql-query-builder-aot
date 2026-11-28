using System.Linq.Expressions;
using System.Reflection;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Interfaces;
using SqlQueryBuilderAot.Rendering;
using SqlQueryBuilderAot.States;
using SqlQueryBuilderAot.Utilities;

namespace SqlQueryBuilderAot.Builders;

internal sealed class StringInsertQueryBuilder : IInsertQueryBuilder, IInsertTargetQueryBuilder,
    ISingleRowInsertQueryBuilder, IInsertColumnsQueryBuilder, IMultiRowInsertQueryBuilder, IInsertReturningQueryBuilder
{
    private readonly QueryBuilderContext _context;
    private readonly List<string> _columns = [];
    private readonly List<object?[]> _rows = [];
    private readonly List<(string Column, object? Value)> _assignments = [];
    private readonly List<string> _returning = [];
    private string? _table;

    /// <summary>
    /// Initializes a name-based INSERT builder with the shared query context.
    /// </summary>
    internal StringInsertQueryBuilder(QueryBuilderContext context)
    {
        _context = context;
    }

    /// <inheritdoc />
    public IInsertTargetQueryBuilder Into(string table)
    {
        Guard.NotNullOrWhiteSpace(table);
        if (_table is not null)
        {
            throw new InvalidOperationException("The insert table has already been specified.");
        }

        _table = table;
        return this;
    }

    /// <inheritdoc />
    public IInsertColumnsQueryBuilder Columns(params string[] columns)
    {
        if (_rows.Count > 0 || _returning.Count > 0)
        {
            throw new InvalidOperationException("Insert columns cannot be changed after adding rows.");
        }

        if (_assignments.Count > 0)
        {
            throw new InvalidOperationException("Value cannot be combined with Columns or Values.");
        }

        Guard.NotNull(columns);
        if (columns.Length == 0)
        {
            throw new ArgumentException("At least one insert column is required.", nameof(columns));
        }

        var names = new HashSet<string>(_columns, StringComparer.Ordinal);
        foreach (var column in columns)
        {
            Guard.NotNullOrWhiteSpace(column);
            if (!names.Add(column))
            {
                throw new ArgumentException("Duplicate insert columns are not supported.", nameof(columns));
            }
        }

        _columns.AddRange(columns);
        return this;
    }

    /// <inheritdoc />
    public IMultiRowInsertQueryBuilder Values(params object?[] values)
    {
        if (_assignments.Count > 0)
        {
            throw new InvalidOperationException("Value cannot be combined with Columns or Values.");
        }

        Guard.NotNull(values);
        if (_columns.Count == 0)
        {
            throw new InvalidOperationException("Insert columns must be specified before adding rows.");
        }

        if (_returning.Count > 0)
        {
            throw new InvalidOperationException("Insert rows cannot be added after RETURNING.");
        }

        if (values.Length == 0)
        {
            throw new ArgumentException("At least one value is required.", nameof(values));
        }

        if (values.Length != _columns.Count)
        {
            throw new ArgumentException("Every values row must match the number of insert columns.", nameof(values));
        }

        _rows.Add(values.ToArray());
        return this;
    }

    /// <inheritdoc />
    public ISingleRowInsertQueryBuilder Value(string column, object? value)
    {
        if (_returning.Count > 0)
        {
            throw new InvalidOperationException("Insert values cannot be added after RETURNING.");
        }

        if (_columns.Count > 0 || _rows.Count > 0)
        {
            throw new InvalidOperationException("Value cannot be combined with Columns or Values.");
        }

        Guard.NotNullOrWhiteSpace(column);
        if (_assignments.Any(assignment => assignment.Column == column))
        {
            throw new ArgumentException("Duplicate insert columns are not supported.", nameof(column));
        }

        _assignments.Add((column, value));
        return this;
    }

    /// <inheritdoc />
    public IInsertReturningQueryBuilder Returning(params string[] columns)
    {
        Guard.NotNull(columns);
        if (columns.Length == 0)
        {
            throw new ArgumentException("At least one returning column is required.", nameof(columns));
        }

        var names = new HashSet<string>(_returning, StringComparer.Ordinal);
        foreach (var column in columns)
        {
            Guard.NotNullOrWhiteSpace(column);
            if (!names.Add(column))
            {
                throw new ArgumentException("Duplicate returning columns are not supported.", nameof(columns));
            }
        }

        _returning.AddRange(columns);
        return this;
    }

    /// <inheritdoc />
    public IBuiltQuery Build()
    {
        if (_table is null)
        {
            throw new InvalidOperationException("A table must be specified.");
        }

        if (_assignments.Count > 0)
        {
            return WriteQueryRenderer.Insert(_table, _assignments.Select(assignment => assignment.Column).ToArray(),
                [_assignments.Select(assignment => assignment.Value).ToArray()], _returning, _context.Dialect);
        }

        if (_columns.Count == 0 || _rows.Count == 0)
        {
            throw new InvalidOperationException("INSERT requires columns and at least one values row.");
        }

        if (_rows.Any(row => row.Length != _columns.Count))
        {
            throw new InvalidOperationException("Every values row must match the number of insert columns.");
        }

        return WriteQueryRenderer.Insert(_table, _columns, _rows, _returning, _context.Dialect);
    }
}

internal sealed class TypedInsertQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T> :
    IInsertQueryBuilder<T>, ISingleRowInsertQueryBuilder<T>, IInsertColumnsQueryBuilder<T>,
    IMultiRowInsertQueryBuilder<T>, IInsertReturningQueryBuilder<T>
{
    private readonly QueryBuilderContext _context;
    private readonly StringInsertQueryBuilder _builder;
    private readonly List<PropertyInfo> _properties = [];
    private bool _hasRows;

    /// <summary>
    /// Initializes an INSERT builder for the mapped model.
    /// </summary>
    internal TypedInsertQueryBuilder(QueryBuilderContext context)
    {
        _context = context;
        _builder = new StringInsertQueryBuilder(context);
        _builder.Into(ModelMetadata<T>.GetTableName(context.Cache));
    }

    /// <inheritdoc />
    public IInsertColumnsQueryBuilder<T> Columns(params Expression<Func<T, object?>>[] properties)
    {
        Guard.NotNull(properties);
        if (_hasRows)
        {
            throw new InvalidOperationException("Insert columns cannot be changed after adding rows.");
        }

        var columns = properties.Select(property => ModelMetadata<T>.GetColumnName(property, _context.Cache)).ToArray();
        var selectedProperties = properties.Select(ModelMetadata<T>.GetProperty).ToArray();
        _builder.Columns(columns);
        _properties.AddRange(selectedProperties);
        return this;
    }

    /// <inheritdoc />
    public ISingleRowInsertQueryBuilder<T> Value<TValue>(Expression<Func<T, TValue>> property, TValue value)
    {
        _builder.Value(ModelMetadata<T>.GetColumnName(property, _context.Cache), value);
        return this;
    }

    /// <inheritdoc />
    public IMultiRowInsertQueryBuilder<T> Values(IEnumerable<T> rows)
    {
        Guard.NotNull(rows);
        if (_properties.Count == 0)
        {
            throw new InvalidOperationException("Insert columns must be specified before adding rows.");
        }

        var values = rows.Select(row =>
        {
            Guard.NotNull(row);
            return _properties.Select(property => property.GetValue(row)).ToArray();
        }).ToArray();
        if (values.Length == 0)
        {
            throw new ArgumentException("At least one insert row is required.", nameof(rows));
        }

        foreach (var row in values)
        {
            _builder.Values(row);
        }

        _hasRows = true;
        return this;
    }

    /// <inheritdoc />
    public IInsertReturningQueryBuilder<T> Returning(params Expression<Func<T, object?>>[] properties)
    {
        Guard.NotNull(properties);
        var columns = properties.Select(property => ModelMetadata<T>.GetColumnName(property, _context.Cache)).ToArray();
        _builder.Returning(columns);
        return this;
    }

    /// <inheritdoc />
    public IBuiltQuery Build()
    {
        return _builder.Build();
    }
}
