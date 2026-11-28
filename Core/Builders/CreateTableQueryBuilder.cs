using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces;
using SqlQueryBuilderAot.Models;
using SqlQueryBuilderAot.Rendering;
using SqlQueryBuilderAot.States;
using SqlQueryBuilderAot.Utilities;

namespace SqlQueryBuilderAot.Builders;

internal sealed class StringCreateTableQueryBuilder : ICreateTableQueryBuilder,
    ICreateTableColumnsQueryBuilder, ICreateTableReadyQueryBuilder
{
    private readonly QueryBuilderContext _context;
    private readonly CreateTableQueryState _state = new();

    /// <summary>
    /// Initializes a name-based CREATE TABLE builder.
    /// </summary>
    internal StringCreateTableQueryBuilder(QueryBuilderContext context)
    {
        _context = context;
    }

    /// <inheritdoc />
    public ICreateTableColumnsQueryBuilder Table(string table)
    {
        Guard.NotNullOrWhiteSpace(table);
        _state.Table = table;
        return this;
    }

    /// <inheritdoc />
    public ICreateTableReadyQueryBuilder IfNotExists()
    {
        _state.IfNotExists = true;
        return this;
    }

    /// <inheritdoc />
    ICreateTableColumnsQueryBuilder ICreateTableColumnsQueryBuilder.IfNotExists()
    {
        IfNotExists();
        return this;
    }

    /// <inheritdoc />
    public ICreateTableReadyQueryBuilder Column(string name, ColumnType type, bool nullable = true,
        int? length = null, int? precision = null, int? scale = null)
    {
        var column = new ColumnDefinition(name, type, nullable, length, precision, scale);
        ColumnDefinitionValidator.Validate(column);
        if (_state.Columns.Any(existing => string.Equals(existing.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            throw new ArgumentException("Duplicate table columns are not supported.", nameof(name));
        }

        _state.Columns.Add(column);
        return this;
    }

    /// <summary>
    /// Updates the type and options of an existing column.
    /// </summary>
    internal void ConfigureColumn(string name, ColumnType type, bool? nullable,
        int? length, int? precision, int? scale)
    {
        var index = _state.ColumnIndex(name);
        var column = _state.Columns[index] with
        {
            Type = type,
            Nullable = nullable ?? _state.Columns[index].Nullable,
            Length = length,
            Precision = precision,
            Scale = scale
        };
        ColumnDefinitionValidator.Validate(column);
        _state.Columns[index] = column;
    }

    /// <inheritdoc />
    public ICreateTableReadyQueryBuilder PrimaryKey(params string[] columns)
    {
        _state.PrimaryKey = ValidateNames(columns);
        return this;
    }

    /// <inheritdoc />
    public ICreateTableReadyQueryBuilder AutoIncrement(string column)
    {
        Guard.NotNullOrWhiteSpace(column);
        if (_state.GeneratedKey is not null && _state.GeneratedKey != column)
        {
            throw new InvalidOperationException("Only one auto-increment column is supported.");
        }

        _state.GeneratedKey = column;
        return this;
    }

    /// <inheritdoc />
    public ICreateTableReadyQueryBuilder Unique(params string[] columns)
    {
        _state.UniqueConstraints.Add(ValidateNames(columns));
        return this;
    }

    /// <inheritdoc />
    public ICreateTableReadyQueryBuilder Default(string column, object? value)
    {
        var index = _state.ColumnIndex(column);
        var definition = _state.Columns[index] with
        {
            HasDefault = true,
            DefaultValue = value is byte[] bytes ? bytes.ToArray() : value
        };
        ColumnDefinitionValidator.ValidateDefault(definition, _state.PrimaryKey.Contains(column));
        _state.Columns[index] = definition;
        return this;
    }

    /// <inheritdoc />
    public ICreateTableReadyQueryBuilder ForeignKey(string[] columns, string referencedTable, params string[] referencedColumns)
    {
        Guard.NotNullOrWhiteSpace(referencedTable);
        var names = ValidateNames(columns);
        var references = ValidateNames(referencedColumns);
        if (names.Length != references.Length)
        {
            throw new ArgumentException("Foreign key and referenced column counts must match.", nameof(referencedColumns));
        }

        _state.ForeignKeys.Add(new ForeignKeyDefinition(names, referencedTable, references));
        return this;
    }

    /// <inheritdoc />
    public IBuiltQuery Build()
    {
        _state.Validate();
        return CreateTableQueryRenderer.Build(_state, _context.Dialect);
    }

    /// <summary>
    /// Validates a nonempty list of distinct constraint column names.
    /// </summary>
    private static string[] ValidateNames(string[] columns)
    {
        Guard.NotNull(columns);
        if (columns.Length == 0)
        {
            throw new ArgumentException("At least one constraint column is required.", nameof(columns));
        }

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var column in columns)
        {
            Guard.NotNullOrWhiteSpace(column);
            if (!names.Add(column))
            {
                throw new ArgumentException("Duplicate constraint columns are not supported.", nameof(columns));
            }
        }

        return columns.ToArray();
    }
}

internal sealed class TypedCreateTableQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T> : ICreateTableQueryBuilder<T>
{
    private readonly QueryBuilderContext _context;
    private readonly StringCreateTableQueryBuilder _builder;

    /// <summary>
    /// Initializes a CREATE TABLE builder from the mapped model schema.
    /// </summary>
    internal TypedCreateTableQueryBuilder(QueryBuilderContext context)
    {
        _context = context;
        _builder = new StringCreateTableQueryBuilder(context);
        ModelSchema<T>.Configure(_builder, context.Cache);
    }

    /// <inheritdoc />
    public ICreateTableQueryBuilder<T> IfNotExists()
    {
        _builder.IfNotExists();
        return this;
    }

    /// <inheritdoc />
    public ICreateTableQueryBuilder<T> Column<TValue>(Expression<Func<T, TValue>> property, ColumnType type,
        bool? nullable = null, int? length = null, int? precision = null, int? scale = null)
    {
        _builder.ConfigureColumn(ModelMetadata<T>.GetColumnName(property, _context.Cache), type, nullable, length, precision, scale);
        return this;
    }

    /// <inheritdoc />
    public ICreateTableQueryBuilder<T> PrimaryKey(params Expression<Func<T, object?>>[] properties)
    {
        _builder.PrimaryKey(Names(properties));
        return this;
    }

    /// <inheritdoc />
    public ICreateTableQueryBuilder<T> AutoIncrement<TValue>(Expression<Func<T, TValue>> property)
    {
        _builder.AutoIncrement(ModelMetadata<T>.GetColumnName(property, _context.Cache));
        return this;
    }

    /// <inheritdoc />
    public ICreateTableQueryBuilder<T> Unique(params Expression<Func<T, object?>>[] properties)
    {
        _builder.Unique(Names(properties));
        return this;
    }

    /// <inheritdoc />
    public ICreateTableQueryBuilder<T> Default<TValue>(Expression<Func<T, TValue>> property, TValue value)
    {
        _builder.Default(ModelMetadata<T>.GetColumnName(property, _context.Cache), value);
        return this;
    }

    /// <inheritdoc />
    public ICreateTableQueryBuilder<T> ForeignKey<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TReferenced>(
        Expression<Func<T, object?>>[] properties,
        params Expression<Func<TReferenced, object?>>[] referencedProperties)
    {
        Guard.NotNull(referencedProperties);
        _builder.ForeignKey(Names(properties), ModelMetadata<TReferenced>.GetTableName(_context.Cache),
            referencedProperties.Select(property => ModelMetadata<TReferenced>.GetColumnName(property, _context.Cache)).ToArray());
        return this;
    }

    /// <inheritdoc />
    public IBuiltQuery Build()
    {
        return _builder.Build();
    }

    /// <summary>
    /// Resolves mapped column names from property selectors.
    /// </summary>
    private string[] Names(Expression<Func<T, object?>>[] properties)
    {
        Guard.NotNull(properties);
        return properties.Select(property => ModelMetadata<T>.GetColumnName(property, _context.Cache)).ToArray();
    }
}
