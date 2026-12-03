// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Interfaces.Dialects;

using SqlQueryBuilderAot.Interfaces.Dialects.Syntax;

/// <summary>Describes portable implementation features supplied by a SQL dialect.</summary>
public interface IDialectCapabilities : ISqlDialect
{
    /// <summary>Gets a stable cache key, or null when SQL must not be cached.</summary>
    string? CacheKey => null;

    /// <summary>Gets the display name used in capability diagnostics.</summary>
    string DisplayName => "The SQL dialect";

    /// <summary>Gets the comparer used for identifier matching.</summary>
    IEqualityComparer<string?> IdentifierComparer => StringComparer.Ordinal;

    /// <summary>Gets the supported INSERT conflict syntax.</summary>
    InsertConflictSyntax InsertConflictSyntax => InsertConflictSyntax.None;

    /// <summary>Gets a value indicating whether inserted values use a VALUES(column) reference during upsert.</summary>
    bool UpsertUsesValuesReference => false;

    /// <summary>Gets a value indicating whether an excluded table name requires an INSERT target alias.</summary>
    bool RequiresUpsertTargetAlias => false;

    /// <summary>Gets a value indicating whether LIMIT is supported in IN and NOT IN subqueries.</summary>
    bool SupportsLimitedInSubquery => true;

    /// <summary>Gets a value indicating whether SELECT DISTINCT permits ordering by unselected columns.</summary>
    bool SupportsDistinctOrderByUnselectedColumns => true;

    /// <summary>Gets a value indicating whether common table expressions are supported.</summary>
    bool SupportsCommonTableExpressions => false;

    /// <summary>Gets a value indicating whether recursive common table expressions are supported.</summary>
    bool SupportsRecursiveCommonTableExpressions => false;

    /// <summary>Gets a value indicating whether UNION and UNION ALL are supported.</summary>
    bool SupportsUnion => false;

    /// <summary>Gets a value indicating whether foreign keys may reference schema-qualified tables.</summary>
    bool SupportsQualifiedForeignKeyReferences => true;

    /// <summary>Gets a value indicating whether ALTER TABLE is supported.</summary>
    bool SupportsAlterTable => false;

    /// <summary>Gets a value indicating whether partial type-only and nullability-only ALTER COLUMN operations are supported.</summary>
    bool SupportsPartialColumnChanges => true;

    /// <summary>Gets the complete column-change rendering syntax.</summary>
    AlterColumnSyntax AlterColumnSyntax => AlterColumnSyntax.Modify;

    /// <summary>Gets a value indicating whether ALTER TABLE can add non-null columns without a default.</summary>
    bool SupportsAddNotNullWithoutDefault => true;

    /// <summary>Gets a value indicating whether restricted ALTER TABLE operations apply.</summary>
    bool RequiresFullTableRebuildForAlterations => false;

    /// <summary>Gets a value indicating whether ALTER TABLE defaults omit parentheses.</summary>
    bool AlterDefaultOmitsParentheses => false;

    /// <summary>Gets the constraint removal syntax.</summary>
    DropConstraintSyntax DropConstraintSyntax => DropConstraintSyntax.Standard;

    /// <summary>Gets a value indicating whether CREATE TABLE is supported.</summary>
    bool SupportsCreateTable => true;

    /// <summary>Gets a value indicating whether unprefixed TEXT and BLOB key columns must be rejected.</summary>
    bool RejectsUnprefixedTextKeys => false;

    /// <summary>Gets a value indicating whether unique constraints count as keyed TEXT and BLOB columns.</summary>
    bool ValidatesUniqueTextKeys => true;

    /// <summary>Gets a value indicating whether CREATE INDEX is supported.</summary>
    bool SupportsCreateIndex => false;

    /// <summary>Gets a value indicating whether CREATE INDEX IF NOT EXISTS is supported.</summary>
    bool SupportsCreateIndexIfNotExists => true;

    /// <summary>Gets a value indicating whether partial indexes are supported.</summary>
    bool SupportsPartialIndexes => true;

    /// <summary>Gets a value indicating whether index names must carry the source schema rather than the table.</summary>
    bool QualifiesIndexNameWithSchema => false;

    /// <summary>Gets a value indicating whether DROP TABLE is supported.</summary>
    bool SupportsDropTable => false;

    /// <summary>Gets a value indicating whether DROP INDEX is supported.</summary>
    bool SupportsDropIndex => false;

    /// <summary>Gets a value indicating whether DROP INDEX requires an owning table.</summary>
    bool DropIndexRequiresTable => false;

    /// <summary>Gets a value indicating whether DROP INDEX IF EXISTS is supported.</summary>
    bool SupportsDropIndexIfNotExists => true;
}
