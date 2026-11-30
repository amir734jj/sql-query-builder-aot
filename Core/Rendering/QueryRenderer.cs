// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Rendering;

using System.Text;
using SqlQueryBuilderAot.Dialects;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces;
using SqlQueryBuilderAot.Models;
using SqlQueryBuilderAot.States;
using SqlQueryBuilderAot.Utilities;

/// <summary>Gets or sets the QueryRenderer value.</summary>
internal static class QueryRenderer
{
    /// <summary>
    /// Renders a SELECT statement and collects its parameters.
    /// </summary>
    /// <returns>The operation result.</returns>
    /// <param name="query">The query value.</param>
    /// <param name="dialect">The dialect value.</param>
    internal static BuiltQuery Build(QueryState query, ISqlDialect dialect)
    {
        Guard.NotNull(dialect);
        var sql = new StringBuilder();
        var parameters = new List<QueryParameter>();
        AppendQuery(sql, parameters, query, dialect);
        return new BuiltQuery(sql.ToString(), parameters);
    }

    /// <summary>
    /// Appends a condition clause when it contains terms.
    /// </summary>
    /// <param name="sql">The sql value.</param>
    /// <param name="parameters">The parameters value.</param>
    /// <param name="query">The query value.</param>
    /// <param name="keyword">The keyword value.</param>
    /// <param name="terms">The terms value.</param>
    /// <param name="dialect">The dialect value.</param>
    internal static void AppendClause(
        StringBuilder sql,
        List<QueryParameter> parameters,
        QueryState query,
        string keyword,
        WhereTerm[] terms,
        ISqlDialect dialect)
    {
        if (terms.Length > 0)
        {
            sql.Append(keyword);
            AppendConditions(sql, parameters, query, terms, dialect);
        }
    }

    /// <summary>
    /// Appends a named parameter and records its value and SQL offset.
    /// </summary>
    /// <param name="sql">The sql value.</param>
    /// <param name="parameters">The parameters value.</param>
    /// <param name="value">The value value.</param>
    /// <param name="dialect">The dialect value.</param>
    internal static void AppendParameter(StringBuilder sql, List<QueryParameter> parameters, object? value, ISqlDialect dialect)
    {
        var name = dialect.GetParameterName(parameters.Count);
        parameters.Add(new QueryParameter(name, value ?? DBNull.Value, sql.Length));
        sql.Append(name);
    }

