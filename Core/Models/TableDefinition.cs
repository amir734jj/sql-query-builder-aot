using SqlQueryBuilderAot.Enums;

namespace SqlQueryBuilderAot.Models;

internal sealed record ColumnDefinition(
    string Name, ColumnType Type, bool Nullable, int? Length, int? Precision, int? Scale,
    bool HasDefault = false, object? DefaultValue = null);

internal sealed record ForeignKeyDefinition(string[] Columns, string Table, string[] ReferencedColumns);

internal sealed record InferredTableSchema(string Table, ColumnDefinition[] Columns, string[] PrimaryKey, string? GeneratedKey);
