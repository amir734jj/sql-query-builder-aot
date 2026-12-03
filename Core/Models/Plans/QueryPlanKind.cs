// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Models.Plans;

/// <summary>Identifies the statement represented by a query plan.</summary>
public enum QueryPlanKind
{
    /// <summary>A SELECT statement.</summary>
    Select,

    /// <summary>An INSERT statement.</summary>
    Insert,

    /// <summary>An UPDATE statement.</summary>
    Update,

    /// <summary>A DELETE statement.</summary>
    Delete,

    /// <summary>A CREATE TABLE statement.</summary>
    CreateTable,

    /// <summary>A CREATE INDEX statement.</summary>
    CreateIndex,

    /// <summary>An ALTER TABLE statement.</summary>
    AlterTable,

    /// <summary>A DROP TABLE statement.</summary>
    DropTable,

    /// <summary>A DROP INDEX statement.</summary>
    DropIndex,
}