    /// <summary>
    /// Appends a SELECT statement and its clauses, sharing parameters with nested queries.
    /// </summary>
    /// <param name="sql">The sql value.</param>
    /// <param name="parameters">The parameters value.</param>
    /// <param name="query">The query value.</param>
    /// <param name="dialect">The dialect value.</param>
    private static void AppendQuery(StringBuilder sql, List<QueryParameter> parameters, QueryState query, ISqlDialect dialect)
    {
        sql.Append(query.Distinct ? "SELECT DISTINCT " : "SELECT ");
        if (query.Columns.Length == 0)
        {
            sql.Append('1');
        }
        else
        {
            for (var index = 0; index < query.Columns.Length; index++)
            {
                if (index > 0)
                {
                    sql.Append(", ");
                }

                var expression = query.Columns[index];
                if (expression.Subquery is { } subquery)
                {
                    sql.Append('(');
                    AppendQuery(sql, parameters, subquery, dialect);
                    sql.Append(')');
                }
                else if (expression.Arithmetic is { } arithmetic)
                {
                    AppendArithmetic(sql, parameters, query, arithmetic, dialect);
                }
                else
                {
                    sql.Append(FormatExpression(query, expression, dialect));
                }

                if (expression.Alias is not null)
                {
                    sql.Append(" AS ").Append(dialect.QuoteIdentifier(expression.Alias));
                }
            }
        }

        sql.Append(" FROM ");
        if (query.Source is { } source)
        {
            sql.Append('(');
            AppendQuery(sql, parameters, source, dialect);
            sql.Append(')');
        }
        else
        {
            sql.Append(query.Table.Quote(dialect));
        }

        if (query is { Qualify: true, Alias: not null })
        {
            sql.Append(" AS ").Append(dialect.QuoteIdentifier(query.Alias));
        }

        foreach (var join in query.Joins)
        {
            sql.Append(' ').Append(join.Keyword).Append(" JOIN ");
            if (join.Source is { } joinSource)
            {
                sql.Append('(');
                AppendQuery(sql, parameters, joinSource, dialect);
                sql.Append(')');
            }
            else
            {
                sql.Append(join.Table.Quote(dialect));
            }

            sql.Append(" AS ").Append(dialect.QuoteIdentifier(join.Alias));
            if (join.Left is not null && join.Right is not null)
            {
                sql.Append(" ON ").Append(FormatColumn(query, join.Left, dialect)).Append(" = ")
                    .Append(FormatColumn(query, join.Right, dialect));
            }
        }

        AppendClause(sql, parameters, query, " WHERE ", query.Conditions, dialect);
        if (query.GroupBy.Length > 0)
        {
            sql.Append(" GROUP BY ").AppendJoin(", ", query.GroupBy.Select(column => FormatColumn(query, column, dialect)));
        }

        AppendClause(sql, parameters, query, " HAVING ", query.Having, dialect);
        if (query.OrderBy.Length > 0)
        {
            sql.Append(" ORDER BY ");
            for (var index = 0; index < query.OrderBy.Length; index++)
            {
                if (index > 0)
                {
                    sql.Append(", ");
                }

                var order = query.OrderBy[index];
                var alias = QueryStateValidator.GetOrderByAlias(query, order.Expression, dialect);
                if (alias is not null)
                {
                    sql.Append(dialect.QuoteIdentifier(alias));
                }
                else if (order.Expression.Arithmetic is { } arithmetic)
                {
                    AppendArithmetic(sql, parameters, query, arithmetic, dialect);
                }
                else
                {
                    sql.Append(FormatExpression(query, order.Expression, dialect));
                }

                sql.Append(' ').Append(order.Direction);
            }
        }

        if (query.Limit is { } limit)
        {
            sql.Append(" LIMIT ");
            AppendParameter(sql, parameters, limit, dialect);
        }

        if (query.Offset is { } offset)
        {
            sql.Append(" OFFSET ");
            AppendParameter(sql, parameters, offset, dialect);
        }
    }

    /// <summary>
    /// Appends an arithmetic expression, parameterizing constant values.
    /// </summary>
    /// <param name="sql">The sql value.</param>
    /// <param name="parameters">The parameters value.</param>
    /// <param name="query">The query value.</param>
    /// <param name="expression">The expression value.</param>
    /// <param name="dialect">The dialect value.</param>
    private static void AppendArithmetic(
        StringBuilder sql,
        List<QueryParameter> parameters,
        QueryState query,
        ArithmeticExpression expression,
        ISqlDialect dialect)
    {
        switch (expression)
        {
            case ArithmeticColumn column:
                sql.Append(FormatColumn(query, column.Column, dialect));
                break;
            case ArithmeticValue value:
                AppendParameter(sql, parameters, value.Value, dialect);
                break;
            case ArithmeticBinary binary:
                sql.Append('(');
                AppendArithmetic(sql, parameters, query, binary.Left, dialect);
                sql.Append(' ').Append(binary.Operator).Append(' ');
                AppendArithmetic(sql, parameters, query, binary.Right, dialect);
                sql.Append(')');
                break;
            case ArithmeticUnary unary:
                sql.Append('(').Append(unary.Operator);
                AppendArithmetic(sql, parameters, query, unary.Operand, dialect);
                sql.Append(')');
                break;
            case ArithmeticCast cast:
                sql.Append("CAST(");
                AppendArithmetic(sql, parameters, query, cast.Operand, dialect);
                sql.Append(" AS ").Append(dialect is MySqlDialect or MariaDbDialect ? "SIGNED" : dialect.GetColumnType(cast.Type)).Append(')');
                break;
            case ArithmeticFunction function:
                AppendFunction(sql, parameters, query, function, dialect);
                break;
            case ArithmeticCoalesce coalesce:
                sql.Append("COALESCE(");
                AppendArithmetic(sql, parameters, query, coalesce.Left, dialect);
                sql.Append(", ");
                AppendArithmetic(sql, parameters, query, coalesce.Right, dialect);
                sql.Append(')');
                break;
            case ArithmeticConditional conditional:
                sql.Append("(CASE WHEN ");
                AppendArithmetic(sql, parameters, query, conditional.Test, dialect);
                sql.Append(" THEN ");
                AppendArithmetic(sql, parameters, query, conditional.IfTrue, dialect);
                sql.Append(" ELSE ");
                AppendArithmetic(sql, parameters, query, conditional.IfFalse, dialect);
                sql.Append(" END)");
                break;
            default:
                throw new InvalidOperationException("Unknown arithmetic expression.");
        }
    }

