// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Interfaces.Dialects.Syntax;

/// <summary>Defines dialect-specific constraint removal syntax.</summary>
public enum DropConstraintSyntax
{
    /// <summary>Use DROP CONSTRAINT for every constraint type.</summary>
    Standard,

    /// <summary>Use MySQL constraint removal syntax.</summary>
    MySql,

    /// <summary>Use MariaDB constraint removal syntax.</summary>
    MariaDb,
}
