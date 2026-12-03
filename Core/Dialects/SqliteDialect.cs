// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Dialects;

using System.Globalization;
using System.Text;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Dialects;
using SqlQueryBuilderAot.Interfaces.Dialects.Json;
using SqlQueryBuilderAot.Interfaces.Dialects.Returning;
using SqlQueryBuilderAot.Interfaces.Dialects.Syntax;
using SqlQueryBuilderAot.Rendering.Literals;
using SqlQueryBuilderAot.Utilities.Formatting;
using SqlQueryBuilderAot.Utilities.Json;
using SqlQueryBuilderAot.Utilities.Schema;
using SqlQueryBuilderAot.Utilities.Validation;

/// <summary>SQL syntax for SQLite 3.39 and later.</summary>
public sealed class SqliteDialect : IInsertReturningDialect, IUpdateReturningDialect, IDeleteReturningDialect, IJsonTextDialect, IJsonWriteDialect, IArithmeticProjectionDialect, IDialectCapabilities
{
    /// <inheritdoc />
    public string CacheKey => "sqlite";

    /// <inheritdoc />
    public IEqualityComparer<string?> IdentifierComparer => SqlIdentifier.SqliteComparer;

    /// <inheritdoc />
    public InsertConflictSyntax InsertConflictSyntax => BuiltInDialectCapabilities.Sqlite.SupportsOnConflict
        ? InsertConflictSyntax.OnConflict
        : InsertConflictSyntax.None;

    /// <inheritdoc />
    public bool RequiresUpsertTargetAlias => true;

    /// <inheritdoc />
    public bool SupportsQualifiedForeignKeyReferences => BuiltInDialectCapabilities.Sqlite.SupportsQualifiedForeignKeyReferences;

    /// <inheritdoc />
    public bool SupportsCommonTableExpressions => true;

    /// <inheritdoc />
    public bool SupportsRecursiveCommonTableExpressions => true;

    /// <inheritdoc />
    public bool SupportsUnion => true;

    /// <inheritdoc />
    public bool SupportsAlterTable => true;

    /// <inheritdoc />
    public bool RequiresFullTableRebuildForAlterations => BuiltInDialectCapabilities.Sqlite.RequiresFullTableRebuildForAlterations;

    /// <inheritdoc />
    public bool SupportsAddNotNullWithoutDefault => BuiltInDialectCapabilities.Sqlite.SupportsAddNotNullWithoutDefault;

    /// <inheritdoc />
    public bool AlterDefaultOmitsParentheses => true;

    /// <inheritdoc />
    public bool SupportsCreateIndex => true;

    /// <inheritdoc />
    public bool QualifiesIndexNameWithSchema => true;

    /// <inheritdoc />
    public bool SupportsDropTable => true;

    /// <inheritdoc />
    public bool SupportsDropIndex => true;

    /// <inheritdoc />
    public bool SupportsDateTimeOffsetArithmetic => BuiltInDialectCapabilities.Sqlite.SupportsDateTimeOffsetArithmetic;

    /// <inheritdoc />
    public bool SupportsCreateIndexIfNotExists => BuiltInDialectCapabilities.Sqlite.SupportsCreateIndexIfNotExists;

    /// <inheritdoc />
    public bool SupportsPartialIndexes => BuiltInDialectCapabilities.Sqlite.SupportsPartialIndexes;

    /// <inheritdoc />
    public bool SupportsDropIndexIfNotExists => BuiltInDialectCapabilities.Sqlite.SupportsDropIndexIfNotExists;

    /// <inheritdoc />
    public bool SupportsPartialColumnChanges => BuiltInDialectCapabilities.Sqlite.SupportsPartialColumnChanges;

    /// <inheritdoc />
    public bool RejectsUnprefixedTextKeys => BuiltInDialectCapabilities.Sqlite.RejectsUnprefixedTextKeys;

    /// <inheritdoc />
    public bool ValidatesUniqueTextKeys => BuiltInDialectCapabilities.Sqlite.ValidatesUniqueTextKeys;

    /// <inheritdoc />
    public bool DropIndexRequiresTable => BuiltInDialectCapabilities.Sqlite.DropIndexRequiresTable;