    private static void AppendFunction(
        StringBuilder sql, List<QueryParameter> parameters, QueryState query, ArithmeticFunction function, ISqlDialect dialect)
    {
        var args = function.Arguments;
        switch (function.Name)
        {
            case "ABS":
                sql.Append("ABS(");
                AppendArithmetic(sql, parameters, query, args[0], dialect);
                sql.Append(')');
                break;
            case "STR_UPPER":
            case "STR_LOWER":
            case "STR_TRIM":
            case "STR_LENGTH":
                sql.Append(function.Name switch
                {
                    "STR_UPPER" => "UPPER(",
                    "STR_LOWER" => "LOWER(",
                    "STR_TRIM" => "TRIM(",
                    _ => dialect is PostgreSqlDialect or MySqlDialect or MariaDbDialect ? "CHAR_LENGTH(" : "LENGTH(",
                });
                AppendArithmetic(sql, parameters, query, args[0], dialect);
                sql.Append(')');
                break;
            case "STR_CONCAT":
                if (dialect is MySqlDialect or MariaDbDialect)
                {
                    sql.Append("CONCAT(COALESCE(");
                    AppendArithmetic(sql, parameters, query, args[0], dialect);
                    sql.Append(", ''), COALESCE(");
                    AppendArithmetic(sql, parameters, query, args[1], dialect);
                    sql.Append(", ''))");
                }
                else
                {
                    sql.Append("(COALESCE(");
                    AppendArithmetic(sql, parameters, query, args[0], dialect);
                    sql.Append(", '') || COALESCE(");
                    AppendArithmetic(sql, parameters, query, args[1], dialect);
                    sql.Append(", ''))");
                }

                break;
            case "STR_SUBSTRING":
                if (dialect is PostgreSqlDialect)
                {
                    sql.Append("substring(");
                    AppendArithmetic(sql, parameters, query, args[0], dialect);
                    sql.Append(" from ");
                    AppendArithmetic(sql, parameters, query, args[1], dialect);
                    if (args.Length == 3)
                    {
                        sql.Append(" for ");
                        AppendArithmetic(sql, parameters, query, args[2], dialect);
                    }

                    sql.Append(')');
                }
                else
                {
                    sql.Append("substr(");
                    AppendArithmetic(sql, parameters, query, args[0], dialect);
                    sql.Append(", ");
                    AppendArithmetic(sql, parameters, query, args[1], dialect);
                    if (args.Length == 3)
                    {
                        sql.Append(", ");
                        AppendArithmetic(sql, parameters, query, args[2], dialect);
                    }

                    sql.Append(')');
                }

                break;
            case "STR_CONTAINS":
                if (dialect is PostgreSqlDialect)
                {
                    sql.Append("strpos(");
                    AppendArithmetic(sql, parameters, query, args[0], dialect);
                    sql.Append(", ");
                    AppendArithmetic(sql, parameters, query, args[1], dialect);
                }
                else if (dialect is MySqlDialect or MariaDbDialect)
                {
                    sql.Append("LOCATE(BINARY ");
                    AppendArithmetic(sql, parameters, query, args[1], dialect);
                    sql.Append(", BINARY ");
                    AppendArithmetic(sql, parameters, query, args[0], dialect);
                }
                else
                {
                    sql.Append("instr(");
                    AppendArithmetic(sql, parameters, query, args[0], dialect);
                    sql.Append(", ");
                    AppendArithmetic(sql, parameters, query, args[1], dialect);
                }

                sql.Append(") > 0");
                break;
            case "STR_STARTS_WITH":
            case "STR_ENDS_WITH":
                if (dialect is SqliteDialect)
                {
                    sql.Append("substr(");
                    AppendArithmetic(sql, parameters, query, args[0], dialect);
                    sql.Append(", ");
                    if (function.Name == "STR_STARTS_WITH")
                    {
                        sql.Append('1');
                    }
                    else
                    {
                        sql.Append("-length(");
                        AppendArithmetic(sql, parameters, query, args[1], dialect);
                        sql.Append(')');
                    }

                    sql.Append(", length(");
                    AppendArithmetic(sql, parameters, query, args[1], dialect);
                    sql.Append("))");
                }
                else
                {
                    if (dialect is MySqlDialect or MariaDbDialect)
                    {
                        sql.Append("BINARY ");
                    }

                    sql.Append(function.Name == "STR_STARTS_WITH" ? "left(" : "right(");
                    AppendArithmetic(sql, parameters, query, args[0], dialect);
                    sql.Append(", char_length(");
                    AppendArithmetic(sql, parameters, query, args[1], dialect);
                    sql.Append("))");
                }

                sql.Append(" = ");
                if (dialect is MySqlDialect or MariaDbDialect)
                {
                    sql.Append("BINARY ");
                }

                AppendArithmetic(sql, parameters, query, args[1], dialect);
                break;
            case "DATEPART_YEAR":
            case "DATEPART_MONTH":
            case "DATEPART_DAY":
            case "DATEPART_HOUR":
            case "DATEPART_MINUTE":
            case "DATEPART_SECOND":
                var part = function.Name["DATEPART_".Length..];
                if (dialect is SqliteDialect)
                {
                    var format = part switch
                    {
                        "YEAR" => "%Y",
                        "MONTH" => "%m",
                        "DAY" => "%d",
                        "HOUR" => "%H",
                        "MINUTE" => "%M",
                        _ => "%S",
                    };
                    sql.Append("CAST(strftime('").Append(format).Append("', ");
                    AppendArithmetic(sql, parameters, query, args[0], dialect);
                    sql.Append(") AS INTEGER)");
                }
                else if (dialect is PostgreSqlDialect)
                {
                    sql.Append("CAST(EXTRACT(").Append(part).Append(" FROM ");
                    AppendArithmetic(sql, parameters, query, args[0], dialect);
                    sql.Append(") AS INTEGER)");
                }
                else
                {
                    sql.Append(part).Append('(');
                    AppendArithmetic(sql, parameters, query, args[0], dialect);
                    sql.Append(')');
                }

                break;
            case "DATEADD_DAYS_DATETIME":
            case "DATEADD_DAYS_DATEONLY":
            case "DATEADD_MONTHS_DATETIME":
            case "DATEADD_MONTHS_DATEONLY":
            case "DATEADD_YEARS_DATETIME":
            case "DATEADD_YEARS_DATEONLY":
                AppendDateAdd(sql, parameters, query, function, dialect);
                break;
            default:
                throw new InvalidOperationException($"Unknown arithmetic function '{function.Name}'.");
        }
    }

