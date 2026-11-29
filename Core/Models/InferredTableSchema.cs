// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Models;

using SqlQueryBuilderAot.Enums;

/// <summary>Gets or sets the InferredTableSchema value.</summary>
/// <param name="Table">The table value.</param>
/// <param name="Columns">The columns value.</param>
/// <param name="PrimaryKey">The primary key value.</param>
/// <param name="GeneratedKey">The generated key value.</param>
internal sealed record InferredTableSchema(TableName Table, ColumnDefinition[] Columns, string[] PrimaryKey, string? GeneratedKey);
