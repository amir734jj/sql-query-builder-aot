// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Rendering.Schema;

using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Dialects;
using SqlQueryBuilderAot.Models.Predicates;

/// <summary>Renders literal column conditions for schema statements.</summary>
internal static class LiteralConditionRenderer
{
    /// <summary>Renders a column condition with literal values.</summary>
    /// <param name="condition">The column condition.</param>
    /// <param name="dialect">The SQL dialect.</param>
    /// <returns>The rendered condition.</returns>
    internal static string Render(WhereCondition condition, ISqlDialect dialect)
    {
        var sql = dialect.QuoteIdentifier(condition.Expression.Column!.Name) + " " + condition.Keyword;
        if (condition.Values.Length == 0)
        {
            return sql;
        }

        return condition.Operator switch
        {
            WhereOperator.In => sql + " (" + string.Join(", ", condition.Values.Select(dialect.FormatLiteral)) + ")",
            WhereOperator.Between => sql + " " + dialect.FormatLiteral(condition.Values[0]) + " AND " + dialect.FormatLiteral(condition.Values[1]),
            _ => sql + " " + dialect.FormatLiteral(condition.Values[0]),
        };
    }
}
