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
    public InsertConflictSyntax InsertConflictSyntax => InsertConflictSyntax.OnDuplicateKey;

    /// <inheritdoc />
    public bool UpsertUsesValuesReference => true;

    /// <inheritdoc />
    public bool SupportsLimitedInSubquery => false;

    /// <inheritdoc />
    public bool SupportsCommonTableExpressions => true;

    /// <inheritdoc />
    public bool SupportsRecursiveCommonTableExpressions => true;

    /// <inheritdoc />
    public bool SupportsUnion => true;

    /// <inheritdoc />
    public bool SupportsAlterTable => true;

    /// <inheritdoc />
    public bool SupportsPartialColumnChanges => false;

    /// <inheritdoc />
    public DropConstraintSyntax DropConstraintSyntax => DropConstraintSyntax.MariaDb;

    /// <inheritdoc />
    public bool RejectsUnprefixedTextKeys => true;

    /// <inheritdoc />
    public bool ValidatesUniqueTextKeys => false;

    /// <inheritdoc />
    public bool SupportsCreateIndex => true;

    /// <inheritdoc />
    public bool SupportsPartialIndexes => false;

    /// <inheritdoc />
    public bool SupportsDropTable => true;

    /// <inheritdoc />
    public bool SupportsDropIndex => true;

    /// <inheritdoc />
    public bool DropIndexRequiresTable => true;

    /// <inheritdoc />
    public string AutoIncrementClause => SharedSyntax.AutoIncrementClause;

    /// <inheritdoc />
    public bool SupportsDateTimeOffsetArithmetic => false;

    /// <inheritdoc />
    public bool AutoIncrementIncludesPrimaryKey => SharedSyntax.AutoIncrementIncludesPrimaryKey;

    /// <inheritdoc />
    public string QuoteIdentifier(string identifier)
    {
        return MySqlDialect.QuoteIdentifierCore(identifier, "MariaDB");
    }

    /// <inheritdoc />
    public string GetParameterName(int index)
    {
        return SharedSyntax.GetParameterName(index);
    }

    /// <inheritdoc />
    public bool SupportsJoin(JoinType joinType)
    {
        return SharedSyntax.SupportsJoin(joinType);
    }

    /// <inheritdoc />
    public string GetColumnType(ColumnType type, int? length = null, int? precision = null, int? scale = null)
    {
        if (type == ColumnType.Guid)
        {
            ColumnDefinitionValidator.ValidateType(type, length, precision, scale);
            return "UUID";
        }

        return MySqlDialect.GetColumnTypeCore(type, length, precision, scale, "MariaDB", 38);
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
