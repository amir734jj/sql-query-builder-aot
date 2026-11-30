// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Models.Schema;

using SqlQueryBuilderAot.Enums;

/// <summary>Gets or sets the ForeignKeyDefinition value.</summary>
/// <param name="Columns">The columns value.</param>
/// <param name="Table">The table value.</param>
/// <param name="ReferencedColumns">The referenced columns value.</param>
internal sealed record ForeignKeyDefinition(string[] Columns, TableName Table, string[] ReferencedColumns);
