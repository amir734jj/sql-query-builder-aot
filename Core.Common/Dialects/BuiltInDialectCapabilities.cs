// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Dialects;

/// <summary>Shares built-in dialect features between SQL generation and compiler diagnostics.</summary>
internal sealed class BuiltInDialectCapabilities
{
    private BuiltInDialectCapabilities()
    {
    }

    /// <summary>Gets the PostgreSQL capabilities.</summary>
    internal static BuiltInDialectCapabilities PostgreSql { get; } = new()
    {
        SupportsOnConflict = true,
        SupportsDistinctOrderByUnselectedColumns = false,
    };

    /// <summary>Gets the SQLite capabilities.</summary>
    internal static BuiltInDialectCapabilities Sqlite { get; } = new()
    {
        SupportsOnConflict = true,
        RequiresFullTableRebuildForAlterations = true,
        SupportsQualifiedForeignKeyReferences = false,
        SupportsAddNotNullWithoutDefault = false,
    };

    /// <summary>Gets the MySQL capabilities.</summary>
    internal static BuiltInDialectCapabilities MySql { get; } = new()
    {
        SupportsOnDuplicateKeyUpdate = true,
        SupportsCreateIndexIfNotExists = false,
        SupportsPartialIndexes = false,
        SupportsDropIndexIfNotExists = false,
        SupportsPartialColumnChanges = false,
        SupportsDateTimeOffsetArithmetic = false,
        RejectsUnprefixedTextKeys = true,
        DropIndexRequiresTable = true,
        SupportsDistinctOrderByUnselectedColumns = false,
        SupportsLimitedInSubquery = false,
        SupportsFullJoin = false,
        SupportsTimeZoneColumnTypes = false,
        RejectsNulIdentifiers = true,
        MaximumDecimalPrecision = 65,
        MaximumDecimalScale = 30,
        MaximumTextLength = 65535,
    };

    /// <summary>Gets the MariaDB capabilities.</summary>
    internal static BuiltInDialectCapabilities MariaDb { get; } = new()
    {
        SupportsOnDuplicateKeyUpdate = true,
        SupportsPartialIndexes = false,
        SupportsPartialColumnChanges = false,
        SupportsDateTimeOffsetArithmetic = false,
        RejectsUnprefixedTextKeys = true,
        ValidatesUniqueTextKeys = false,
        DropIndexRequiresTable = true,
        SupportsLimitedInSubquery = false,
        SupportsFullJoin = false,
        SupportsTimeZoneColumnTypes = false,
        RejectsNulIdentifiers = true,
        MaximumDecimalPrecision = 65,
        MaximumDecimalScale = 38,
        MaximumTextLength = 65535,
    };

    /// <summary>Gets a value indicating whether ON CONFLICT is supported.</summary>
    internal bool SupportsOnConflict { get; private set; }

    /// <summary>Gets a value indicating whether ON DUPLICATE KEY UPDATE is supported.</summary>
    internal bool SupportsOnDuplicateKeyUpdate { get; private set; }

    /// <summary>Gets a value indicating whether CREATE INDEX IF NOT EXISTS is supported.</summary>
    internal bool SupportsCreateIndexIfNotExists { get; private set; } = true;

    /// <summary>Gets a value indicating whether index predicates are supported.</summary>
    internal bool SupportsPartialIndexes { get; private set; } = true;

    /// <summary>Gets a value indicating whether DROP INDEX IF EXISTS is supported.</summary>
    internal bool SupportsDropIndexIfNotExists { get; private set; } = true;

    /// <summary>Gets a value indicating whether restricted alterations require rebuilding the table.</summary>
    internal bool RequiresFullTableRebuildForAlterations { get; private set; }

    /// <summary>Gets a value indicating whether type-only and nullability-only changes are supported.</summary>
    internal bool SupportsPartialColumnChanges { get; private set; } = true;

    /// <summary>Gets a value indicating whether date operations preserve UTC semantics.</summary>
    internal bool SupportsDateTimeOffsetArithmetic { get; private set; } = true;

    /// <summary>Gets a value indicating whether foreign keys can reference another schema.</summary>
    internal bool SupportsQualifiedForeignKeyReferences { get; private set; } = true;

    /// <summary>Gets a value indicating whether a non-null column can be added without a default.</summary>
    internal bool SupportsAddNotNullWithoutDefault { get; private set; } = true;

    /// <summary>Gets a value indicating whether TEXT and BLOB keys require unsupported prefixes.</summary>
    internal bool RejectsUnprefixedTextKeys { get; private set; }

    /// <summary>Gets a value indicating whether unique constraints require text-key validation.</summary>
    internal bool ValidatesUniqueTextKeys { get; private set; } = true;

    /// <summary>Gets a value indicating whether DROP INDEX requires the owning table.</summary>
    internal bool DropIndexRequiresTable { get; private set; }

    /// <summary>Gets a value indicating whether DISTINCT can order by unselected columns.</summary>
    internal bool SupportsDistinctOrderByUnselectedColumns { get; private set; } = true;

    /// <summary>Gets a value indicating whether IN subqueries can contain LIMIT.</summary>
    internal bool SupportsLimitedInSubquery { get; private set; } = true;

    /// <summary>Gets a value indicating whether FULL JOIN is supported.</summary>
    internal bool SupportsFullJoin { get; private set; } = true;

    /// <summary>Gets a value indicating whether timezone-aware timestamps and intervals are supported.</summary>
    internal bool SupportsTimeZoneColumnTypes { get; private set; } = true;

    /// <summary>Gets a value indicating whether NUL characters are rejected in identifiers.</summary>
    internal bool RejectsNulIdentifiers { get; private set; }

    /// <summary>Gets the maximum supported decimal precision.</summary>
    internal int MaximumDecimalPrecision { get; private set; } = 1000;

    /// <summary>Gets the maximum supported decimal scale.</summary>
    internal int MaximumDecimalScale { get; private set; } = 1000;

    /// <summary>Gets the maximum supported VARCHAR length.</summary>
    internal int MaximumTextLength { get; private set; } = int.MaxValue;
}
