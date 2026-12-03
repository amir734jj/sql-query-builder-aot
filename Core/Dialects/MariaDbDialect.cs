// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Dialects;

using System.Text;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Dialects;
using SqlQueryBuilderAot.Interfaces.Dialects.Json;
using SqlQueryBuilderAot.Interfaces.Dialects.Returning;
using SqlQueryBuilderAot.Interfaces.Dialects.Syntax;
using SqlQueryBuilderAot.Utilities.Schema;
using SqlQueryBuilderAot.Utilities.Validation;

/// <summary>SQL syntax for MariaDB 13.0 and later, including UPDATE RETURNING.</summary>
public sealed class MariaDbDialect : IJoinTypeDialect, IInsertReturningDialect, IUpdateReturningDialect, IDeleteReturningDialect, IJsonTextDialect, IJsonWriteDialect, IArithmeticProjectionDialect, IDialectCapabilities
{
    private static readonly MySqlDialect SharedSyntax = new();

    /// <inheritdoc />
    public string CacheKey => "mariadb";

    /// <inheritdoc />
    public string DisplayName => "MariaDB";

    /// <inheritdoc />
    public IEqualityComparer<string?> IdentifierComparer => StringComparer.OrdinalIgnoreCase;

    /// <inheritdoc />
    public InsertConflictSyntax InsertConflictSyntax => BuiltInDialectCapabilities.MariaDb.SupportsOnDuplicateKeyUpdate
        ? InsertConflictSyntax.OnDuplicateKey
        : InsertConflictSyntax.None;

    /// <inheritdoc />
    public bool UpsertUsesValuesReference => true;

    /// <inheritdoc />
    public bool SupportsLimitedInSubquery => BuiltInDialectCapabilities.MariaDb.SupportsLimitedInSubquery;

    /// <inheritdoc />
    public bool SupportsCommonTableExpressions => true;

    /// <inheritdoc />
    public bool SupportsRecursiveCommonTableExpressions => true;

    /// <inheritdoc />
    public bool SupportsUnion => true;

    /// <inheritdoc />
    public bool SupportsAlterTable => true;

    /// <inheritdoc />
    public bool SupportsPartialColumnChanges => BuiltInDialectCapabilities.MariaDb.SupportsPartialColumnChanges;

    /// <inheritdoc />
    public DropConstraintSyntax DropConstraintSyntax => DropConstraintSyntax.MariaDb;

    /// <inheritdoc />
    public bool RejectsUnprefixedTextKeys => BuiltInDialectCapabilities.MariaDb.RejectsUnprefixedTextKeys;

    /// <inheritdoc />
    public bool ValidatesUniqueTextKeys => BuiltInDialectCapabilities.MariaDb.ValidatesUniqueTextKeys;

    /// <inheritdoc />
    public bool SupportsCreateIndex => true;

    /// <inheritdoc />
    public bool SupportsPartialIndexes => BuiltInDialectCapabilities.MariaDb.SupportsPartialIndexes;

    /// <inheritdoc />
    public bool SupportsDropTable => true;

    /// <inheritdoc />
    public bool SupportsDropIndex => true;

    /// <inheritdoc />
    public bool DropIndexRequiresTable => BuiltInDialectCapabilities.MariaDb.DropIndexRequiresTable;

    /// <inheritdoc />
    public string AutoIncrementClause => SharedSyntax.AutoIncrementClause;

    /// <inheritdoc />
    public bool SupportsDateTimeOffsetArithmetic => BuiltInDialectCapabilities.MariaDb.SupportsDateTimeOffsetArithmetic;

    /// <inheritdoc />
    public bool SupportsCreateIndexIfNotExists => BuiltInDialectCapabilities.MariaDb.SupportsCreateIndexIfNotExists;

    /// <inheritdoc />
    public bool SupportsDropIndexIfNotExists => BuiltInDialectCapabilities.MariaDb.SupportsDropIndexIfNotExists;

    /// <inheritdoc />
    public bool RequiresFullTableRebuildForAlterations => BuiltInDialectCapabilities.MariaDb.RequiresFullTableRebuildForAlterations;

    /// <inheritdoc />
    public bool SupportsQualifiedForeignKeyReferences => BuiltInDialectCapabilities.MariaDb.SupportsQualifiedForeignKeyReferences;

    /// <inheritdoc />
    public bool SupportsAddNotNullWithoutDefault => BuiltInDialectCapabilities.MariaDb.SupportsAddNotNullWithoutDefault;

    /// <inheritdoc />
    public bool SupportsDistinctOrderByUnselectedColumns => BuiltInDialectCapabilities.MariaDb.SupportsDistinctOrderByUnselectedColumns;

    /// <inheritdoc />
    public bool AutoIncrementIncludesPrimaryKey => SharedSyntax.AutoIncrementIncludesPrimaryKey;

    /// <inheritdoc />
    public string QuoteIdentifier(string identifier)
    {
        return MySqlDialect.QuoteIdentifierCore(identifier, "MariaDB", BuiltInDialectCapabilities.MariaDb);
    }

    /// <inheritdoc />
    public string GetParameterName(int index)
    {
        return SharedSyntax.GetParameterName(index);
    }

    /// <inheritdoc />
    public bool SupportsJoin(JoinType joinType)
    {
        return joinType == JoinType.Full
            ? BuiltInDialectCapabilities.MariaDb.SupportsFullJoin
            : SharedSyntax.SupportsJoin(joinType);
    }

    /// <inheritdoc />
    public string GetColumnType(ColumnType type, int? length = null, int? precision = null, int? scale = null)
    {
        if (type == ColumnType.Guid)
        {
            ColumnDefinitionValidator.ValidateType(type, length, precision, scale);
            return "UUID";
        }

        return MySqlDialect.GetColumnTypeCore(type, length, precision, scale, "MariaDB", BuiltInDialectCapabilities.MariaDb);
    }

    /// <inheritdoc />
    public string FormatLiteral(object? value)
    {
        return MySqlDialect.FormatLiteralCore(value, "MariaDB");
    }

    /// <inheritdoc />
    public string GetArithmeticCastType(ColumnType type)
    {
        return SharedSyntax.GetArithmeticCastType(type);
    }

    /// <inheritdoc />
    public void AppendArithmeticFunction(StringBuilder sql, string function, IReadOnlyList<Action> appendArguments)
    {
        SharedSyntax.AppendArithmeticFunction(sql, function, appendArguments);
    }

    /// <inheritdoc />
    public string FormatJsonText(string columnExpression, string path)
    {
        return SharedSyntax.FormatJsonText(columnExpression, path);
    }

    /// <inheritdoc />
    public void AppendJsonValue(StringBuilder sql, Action appendParameter)
    {
        Guard.NotNull(sql);
        Guard.NotNull(appendParameter);
        sql.Append("JSON_EXTRACT(");
        appendParameter();
        sql.Append(", '$')");
    }

    /// <inheritdoc />
    public void AppendJsonSet(StringBuilder sql, string path, Action appendSource, Action appendValue)
    {
        SharedSyntax.AppendJsonSet(sql, path, appendSource, appendValue);
    }

    /// <inheritdoc />
    public bool SupportsArithmeticBinaryOperator(string operatorText)
    {
        return operatorText is "+" or "-" or "*" or "/" or "%" or "DIV";
    }

    /// <inheritdoc />
    public string GetArithmeticBinaryOperator(string operatorText)
    {
        return operatorText;
    }

    /// <inheritdoc />
    public bool SupportsArithmeticUnaryOperator(string operatorText)
    {
        return operatorText is "-";
    }
}
