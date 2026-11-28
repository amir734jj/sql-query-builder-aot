using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;

namespace SqlQueryBuilderAot;

internal sealed class StringInsertQueryBuilder : IInsertQueryBuilder
{
    private readonly QueryBuilderContext _context;
    private readonly List<string> _columns = [];
    private readonly List<object?[]> _rows = [];
    private string? _table;

    internal StringInsertQueryBuilder(QueryBuilderContext context) => _context = context;

    public IInsertQueryBuilder Into(string table)
    {
        Guard.NotNullOrWhiteSpace(table);
        _table = table;
        return this;
    }

    public IInsertQueryBuilder Columns(params string[] columns)
    {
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
        Guard.NotNull(values);
        if (values.Length == 0)
        {
            throw new ArgumentException("At least one value is required.", nameof(values));
        }

        _rows.Add(values.ToArray());
        return this;
    }

    public IBuiltQuery Build() => _context.Build("INSERT", () =>
    {
        if (_table is null)
        {
            throw new InvalidOperationException("A table must be specified.");
        }

        if (_columns.Count == 0 || _rows.Count == 0)
        {
            throw new InvalidOperationException("INSERT requires columns and at least one values row.");
        }

        if (_rows.Any(row => row.Length != _columns.Count))
        {
            throw new InvalidOperationException("Every values row must match the number of insert columns.");
        }

        return WriteQueryRenderer.Insert(_table, _columns, _rows, _context.Dialect);
    });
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

    public IInsertQueryBuilder<T> Values(params object?[] values)
    {
        _builder.Values(values);
        return this;
    }

    public IBuiltQuery Build() => _builder.Build();
}
