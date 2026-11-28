using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Models;
using SqlQueryBuilderAot.Utilities;

namespace SqlQueryBuilderAot.States;

internal sealed class CreateTableQueryState
{
    internal string? Table { get; set; }
    internal bool IfNotExists { get; set; }
    internal List<ColumnDefinition> Columns { get; } = [];
    internal string[] PrimaryKey { get; set; } = [];
    internal string? GeneratedKey { get; set; }
    internal List<string[]> UniqueConstraints { get; } = [];
    internal List<ForeignKeyDefinition> ForeignKeys { get; } = [];

    /// <summary>
    /// Returns the index of a named column or throws if it is absent.
    /// </summary>
    internal int ColumnIndex(string name)
    {
        Guard.NotNullOrWhiteSpace(name);
        var index = Columns.FindIndex(column => column.Name == name);
        return index >= 0 ? index : throw new ArgumentException($"Unknown column '{name}'.", nameof(name));
    }

    /// <summary>
    /// Validates the table definition and its constraints before rendering.
    /// </summary>
    internal void Validate()
    {
        if (Table is null || Columns.Count == 0)
        {
            throw new InvalidOperationException("CREATE TABLE requires a table and at least one column.");
        }

        foreach (var name in PrimaryKey.Concat(UniqueConstraints.SelectMany(columns => columns))
            .Concat(ForeignKeys.SelectMany(key => key.Columns)))
        {
            ColumnIndex(name);
        }

        if (GeneratedKey is not null)
        {
            var column = Columns[ColumnIndex(GeneratedKey)];
            if (PrimaryKey.Length != 1 || PrimaryKey[0] != GeneratedKey
                || column.Type is not (ColumnType.SmallInt or ColumnType.Integer or ColumnType.BigInt))
            {
                throw new InvalidOperationException("Auto-increment requires a single-column integer primary key.");
            }

            if (column.HasDefault)
            {
                throw new InvalidOperationException("An auto-increment column cannot also have a default.");
            }
        }

        foreach (var column in Columns)
        {
            if (column.HasDefault)
            {
                ColumnDefinitionValidator.ValidateDefault(column, PrimaryKey.Contains(column.Name));
            }
        }
    }
}
