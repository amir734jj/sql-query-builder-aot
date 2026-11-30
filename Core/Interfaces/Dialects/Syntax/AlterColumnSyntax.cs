// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Interfaces.Dialects.Syntax;

/// <summary>Defines ALTER TABLE column-change syntax.</summary>
public enum AlterColumnSyntax
{
    /// <summary>Use a complete MODIFY COLUMN definition.</summary>
    Modify,

    /// <summary>Use separate PostgreSQL ALTER COLUMN actions.</summary>
    PostgreSql,
}