    private static void AppendDateAdd(
        StringBuilder sql, List<QueryParameter> parameters, QueryState query, ArithmeticFunction function, ISqlDialect dialect)
    {
        var args = function.Arguments;
        var unit = function.Name.StartsWith("DATEADD_DAYS_", StringComparison.Ordinal)
            ? "DAY"
            : function.Name.StartsWith("DATEADD_MONTHS_", StringComparison.Ordinal) ? "MONTH" : "YEAR";
        var dateOnly = function.Name.EndsWith("_DATEONLY", StringComparison.Ordinal);
        if (dialect is SqliteDialect)
        {
            var dateFunction = dateOnly ? "date(" : "datetime(";
            if (unit == "DAY")
            {
                sql.Append(dateFunction);
                AppendArithmetic(sql, parameters, query, args[0], dialect);
                sql.Append(", printf('%+");
                sql.Append(dateOnly ? "d" : ".17g");
                sql.Append(" days', ");
                AppendArithmetic(sql, parameters, query, args[1], dialect);
                sql.Append("))");
                return;
            }

            var months = unit == "YEAR" ? 12 : 1;
            sql.Append("date(");
            AppendArithmetic(sql, parameters, query, args[0], dialect);
            sql.Append(", 'start of month', printf('%+d months', ");
            AppendArithmetic(sql, parameters, query, args[1], dialect);
            if (months == 12)
            {
                sql.Append(" * 12");
            }

            sql.Append("), printf('%+d days', min(CAST(strftime('%d', ");
            AppendArithmetic(sql, parameters, query, args[0], dialect);
            sql.Append(") AS INTEGER) - 1, CAST(strftime('%d', date(");
            AppendArithmetic(sql, parameters, query, args[0], dialect);
            sql.Append(", 'start of month', printf('%+d months', ");
            AppendArithmetic(sql, parameters, query, args[1], dialect);
            if (months == 12)
            {
                sql.Append(" * 12");
            }

            sql.Append("), '+1 month', '-1 day')) AS INTEGER) - 1)))");
            if (!dateOnly)
            {
                sql.Append(" || ' ' || time(");
                AppendArithmetic(sql, parameters, query, args[0], dialect);
                sql.Append(')');
            }

            return;
        }

        if (dialect is PostgreSqlDialect)
        {
            if (dateOnly)
            {
                sql.Append("CAST(");
            }

            AppendArithmetic(sql, parameters, query, args[0], dialect);
            if (unit == "DAY")
            {
                sql.Append(" + (");
                AppendArithmetic(sql, parameters, query, args[1], dialect);
                sql.Append(" * INTERVAL '1 day')");
            }
            else
            {
                sql.Append(" + (");
                AppendArithmetic(sql, parameters, query, args[1], dialect);
                sql.Append(" * INTERVAL '1 ").Append(unit == "YEAR" ? "year" : "month").Append("')");
            }

            if (dateOnly)
            {
                sql.Append(" AS DATE)");
            }

            return;
        }

        sql.Append("DATE_ADD(");
        AppendArithmetic(sql, parameters, query, args[0], dialect);
        sql.Append(", INTERVAL ");
        AppendArithmetic(sql, parameters, query, args[1], dialect);
        sql.Append(' ').Append(unit).Append(')');
    }