    /// <inheritdoc />
    public bool SupportsDistinctOrderByUnselectedColumns => BuiltInDialectCapabilities.Sqlite.SupportsDistinctOrderByUnselectedColumns;

    /// <inheritdoc />
    public bool SupportsLimitedInSubquery => BuiltInDialectCapabilities.Sqlite.SupportsLimitedInSubquery;

    /// <summary>Gets the AutoIncrementClause value.</summary>
    public string AutoIncrementClause => "PRIMARY KEY AUTOINCREMENT";

    /// <summary>Gets a value indicating whether gets or sets the AutoIncrementIncludesPrimaryKey value.</summary>
    public bool AutoIncrementIncludesPrimaryKey => true;

    /// <inheritdoc />
    public string QuoteIdentifier(string identifier)
    {
        return SqlIdentifier.Quote(identifier);
    }

    /// <inheritdoc />
    public string GetParameterName(int index)
    {
        Guard.NotNegative(index);
        return "@p" + index.ToString(CultureInfo.InvariantCulture);
    }

    /// <inheritdoc />
    public string GetColumnType(ColumnType type, int? length = null, int? precision = null, int? scale = null)
    {
        ColumnDefinitionValidator.ValidateType(type, length, precision, scale);
        var keyword = type switch
        {
            ColumnType.SmallInt or ColumnType.Integer or ColumnType.BigInt or ColumnType.Boolean => "INTEGER",
            ColumnType.Real or ColumnType.Double => "REAL",
            ColumnType.Decimal => "NUMERIC",
            ColumnType.Binary => "BLOB",
            ColumnType.Text or ColumnType.Guid or ColumnType.Date or ColumnType.Time
                or ColumnType.Timestamp or ColumnType.TimestampWithTimeZone or ColumnType.Interval => "TEXT",
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown column type."),
        };
        return SqlTypeName.WithPrecision(keyword, precision, scale);
    }

    /// <inheritdoc />
    public string FormatLiteral(object? value)
    {
        return SqlLiteral.Format(value);
    }

    /// <inheritdoc />
    public string GetArithmeticCastType(ColumnType type)
    {
        return this.GetColumnType(type);
    }

    /// <inheritdoc />
    public void AppendArithmeticFunction(StringBuilder sql, string function, IReadOnlyList<Action> appendArguments)
    {
        ArithmeticFunctionRenderer.Append(sql, function, appendArguments, ArithmeticFunctionFamily.Sqlite);
    }

    /// <inheritdoc />
    public string FormatJsonText(string columnExpression, string path)
    {
        Guard.NotNullOrWhiteSpace(columnExpression);
        JsonPath.Parse(path);
        var literal = SqlLiteral.Quote(path);
        return $"CASE json_type({columnExpression}, {literal}) WHEN 'true' THEN 'true' WHEN 'false' THEN 'false' "
            + $"ELSE CAST(json_extract({columnExpression}, {literal}) AS TEXT) END";
    }

    /// <inheritdoc />
    public void AppendJsonValue(StringBuilder sql, Action appendParameter)
    {
        Guard.NotNull(sql);
        Guard.NotNull(appendParameter);
        sql.Append("json(");
        appendParameter();
        sql.Append(')');
    }

    /// <inheritdoc />
    public void AppendJsonSet(StringBuilder sql, string path, Action appendSource, Action appendValue)
    {
        Guard.NotNull(sql);
        Guard.NotNull(appendSource);
        Guard.NotNull(appendValue);
        JsonPath.Parse(path);
        sql.Append("json_set(");
        appendSource();
        sql.Append(", ").Append(SqlLiteral.Quote(path)).Append(", ");
        appendValue();
        sql.Append(')');
    }

    /// <inheritdoc />
    public bool SupportsArithmeticBinaryOperator(string operatorText)
    {
        return operatorText is "+" or "-" or "*" or "/" or "%" or "DIV";
    }

    /// <inheritdoc />
    public bool SupportsArithmeticUnaryOperator(string operatorText)
    {
        return operatorText is "-";
    }
}
