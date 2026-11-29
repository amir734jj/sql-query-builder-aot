// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Enums;

/// <summary>Identifies a table constraint for dialect-specific removal.</summary>
public enum TableConstraintType
{
    /// <summary>A primary key.</summary>
    PrimaryKey,

    /// <summary>A unique key or index.</summary>
    Unique,

    /// <summary>A foreign key.</summary>
    ForeignKey,

    /// <summary>A check constraint.</summary>
    Check,
}
