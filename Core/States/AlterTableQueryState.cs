// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.States;

using SqlQueryBuilderAot.Models;

/// <summary>Snapshots one operation against an existing table.</summary>
/// <param name="Table">The table name.</param>
/// <param name="Action">The schema operation.</param>
internal sealed record AlterTableQueryState(TableName Table, AlterTableAction Action);
