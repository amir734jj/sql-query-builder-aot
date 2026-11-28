using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Interfaces;
using SqlQueryBuilderAot.Rendering;
using SqlQueryBuilderAot.States;
using SqlQueryBuilderAot.Utilities;

namespace SqlQueryBuilderAot.Builders;

internal sealed class StringInsertQueryBuilder : IInsertQueryBuilder
{
    private readonly QueryBuilderContext _context;
    private readonly List<string> _columns = [];
    private readonly List<object?[]> _rows = [];
    private readonly List<(string Column, object? Value)> _assignments = [];
    private readonly List<string> _returning = [];
    private string? _table;

    internal StringInsertQueryBuilder(QueryBuilderContext context)
    {
        _context = context;
    }

    public IInsertQueryBuilder Into(string table)
    {
        Guard.NotNullOrWhiteSpace(table);
        _table = table;
        return this;
    }

    public IInsertQueryBuilder Columns(params string[] columns)
    {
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

    public IInsertQueryBuilder Values(params object?[] values)
    {
        if (_assignments.Count > 0)
        {
            throw new InvalidOperationException("Value cannot be combined with Columns or Values.");
        }

        Guard.NotNull(values);
        if (values.Length == 0)
        {
            throw new ArgumentException("At least one value is required.", nameof(values));
        }

        _rows.Add(values.ToArray());
        return this;
    }

    public IInsertQueryBuilder Value(string column, object? value)
    {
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

    public IInsertQueryBuilder Returning(params string[] columns)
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
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T> : IInsertQueryBuilder<T>
{
    private readonly QueryBuilderContext _context;
    private readonly StringInsertQueryBuilder _builder;

    internal TypedInsertQueryBuilder(QueryBuilderContext context)
    {
        _context = context;
        _builder = new StringInsertQueryBuilder(context);
        _builder.Into(ModelMetadata<T>.GetTableName(context.Cache));
    }

    public IInsertQueryBuilder<T> Columns(params Expression<Func<T, object?>>[] properties)
    {
        Guard.NotNull(properties);
        var columns = properties.Select(property => ModelMetadata<T>.GetColumnName(property, _context.Cache)).ToArray();
        _builder.Columns(columns);
        return this;
    }

    public IInsertQueryBuilder<T> Value<TValue>(Expression<Func<T, TValue>> property, TValue value)
    {
        _builder.Value(ModelMetadata<T>.GetColumnName(property, _context.Cache), value);
        return this;
    }

    public IInsertQueryBuilder<T> Values(params object?[] values)
    {
        _builder.Values(values);
        return this;
    }

    public IInsertQueryBuilder<T> Returning(params Expression<Func<T, object?>>[] properties)
    {
        Guard.NotNull(properties);
        var columns = properties.Select(property => ModelMetadata<T>.GetColumnName(property, _context.Cache)).ToArray();
        _builder.Returning(columns);
        return this;
    }

    public IBuiltQuery Build()
    {
        return _builder.Build();
    }
}
