// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Dialects;

using System.Text;

/// <summary>Identifies SQL-family-specific arithmetic function rendering.</summary>
internal enum ArithmeticFunctionFamily
{
    /// <summary>SQLite function syntax.</summary>
    Sqlite,

    /// <summary>PostgreSQL function syntax.</summary>
    PostgreSql,

    /// <summary>MySQL-family function syntax.</summary>
    MySql,
}

/// <summary>Renders portable arithmetic functions for SQL dialect families.</summary>
internal static class ArithmeticFunctionRenderer
{
    /// <summary>Appends one portable arithmetic function.</summary>
    /// <param name="sql">The SQL destination.</param>
    /// <param name="function">The portable function name.</param>
    /// <param name="appendArguments">Callbacks that append ordered arguments.</param>
    /// <param name="family">The SQL dialect family.</param>
    internal static void Append(
        StringBuilder sql,
        string function,
        IReadOnlyList<Action> appendArguments,
        ArithmeticFunctionFamily family)
    {
        switch (function)
        {
            case "ABS":
                sql.Append("ABS(");
                appendArguments[0]();
                sql.Append(')');
                break;
            case "STR_UPPER":
            case "STR_LOWER":
            case "STR_TRIM":
                sql.Append(function switch
                {
                    "STR_UPPER" => "UPPER(",
                    "STR_LOWER" => "LOWER(",
                    _ => "TRIM(",
                });
                appendArguments[0]();
                sql.Append(')');
                break;
            case "STR_LENGTH":
                AppendStringLength(sql, appendArguments, family);
                break;
            case "STR_CONCAT":
                AppendConcat(sql, appendArguments, family == ArithmeticFunctionFamily.MySql);
                break;
            case "STR_SUBSTRING":
                AppendSubstring(sql, appendArguments, family == ArithmeticFunctionFamily.PostgreSql);
                break;
            case "STR_CONTAINS":
                AppendContains(sql, appendArguments, family);
                break;
            case "STR_STARTS_WITH":
            case "STR_ENDS_WITH":
                AppendStartsOrEndsWith(sql, appendArguments, function == "STR_STARTS_WITH", family);
                break;
            case "DATEPART_YEAR":
            case "DATEPART_MONTH":
            case "DATEPART_DAY":
            case "DATEPART_HOUR":
            case "DATEPART_MINUTE":
            case "DATEPART_SECOND":
                AppendDatePart(sql, appendArguments, function["DATEPART_".Length..], family);
                break;
            case "DATE_OFFSET_UTC":
            case "DATE_OFFSET_RESULT":
                sql.Append('(');
                appendArguments[0]();
                if (family == ArithmeticFunctionFamily.PostgreSql)
                {
                    sql.Append(" AT TIME ZONE 'UTC'");
                }
                else if (function == "DATE_OFFSET_RESULT")
                {
                    sql.Append(" || '+00:00'");
                }

                sql.Append(')');
                break;
            case "DATEADD_DAYS_DATETIME":
            case "DATEADD_DAYS_DATEONLY":
            case "DATEADD_MONTHS_DATETIME":
            case "DATEADD_MONTHS_DATEONLY":
            case "DATEADD_YEARS_DATETIME":
            case "DATEADD_YEARS_DATEONLY":
                sql.Append('(');
                AppendDateAdd(sql, appendArguments, function, family);
                sql.Append(')');
                break;
            default:
                throw new InvalidOperationException($"Unknown arithmetic function '{function}'.");
        }
    }

    private static void AppendConcat(StringBuilder sql, IReadOnlyList<Action> appendArguments, bool functionSyntax)
    {
        sql.Append(functionSyntax ? "CONCAT(" : "(");
        for (var index = 0; index < appendArguments.Count; index++)
        {
            if (index > 0)
            {
                sql.Append(functionSyntax ? ", " : " || ");
            }

            sql.Append("COALESCE(");
            appendArguments[index]();
            sql.Append(", '')");
        }

        sql.Append(')');
    }

