// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.States.Schema;

using SqlQueryBuilderAot.Models.Schema;

/// <summary>Snapshots one operation against an existing table.</summary>
/// <param name="Table">The table name.</param>
/// <param name="Action">The schema operation.</param>
internal sealed record AlterTableQueryState(TableName Table, AlterTableAction Action);
