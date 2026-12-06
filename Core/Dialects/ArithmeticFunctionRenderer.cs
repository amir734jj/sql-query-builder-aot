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
    private static readonly int[] DotNetWhitespace =
    [
        9, // U+0009 CHARACTER TABULATION
        10, // U+000A LINE FEED
        11, // U+000B LINE TABULATION
        12, // U+000C FORM FEED
        13, // U+000D CARRIAGE RETURN
        32, // U+0020 SPACE
        133, // U+0085 NEXT LINE
        160, // U+00A0 NO-BREAK SPACE
        5760, // U+1680 OGHAM SPACE MARK
        8192, // U+2000 EN QUAD
        8193, // U+2001 EM QUAD
        8194, // U+2002 EN SPACE
        8195, // U+2003 EM SPACE
        8196, // U+2004 THREE-PER-EM SPACE
        8197, // U+2005 FOUR-PER-EM SPACE
        8198, // U+2006 SIX-PER-EM SPACE
        8199, // U+2007 FIGURE SPACE
        8200, // U+2008 PUNCTUATION SPACE
        8201, // U+2009 THIN SPACE
        8202, // U+200A HAIR SPACE
        8232, // U+2028 LINE SEPARATOR
        8233, // U+2029 PARAGRAPH SEPARATOR
        8239, // U+202F NARROW NO-BREAK SPACE
        8287, // U+205F MEDIUM MATHEMATICAL SPACE
        12288, // U+3000 IDEOGRAPHIC SPACE
    ];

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
            case "NUM_DECIMAL":
                if (family == ArithmeticFunctionFamily.Sqlite)
                {
                    sql.Append("CAST(");
                    appendArguments[0]();
                    sql.Append(" AS NUMERIC)");
                }
                else
                {
                    appendArguments[0]();
                }

                break;
            case "NULL_HAS_VALUE":
                sql.Append('(');
                appendArguments[0]();
                sql.Append(" IS NOT NULL)");
                break;
            case "NULL_SAFE_EQUAL":
                sql.Append('(');
                appendArguments[0]();
                sql.Append(family switch
                {
                    ArithmeticFunctionFamily.PostgreSql => " IS NOT DISTINCT FROM ",
                    ArithmeticFunctionFamily.MySql => " <=> ",
                    _ => " IS ",
                });
                appendArguments[1]();
                sql.Append(')');
                break;
            case "BOOL_NOT":
                sql.Append("(NOT (");
                appendArguments[0]();
                sql.Append("))");
                break;
            case "STR_REPLACE":
                sql.Append("REPLACE(");
                appendArguments[0]();
                sql.Append(", ");
                appendArguments[1]();
                sql.Append(", ");
                appendArguments[2]();
                sql.Append(')');
                break;
            case "NUM_MIN":
            case "NUM_MAX":
                AppendMinMax(sql, function == "NUM_MIN", appendArguments, family);
                break;
            case "NUM_ABS":
                AppendFunction(sql, "ABS", appendArguments);
                break;
            case "NUM_SQRT":
                AppendFunction(sql, "SQRT", appendArguments);
                break;
            case "NUM_POW":
                AppendFunction(sql, family == ArithmeticFunctionFamily.Sqlite ? "pow" : "POWER", appendArguments);
                break;
            case "NUM_SIGN":
                AppendFunction(sql, "SIGN", appendArguments);
                break;
            case "NUM_EXP":
                AppendFunction(sql, "EXP", appendArguments);
                break;
            case "NUM_LOG":
                if (appendArguments.Count == 1)
                {
                    AppendFunction(sql, "LN", appendArguments);
                }
                else
                {
                    sql.Append("LOG(");
                    appendArguments[1]();
                    sql.Append(", ");
                    appendArguments[0]();
                    sql.Append(')');
                }

                break;
            case "NUM_LOG10":
                AppendFunction(sql, family == ArithmeticFunctionFamily.PostgreSql ? "LOG" : "LOG10", appendArguments);
                break;
            case "NUM_SIN":
                AppendFunction(sql, "SIN", appendArguments);
                break;
            case "NUM_COS":
                AppendFunction(sql, "COS", appendArguments);
                break;
            case "NUM_TAN":
                AppendFunction(sql, "TAN", appendArguments);
                break;
            case "NUM_ASIN":
                AppendFunction(sql, "ASIN", appendArguments);
                break;
            case "NUM_ACOS":
                AppendFunction(sql, "ACOS", appendArguments);
                break;
            case "NUM_ATAN":
                AppendFunction(sql, "ATAN", appendArguments);
                break;
            case "NUM_ATAN2":
                AppendFunction(sql, "ATAN2", appendArguments);
                break;
            case "STR_IS_NULL_OR_EMPTY":
                sql.Append("(COALESCE(")
                    .Append(family == ArithmeticFunctionFamily.Sqlite ? "length(" : "char_length(");
                appendArguments[0]();
                sql.Append("), 0) = 0)");
                break;
            case "STR_IS_NULL_OR_WHITESPACE":
                AppendIsNullOrWhitespace(sql, appendArguments, family);
                break;
            case "BIT_AND_32":
            case "BIT_AND_64":
            case "BIT_OR_32":
            case "BIT_OR_64":
            case "BIT_XOR_32":
            case "BIT_XOR_64":
            case "BIT_NOT_32":
            case "BIT_NOT_64":
                AppendBitwise(sql, function, appendArguments, family);
                break;
            case "NUM_FLOOR":
            case "NUM_CEILING":
            case "NUM_TRUNCATE":
                AppendIntegralFunction(sql, function, appendArguments[0], family);
                break;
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
            case "STR_CONTAINS_ORDINAL_IGNORE_CASE":
                AppendContains(
                    sql, appendArguments, family, function.EndsWith("_ORDINAL_IGNORE_CASE", StringComparison.Ordinal));
                break;
            case "STR_STARTS_WITH":
            case "STR_ENDS_WITH":
            case "STR_STARTS_WITH_ORDINAL_IGNORE_CASE":
            case "STR_ENDS_WITH_ORDINAL_IGNORE_CASE":
                AppendStartsOrEndsWith(
                    sql,
                    appendArguments,
                    function.StartsWith("STR_STARTS_WITH", StringComparison.Ordinal),
                    family,
                    function.EndsWith("_ORDINAL_IGNORE_CASE", StringComparison.Ordinal));
                break;
            case "STR_LIKE":
                appendArguments[0]();
                sql.Append(" LIKE ");
                appendArguments[1]();
                if (appendArguments.Count == 3)
                {
                    sql.Append(" ESCAPE ");
                    appendArguments[2]();
                }

                break;
            case "STR_EQUALS":
            case "STR_EQUALS_ORDINAL_IGNORE_CASE":
            case "STR_EQUALS_NULL_SAFE":
            case "STR_EQUALS_NULL_SAFE_ORDINAL_IGNORE_CASE":
                AppendStringEquals(
                    sql,
                    appendArguments,
                    family,
                    function.Contains("IGNORE_CASE", StringComparison.Ordinal),
                    function.StartsWith("STR_EQUALS_NULL_SAFE", StringComparison.Ordinal));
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
            case "DATEADD_HOURS_DATETIME":
            case "DATEADD_MINUTES_DATETIME":
            case "DATEADD_SECONDS_DATETIME":
                sql.Append('(');
                AppendDateAdd(sql, appendArguments, function, family);
                sql.Append(')');
                break;
            default:
                throw new InvalidOperationException($"Unknown arithmetic function '{function}'.");
        }
    }

    private static void AppendFunction(StringBuilder sql, string name, IReadOnlyList<Action> appendArguments)
    {
        sql.Append(name).Append('(');
        for (var index = 0; index < appendArguments.Count; index++)
        {
            if (index > 0)
            {
                sql.Append(", ");
            }

            appendArguments[index]();
        }

        sql.Append(')');
    }

    private static void AppendStringEquals(
        StringBuilder sql,
        IReadOnlyList<Action> appendArguments,
        ArithmeticFunctionFamily family,
        bool ignoreCase,
        bool nullSafe)
    {
        sql.Append('(');
        AppendStringEqualityOperand(sql, appendArguments[0], family, ignoreCase);
        sql.Append(nullSafe
            ? family switch
            {
                ArithmeticFunctionFamily.PostgreSql => " IS NOT DISTINCT FROM ",
                ArithmeticFunctionFamily.MySql => " <=> ",
                _ => " IS ",
            }
            : " = ");
        AppendStringEqualityOperand(sql, appendArguments[1], family, ignoreCase);
        sql.Append(')');
    }

    private static void AppendStringEqualityOperand(
        StringBuilder sql, Action appendArgument, ArithmeticFunctionFamily family, bool ignoreCase)
    {
        if (family == ArithmeticFunctionFamily.MySql)
        {
            sql.Append("BINARY ");
        }

        if (ignoreCase)
        {
            sql.Append("UPPER(");
        }

        appendArgument();
        if (ignoreCase)
        {
            sql.Append(')');
        }

        if (family == ArithmeticFunctionFamily.PostgreSql)
        {
            sql.Append(" COLLATE \"C\"");
        }
        else if (family == ArithmeticFunctionFamily.Sqlite)
        {
            sql.Append(" COLLATE BINARY");
        }
    }

    private static void AppendBitwise(
        StringBuilder sql, string function, IReadOnlyList<Action> arguments, ArithmeticFunctionFamily family)
    {
        var operation = function.Substring(4, function.Length - 7);
        var mysql = family == ArithmeticFunctionFamily.MySql;
        var signed32 = mysql && function.EndsWith("_32", StringComparison.Ordinal);
        if (mysql)
        {
            sql.Append(signed32 ? "(CAST(((" : "CAST(");
        }

        void AppendBinary(string op)
        {
            sql.Append('(');
            arguments[0]();
            sql.Append(' ').Append(op).Append(' ');
            arguments[1]();
            sql.Append(')');
        }

        if (operation == "NOT")
        {
            sql.Append("(~");
            arguments[0]();
            sql.Append(')');
        }
        else if (operation == "XOR" && family == ArithmeticFunctionFamily.Sqlite)
        {
            sql.Append('(');
            AppendBinary("|");
            sql.Append(" - ");
            AppendBinary("&");
            sql.Append(')');
        }
        else
        {
            AppendBinary(operation switch
            {
                "AND" => "&",
                "OR" => "|",
                _ => mysql ? "^" : "#",
            });
        }

        if (mysql)
        {
            sql.Append(signed32 ? " & 4294967295) ^ 2147483648) AS SIGNED) - 2147483648)" : " AS SIGNED)");
        }
    }

    private static void AppendIntegralFunction(
        StringBuilder sql, string function, Action argument, ArithmeticFunctionFamily family)
    {
        if (family != ArithmeticFunctionFamily.Sqlite)
        {
            sql.Append(function switch
            {
                "NUM_FLOOR" => "FLOOR(",
                "NUM_CEILING" => "CEILING(",
                _ => family == ArithmeticFunctionFamily.MySql ? "TRUNCATE(" : "TRUNC(",
            });
            argument();
            sql.Append(function == "NUM_TRUNCATE" && family == ArithmeticFunctionFamily.MySql ? ", 0)" : ")");
            return;
        }

        void AppendValue()
        {
            sql.Append("(1.0 * ");
            argument();
            sql.Append(')');
        }

        void AppendCast()
        {
            sql.Append("CAST(");
            AppendValue();
            sql.Append(" AS INTEGER)");
        }

        sql.Append("(CASE WHEN ");
        AppendValue();
        sql.Append(" >= 9223372036854775807 OR ");
        AppendValue();
        sql.Append(" <= -9223372036854775808 THEN ");
        AppendValue();
        sql.Append(" ELSE ");
        AppendCast();
        if (function != "NUM_TRUNCATE")
        {
            sql.Append(function == "NUM_FLOOR" ? " - CASE WHEN " : " + CASE WHEN ");
            AppendValue();
            sql.Append(function == "NUM_FLOOR" ? " < " : " > ");
            AppendCast();
            sql.Append(" THEN 1 ELSE 0 END");
        }

        sql.Append(" END)");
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
        StringBuilder sql, IReadOnlyList<Action> appendArguments, ArithmeticFunctionFamily family, bool ignoreCase)
    {
        if (family == ArithmeticFunctionFamily.PostgreSql)
        {
            sql.Append("strpos(");
            AppendStringSearchOperand(sql, appendArguments[0], family, ignoreCase);
            sql.Append(", ");
            AppendStringSearchOperand(sql, appendArguments[1], family, ignoreCase);
        }
        else if (family == ArithmeticFunctionFamily.MySql)
        {
            sql.Append("LOCATE(");
            AppendStringSearchOperand(sql, appendArguments[1], family, ignoreCase);
            sql.Append(", ");
            AppendStringSearchOperand(sql, appendArguments[0], family, ignoreCase);
        }
        else
        {
            sql.Append("instr(");
            AppendStringSearchOperand(sql, appendArguments[0], family, ignoreCase);
            sql.Append(", ");
            AppendStringSearchOperand(sql, appendArguments[1], family, ignoreCase);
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
        ArithmeticFunctionFamily family,
        bool ignoreCase)
    {
        if (family == ArithmeticFunctionFamily.Sqlite)
        {
            sql.Append("substr(");
            AppendStringSearchOperand(sql, appendArguments[0], family, ignoreCase, forceBinary: false);
            sql.Append(", ");
            if (startsWith)
            {
                sql.Append('1');
            }
            else
            {
                sql.Append("-length(");
                AppendStringSearchOperand(sql, appendArguments[1], family, ignoreCase, forceBinary: false);
                sql.Append(')');
            }

            sql.Append(", length(");
            AppendStringSearchOperand(sql, appendArguments[1], family, ignoreCase, forceBinary: false);
            sql.Append("))");
        }
        else
        {
            if (family == ArithmeticFunctionFamily.MySql)
            {
                sql.Append("BINARY ");
            }

            sql.Append(startsWith ? "left(" : "right(");
            AppendStringSearchOperand(sql, appendArguments[0], family, ignoreCase, forceBinary: false);
            sql.Append(", char_length(");
            AppendStringSearchOperand(sql, appendArguments[1], family, ignoreCase, forceBinary: false);
            sql.Append("))");
        }

        sql.Append(" = ");
        AppendStringSearchOperand(sql, appendArguments[1], family, ignoreCase);
    }

    private static void AppendStringSearchOperand(
        StringBuilder sql,
        Action appendArgument,
        ArithmeticFunctionFamily family,
        bool ignoreCase,
        bool forceBinary = true)
    {
        if (forceBinary && family == ArithmeticFunctionFamily.MySql)
        {
            sql.Append("BINARY ");
        }

        if (ignoreCase)
        {
            sql.Append("UPPER(");
        }

        appendArgument();
        if (ignoreCase)
        {
            sql.Append(')');
            if (family == ArithmeticFunctionFamily.PostgreSql)
            {
                sql.Append(" COLLATE \"C\"");
            }
            else if (family == ArithmeticFunctionFamily.Sqlite)
            {
                sql.Append(" COLLATE BINARY");
            }
        }
    }

    private static void AppendMinMax(
        StringBuilder sql, bool minimum, IReadOnlyList<Action> appendArguments, ArithmeticFunctionFamily family)
    {
        if (family == ArithmeticFunctionFamily.PostgreSql)
        {
            sql.Append("(CASE WHEN ");
            appendArguments[0]();
            sql.Append(" IS NULL OR ");
            appendArguments[1]();
            sql.Append(" IS NULL THEN NULL ELSE ");
            sql.Append(minimum ? "LEAST(" : "GREATEST(");
            appendArguments[0]();
            sql.Append(", ");
            appendArguments[1]();
            sql.Append(") END)");
            return;
        }

        sql.Append(family == ArithmeticFunctionFamily.Sqlite
            ? minimum ? "min(" : "max("
            : minimum ? "LEAST(" : "GREATEST(");
        appendArguments[0]();
        sql.Append(", ");
        appendArguments[1]();
        sql.Append(')');
    }

    private static void AppendIsNullOrWhitespace(
        StringBuilder sql, IReadOnlyList<Action> appendArguments, ArithmeticFunctionFamily family)
    {
        sql.Append("(COALESCE(");
        foreach (var _ in DotNetWhitespace)
        {
            sql.Append("REPLACE(");
        }

        appendArguments[0]();
        foreach (var codePoint in DotNetWhitespace)
        {
            sql.Append(", ");
            if (family == ArithmeticFunctionFamily.PostgreSql)
            {
                sql.Append("chr(").Append(codePoint);
            }
            else if (family == ArithmeticFunctionFamily.MySql)
            {
                sql.Append("CHAR(").Append(codePoint).Append(" USING utf8mb4");
            }
            else
            {
                sql.Append("char(").Append(codePoint);
            }

            sql.Append("), '')");
        }

        sql.Append(", '') = '')");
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
        var unit = function.Split('_')[1] switch
        {
            "DAYS" => "DAY",
            "MONTHS" => "MONTH",
            "YEARS" => "YEAR",
            "HOURS" => "HOUR",
            "MINUTES" => "MINUTE",
            _ => "SECOND",
        };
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
            if (unit is "HOUR" or "MINUTE" or "SECOND")
            {
                sql.Append(unit == "HOUR" ? " * 3600000000" : unit == "MINUTE" ? " * 60000000" : " * 1000000");
                sql.Append(" MICROSECOND)");
            }
            else
            {
                sql.Append(' ').Append(unit).Append(')');
            }
        }
    }

    private static void AppendSqliteDateAdd(
        StringBuilder sql, IReadOnlyList<Action> appendArguments, string unit, bool dateOnly)
    {
        if (unit is "DAY" or "HOUR" or "MINUTE" or "SECOND")
        {
            sql.Append(dateOnly ? "date(" : "datetime(");
            appendArguments[0]();
            sql.Append(", printf('%+");
            sql.Append(dateOnly ? "d" : ".17g");
            sql.Append(' ').Append(unit.ToLowerInvariant()).Append("s', ");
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
        sql.Append(" * INTERVAL '1 ").Append(unit.ToLowerInvariant()).Append("')");

        if (dateOnly)
        {
            sql.Append(" AS DATE)");
        }
    }
}
