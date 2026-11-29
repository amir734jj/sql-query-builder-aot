// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Dialects;

using System.Text;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces;
using SqlQueryBuilderAot.Utilities;

/// <summary>SQL syntax for MariaDB 13.0 and later, including UPDATE RETURNING.</summary>
public sealed class MariaDbDialect : IJoinTypeDialect, IInsertReturningDialect, IUpdateReturningDialect, IDeleteReturningDialect, IJsonTextDialect, IJsonWriteDialect
{
    private static readonly MySqlDialect SharedSyntax = new();

    /// <inheritdoc />
    public string AutoIncrementClause => SharedSyntax.AutoIncrementClause;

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
}
