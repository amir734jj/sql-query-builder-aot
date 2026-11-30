// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Interfaces.Dialects.Syntax;

/// <summary>Defines conflict-rendering syntax for a dialect.</summary>
public enum InsertConflictSyntax
{
    /// <summary>The dialect does not support conflict clauses.</summary>
    None,

    /// <summary>Render ON CONFLICT clauses.</summary>
    OnConflict,

    /// <summary>Render ON DUPLICATE KEY UPDATE clauses.</summary>
    OnDuplicateKey,
}