    private static void AppendSubstring(
        StringBuilder sql, IReadOnlyList<Action> appendArguments, bool postgreSqlSyntax)
    {
        if (postgreSqlSyntax)
        {
            sql.Append("substring(");
            appendArguments[0]();
            sql.Append(" from ");
            appendArguments[1]();
            if (appendArguments.Count == 3)
            {
                sql.Append(" for ");
                appendArguments[2]();
            }

            sql.Append(')');
            return;
        }

        sql.Append("substr(");
        appendArguments[0]();
        sql.Append(", ");
        appendArguments[1]();
        if (appendArguments.Count == 3)
        {
            sql.Append(", ");
            appendArguments[2]();
        }

        sql.Append(')');
    }

    private static void AppendContains(
        StringBuilder sql, IReadOnlyList<Action> appendArguments, ArithmeticFunctionFamily family)
    {
        if (family == ArithmeticFunctionFamily.PostgreSql)
        {
            sql.Append("strpos(");
            appendArguments[0]();
            sql.Append(", ");
            appendArguments[1]();
        }
        else if (family == ArithmeticFunctionFamily.MySql)
        {
            sql.Append("LOCATE(BINARY ");
            appendArguments[1]();
            sql.Append(", BINARY ");
            appendArguments[0]();
        }
        else
        {
            sql.Append("instr(");
            appendArguments[0]();
            sql.Append(", ");
            appendArguments[1]();
        }

        sql.Append(") > 0");
    }

    private static void AppendStringLength(
        StringBuilder sql, IReadOnlyList<Action> appendArguments, ArithmeticFunctionFamily family)
    {
        switch (family)
        {
            case ArithmeticFunctionFamily.Sqlite:
                sql.Append(
                    "(WITH RECURSIVE chars(source, position, units) AS (SELECT ");
                appendArguments[0]();
                sql.Append(
                    ", 1, 0 UNION ALL SELECT source, position + 1, units + CASE WHEN unicode(substr(source, position, 1)) > 65535 THEN 2 ELSE 1 END FROM chars WHERE position <= length(source)) SELECT units FROM chars WHERE position > length(source))");
                break;
            case ArithmeticFunctionFamily.PostgreSql:
                sql.Append(
                    "(SELECT length(utf16_value) + length(regexp_replace(utf16_value, '[^")
                    .Append("\U00010000")
                    .Append('-')
                    .Append("\U0010FFFF")
                    .Append("]', '', 'g')) FROM (SELECT ");
                appendArguments[0]();
                sql.Append(" AS utf16_value) AS utf16)");
                break;
            default:
                sql.Append("(LENGTH(CONVERT(");
                appendArguments[0]();
                sql.Append(" USING utf16le)) / 2)");
                break;
        }
    }

    private static void AppendStartsOrEndsWith(
        StringBuilder sql,
        IReadOnlyList<Action> appendArguments,
        bool startsWith,
        ArithmeticFunctionFamily family)
    {
        if (family == ArithmeticFunctionFamily.Sqlite)
        {
            sql.Append("substr(");
            appendArguments[0]();
            sql.Append(", ");
            if (startsWith)
            {
                sql.Append('1');
            }
            else
            {
                sql.Append("-length(");
                appendArguments[1]();
                sql.Append(')');
            }

            sql.Append(", length(");
            appendArguments[1]();
            sql.Append("))");
        }
        else
        {
            if (family == ArithmeticFunctionFamily.MySql)
            {
                sql.Append("BINARY ");
            }

            sql.Append(startsWith ? "left(" : "right(");
            appendArguments[0]();
            sql.Append(", char_length(");
            appendArguments[1]();
            sql.Append("))");
        }

        sql.Append(" = ");
        if (family == ArithmeticFunctionFamily.MySql)
        {
            sql.Append("BINARY ");
        }

        appendArguments[1]();
    }

