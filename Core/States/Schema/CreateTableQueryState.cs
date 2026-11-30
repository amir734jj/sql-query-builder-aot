// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.States.Schema;

using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Models.Schema;
using SqlQueryBuilderAot.Utilities.Schema;
using SqlQueryBuilderAot.Utilities.Validation;

/// <summary>
/// Stores a table definition and validates it before SQL rendering.
/// </summary>
internal sealed class CreateTableQueryState
{
    /// <summary>
    /// Gets or sets the table name.
    /// </summary>
    internal TableName? Table { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether creation should be conditional on the table not existing.
    /// </summary>
    internal bool IfNotExists { get; set; }

    /// <summary>
    /// Gets the column definitions.
    /// </summary>
    internal List<ColumnDefinition> Columns { get; } = [];

    /// <summary>
    /// Gets or sets the primary-key column names.
    /// </summary>
    internal string[] PrimaryKey { get; set; } = [];

    /// <summary>
    /// Gets or sets the name of the auto-generated key column.
    /// </summary>
    internal string? GeneratedKey { get; set; }

    /// <summary>
    /// Gets the unique constraints.
    /// </summary>
    internal List<string[]> UniqueConstraints { get; } = [];

    /// <summary>
    /// Gets the foreign-key definitions.
    /// </summary>
    internal List<ForeignKeyDefinition> ForeignKeys { get; } = [];

    /// <summary>
    /// Returns the index of a named column or throws if it is absent.
    /// </summary>
    /// <param name="name">The name of the column to locate.</param>
    /// <returns>The zero-based column index.</returns>
    internal int ColumnIndex(string name)
    {
        Guard.NotNullOrWhiteSpace(name);
        var index = this.Columns.FindIndex(column => column.Name == name);
        return index >= 0 ? index : throw new ArgumentException($"Unknown column '{name}'.", nameof(name));
    }

    /// <summary>
    /// Validates the table definition and its constraints before rendering.
    /// </summary>
    internal void Validate()
    {
        if (this.Table is null || this.Columns.Count == 0)
        {
            throw new InvalidOperationException("CREATE TABLE requires a table and at least one column.");
        }

        foreach (var name in this.PrimaryKey.Concat(this.UniqueConstraints.SelectMany(columns => columns))
            .Concat(this.ForeignKeys.SelectMany(key => key.Columns)))
        {
            this.ColumnIndex(name);
        }

        if (this.GeneratedKey is not null)
        {
            var column = this.Columns[this.ColumnIndex(this.GeneratedKey)];
            if (this.PrimaryKey.Length != 1 || this.PrimaryKey[0] != this.GeneratedKey
                || column.Type is not (ColumnType.SmallInt or ColumnType.Integer or ColumnType.BigInt))
            {
                throw new InvalidOperationException("Auto-increment requires a single-column integer primary key.");
            }

            if (column.HasDefault)
            {
                throw new InvalidOperationException("An auto-increment column cannot also have a default.");
            }
        }

        foreach (var column in this.Columns)
        {
            if (column.HasDefault)
            {
                ColumnDefinitionValidator.ValidateDefault(column, this.PrimaryKey.Contains(column.Name));
            }
        }
    }
}