    /// <summary>
    /// Appends conditions, nested groups, and subqueries with their logical operators.
    /// </summary>
    /// <param name="sql">The sql value.</param>
    /// <param name="parameters">The parameters value.</param>
    /// <param name="query">The query value.</param>
    /// <param name="terms">The terms value.</param>
    /// <param name="dialect">The dialect value.</param>
    private static void AppendConditions(
        StringBuilder sql, List<QueryParameter> parameters, QueryState query, WhereTerm[] terms, ISqlDialect dialect)
    {
        for (var index = 0; index < terms.Length; index++)
        {
            var term = terms[index];
            if (index > 0)
            {
                sql.Append(term.IsOr ? " OR " : " AND ");
            }

            switch (term.Predicate)
            {
                case WherePredicateGroup group:
                    sql.Append('(');
                    AppendConditions(sql, parameters, query, group.Terms, dialect);
                    sql.Append(')');
                    break;
                case WhereExistsPredicate exists:
                    sql.Append(exists.Negated ? "NOT EXISTS (" : "EXISTS (");
                    AppendQuery(sql, parameters, exists.Query, dialect);
                    sql.Append(')');
                    break;
                case WhereColumnsPredicate columns:
                    sql.Append(FormatColumn(query, columns.Left, dialect)).Append(' ').Append(columns.Keyword)
                        .Append(' ').Append(FormatColumn(query, columns.Right, dialect));
                    break;
                case WhereSubqueryPredicate subquery:
                    sql.Append(FormatColumn(query, subquery.Column, dialect)).Append(' ').Append(subquery.Keyword).Append(" (");
                    AppendQuery(sql, parameters, subquery.Query, dialect);
                    sql.Append(')');
                    break;
                case WhereCondition condition:
                    AppendCondition(sql, parameters, query, condition, dialect);
                    break;
                default:
                    throw new InvalidOperationException("Unknown WHERE predicate.");
            }
        }
    }

