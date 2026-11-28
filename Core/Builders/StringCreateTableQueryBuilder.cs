// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Builders;

using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces;
using SqlQueryBuilderAot.Models;
using SqlQueryBuilderAot.Rendering;
using SqlQueryBuilderAot.States;
using SqlQueryBuilderAot.Utilities;

/// <summary>Gets or sets the StringCreateTableQueryBuilder value.</summary>
internal sealed class StringCreateTableQueryBuilder : ICreateTableQueryBuilder,
    ICreateTableColumnsQueryBuilder, ICreateTableReadyQueryBuilder
{
    /// <summary>Gets or sets the field value.</summary>
    private readonly QueryBuilderContext context;

    /// <summary>Gets or sets the field value.</summary>
    private readonly CreateTableQueryState state = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="StringCreateTableQueryBuilder"/> class.
    /// Initializes a name-based CREATE TABLE builder.
    /// </summary>
    /// <param name="context">The context value.</param>
    internal StringCreateTableQueryBuilder(QueryBuilderContext context)
    {
        this.context = context;
    }

    /// <inheritdoc />
    /// <param name="table">The table value.</param>
    /// <returns>The operation result.</returns>
    public ICreateTableColumnsQueryBuilder Table(string table)
    {
        Guard.NotNullOrWhiteSpace(table);
        this.state.Table = table;
        return this;
    }

    /// <inheritdoc />
    /// <returns>The operation result.</returns>
    public ICreateTableReadyQueryBuilder IfNotExists()
    {
        this.state.IfNotExists = true;
        return this;
    }

    /// <inheritdoc />
    /// <returns>The operation result.</returns>
    ICreateTableColumnsQueryBuilder ICreateTableColumnsQueryBuilder.IfNotExists()
    {
        this.IfNotExists();
        return this;
    }

    /// <inheritdoc />
    /// <param name="name">The name value.</param>
    /// <param name="type">The type value.</param>
    /// <param name="nullable">The nullable value.</param>
    /// <param name="length">The length value.</param>
    /// <param name="precision">The precision value.</param>
    /// <param name="scale">The scale value.</param>
    /// <returns>The operation result.</returns>
    public ICreateTableReadyQueryBuilder Column(
        string name,
        ColumnType type,
        bool nullable = true,
        int? length = null,
        int? precision = null,
        int? scale = null)
    {
        var column = new ColumnDefinition(name, type, nullable, length, precision, scale);
        ColumnDefinitionValidator.Validate(column);
        if (this.state.Columns.Any(existing => string.Equals(existing.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            throw new ArgumentException("Duplicate table columns are not supported.", nameof(name));
        }

        this.state.Columns.Add(column);
        return this;
    }

    /// <inheritdoc />
    /// <param name="columns">The columns value.</param>
    /// <returns>The operation result.</returns>
    public ICreateTableReadyQueryBuilder PrimaryKey(params string[] columns)
    {
        this.state.PrimaryKey = ValidateNames(columns);
        return this;
    }

    /// <inheritdoc />
    /// <param name="column">The column value.</param>
    /// <returns>The operation result.</returns>
    public ICreateTableReadyQueryBuilder AutoIncrement(string column)
    {
        Guard.NotNullOrWhiteSpace(column);
        if (this.state.GeneratedKey is not null && this.state.GeneratedKey != column)
        {
            throw new InvalidOperationException("Only one auto-increment column is supported.");
        }

        this.state.GeneratedKey = column;
        return this;
    }

    /// <inheritdoc />
    /// <param name="columns">The columns value.</param>
    /// <returns>The operation result.</returns>
    public ICreateTableReadyQueryBuilder Unique(params string[] columns)
    {
        this.state.UniqueConstraints.Add(ValidateNames(columns));
        return this;
    }

    /// <inheritdoc />
    /// <param name="column">The column value.</param>
    /// <param name="value">The value value.</param>
    /// <returns>The operation result.</returns>
    public ICreateTableReadyQueryBuilder Default(string column, object? value)
    {
        var index = this.state.ColumnIndex(column);
        var definition = this.state.Columns[index] with
        {
            HasDefault = true,
            DefaultValue = value is byte[] bytes ? bytes.ToArray() : value,
        };
        ColumnDefinitionValidator.ValidateDefault(definition, this.state.PrimaryKey.Contains(column));
        this.state.Columns[index] = definition;
        return this;
    }

    /// <inheritdoc />
    /// <param name="columns">The columns value.</param>
    /// <param name="referencedTable">The referenced table value.</param>
    /// <param name="referencedColumns">The referenced columns value.</param>
    /// <returns>The operation result.</returns>
    public ICreateTableReadyQueryBuilder ForeignKey(string[] columns, string referencedTable, params string[] referencedColumns)
    {
        Guard.NotNullOrWhiteSpace(referencedTable);
        var names = ValidateNames(columns);
        var references = ValidateNames(referencedColumns);
        if (names.Length != references.Length)
        {
            throw new ArgumentException("Foreign key and referenced column counts must match.", nameof(referencedColumns));
        }

        this.state.ForeignKeys.Add(new ForeignKeyDefinition(names, referencedTable, references));
        return this;
    }

    /// <inheritdoc />
    /// <returns>The operation result.</returns>
    public IBuiltQuery Build()
    {
        this.state.Validate();
        return this.context.BuildCreateTable(this.state);
    }

    /// <summary>
    /// Updates the type and options of an existing column.
    /// </summary>
    /// <param name="name">The name value.</param>
    /// <param name="type">The type value.</param>
    /// <param name="nullable">The nullable value.</param>
    /// <param name="length">The length value.</param>
    /// <param name="precision">The precision value.</param>
    /// <param name="scale">The scale value.</param>
    internal void ConfigureColumn(
        string name,
        ColumnType type,
        bool? nullable,
        int? length,
        int? precision,
        int? scale)
    {
        var index = this.state.ColumnIndex(name);
        var column = this.state.Columns[index] with
        {
            Type = type,
            Nullable = nullable ?? this.state.Columns[index].Nullable,
            Length = length,
            Precision = precision,
            Scale = scale,
        };
        ColumnDefinitionValidator.Validate(column);
        this.state.Columns[index] = column;
    }

    /// <summary>
    /// Validates a nonempty list of distinct constraint column names.
    /// </summary>
    /// <param name="columns">The columns value.</param>
    /// <returns>The operation result.</returns>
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