    private static void AppendDatePart(
        StringBuilder sql,
        IReadOnlyList<Action> appendArguments,
        string part,
        ArithmeticFunctionFamily family)
    {
        if (family == ArithmeticFunctionFamily.Sqlite)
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
            appendArguments[0]();
            sql.Append(") AS INTEGER)");
        }
        else if (family == ArithmeticFunctionFamily.PostgreSql)
        {
            sql.Append("CAST(");
            if (part == "SECOND")
            {
                sql.Append("FLOOR(");
            }

            sql.Append("EXTRACT(").Append(part).Append(" FROM ");
            appendArguments[0]();
            sql.Append(')');
            if (part == "SECOND")
            {
                sql.Append(')');
            }

            sql.Append(" AS INTEGER)");
        }
        else
        {
            sql.Append(part).Append('(');
            appendArguments[0]();
            sql.Append(')');
        }
    }

    private static void AppendDateAdd(
        StringBuilder sql,
        IReadOnlyList<Action> appendArguments,
        string function,
        ArithmeticFunctionFamily family)
    {
        var unit = function.StartsWith("DATEADD_DAYS_", StringComparison.Ordinal)
            ? "DAY"
            : function.StartsWith("DATEADD_MONTHS_", StringComparison.Ordinal) ? "MONTH" : "YEAR";
        var dateOnly = function.EndsWith("_DATEONLY", StringComparison.Ordinal);
        if (family == ArithmeticFunctionFamily.Sqlite)
        {
            AppendSqliteDateAdd(sql, appendArguments, unit, dateOnly);
        }
        else if (family == ArithmeticFunctionFamily.PostgreSql)
        {
            AppendPostgreSqlDateAdd(sql, appendArguments, unit, dateOnly);
        }
        else
        {
            sql.Append("DATE_ADD(");
            appendArguments[0]();
            sql.Append(", INTERVAL ");
            appendArguments[1]();
            sql.Append(' ').Append(unit).Append(')');
        }
    }

    private static void AppendSqliteDateAdd(
        StringBuilder sql, IReadOnlyList<Action> appendArguments, string unit, bool dateOnly)
    {
        if (unit == "DAY")
        {
            sql.Append(dateOnly ? "date(" : "datetime(");
            appendArguments[0]();
            sql.Append(", printf('%+");
            sql.Append(dateOnly ? "d" : ".17g");
            sql.Append(" days', ");
            appendArguments[1]();
            sql.Append("))");
            return;
        }

        var months = unit == "YEAR" ? 12 : 1;
        sql.Append("date(");
        appendArguments[0]();
        sql.Append(", 'start of month', printf('%+d months', ");
        appendArguments[1]();
        if (months == 12)
        {
            sql.Append(" * 12");
        }

        sql.Append("), printf('%+d days', min(CAST(strftime('%d', ");
        appendArguments[0]();
        sql.Append(") AS INTEGER) - 1, CAST(strftime('%d', date(");
        appendArguments[0]();
        sql.Append(", 'start of month', printf('%+d months', ");
        appendArguments[1]();
        if (months == 12)
        {
            sql.Append(" * 12");
        }

        sql.Append("), '+1 month', '-1 day')) AS INTEGER) - 1)))");
        if (!dateOnly)
        {
            sql.Append(" || ' ' || time(");
            appendArguments[0]();
            sql.Append(')');
        }
    }

    private static void AppendPostgreSqlDateAdd(
        StringBuilder sql, IReadOnlyList<Action> appendArguments, string unit, bool dateOnly)
    {
        if (dateOnly)
        {
            sql.Append("CAST(");
        }

        appendArguments[0]();
        sql.Append(" + (");
        appendArguments[1]();
        sql.Append(unit == "DAY" ? " * INTERVAL '1 day')" : " * INTERVAL '1 ");
        if (unit != "DAY")
        {
            sql.Append(unit == "YEAR" ? "year')" : "month')");
        }

        if (dateOnly)
        {
            sql.Append(" AS DATE)");
        }
    }
}