    /// <summary>
    /// Appends a comparison and its parameterized values.
    /// </summary>
    /// <param name="sql">The sql value.</param>
    /// <param name="parameters">The parameters value.</param>
    /// <param name="query">The query value.</param>
    /// <param name="condition">The condition value.</param>
    /// <param name="dialect">The dialect value.</param>
    private static void AppendCondition(
        StringBuilder sql, List<QueryParameter> parameters, QueryState query, WhereCondition condition, ISqlDialect dialect)
    {
        if (condition.Expression.Arithmetic is { } arithmetic)
        {
            AppendArithmetic(sql, parameters, query, arithmetic, dialect);
        }
        else
        {
            sql.Append(FormatExpression(query, condition.Expression, dialect));
        }

        sql.Append(' ').Append(condition.Keyword);
        if (condition.Values.Length == 0)
        {
            return;
        }

        sql.Append(condition.Operator == WhereOperator.In ? " (" : " ");
        for (var index = 0; index < condition.Values.Length; index++)
        {
            if (index > 0)
            {
                sql.Append(condition.Operator == WhereOperator.Between ? " AND " : ", ");
            }

            AppendParameter(sql, parameters, condition.Values[index], dialect);
        }

        if (condition.Operator == WhereOperator.In)
        {
            sql.Append(')');
        }
    }

    /// <summary>
    /// Formats a column or aggregate expression for SQL.
    /// </summary>
    /// <param name="query">The query value.</param>
    /// <param name="expression">The expression value.</param>
    /// <param name="dialect">The dialect value.</param>
    /// <returns>The operation result.</returns>
    private static string FormatExpression(QueryState query, SqlExpression expression, ISqlDialect dialect)
    {
        var column = expression.Column is null ? "*" : FormatColumn(query, expression.Column, dialect);
        if (expression.JsonPath is { } path)
        {
            if (dialect is not IJsonTextDialect jsonDialect)
            {
                throw new NotSupportedException("The SQL dialect does not support JSON text extraction.");
            }

            return jsonDialect.FormatJsonText(column, path);
        }

        return expression.Aggregate is { } aggregate ? $"{AggregateExpression.Keyword(aggregate)}({column})" : column;
    }

    /// <summary>
    /// Quotes a column and qualifies it with an alias when required.
    /// </summary>
    /// <param name="query">The query value.</param>
    /// <param name="column">The column value.</param>
    /// <param name="dialect">The dialect value.</param>
    /// <returns>The operation result.</returns>
    private static string FormatColumn(QueryState query, ColumnReference column, ISqlDialect dialect)
    {
        var alias = column.Alias ?? (query.Qualify ? query.Alias : null);
        return alias is not null && (query.Qualify || alias != query.Alias)
            ? $"{dialect.QuoteIdentifier(alias)}.{dialect.QuoteIdentifier(column.Name)}"
            : dialect.QuoteIdentifier(column.Name);
    }
}
