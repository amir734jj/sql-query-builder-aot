// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Rendering.Queries;

using System.Text;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Dialects;
using SqlQueryBuilderAot.Interfaces.Dialects.Json;
using SqlQueryBuilderAot.Models.Expressions;
using SqlQueryBuilderAot.Models.Output;
using SqlQueryBuilderAot.Models.Predicates;
using SqlQueryBuilderAot.Models.Schema;
using SqlQueryBuilderAot.States.Queries;
using SqlQueryBuilderAot.Utilities.Expressions;
using SqlQueryBuilderAot.Utilities.Json;
using SqlQueryBuilderAot.Utilities.Queries;
using SqlQueryBuilderAot.Utilities.Validation;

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
        var ctes = query.Ctes ?? [];
        if (ctes.Length > 0)
        {
            sql.Append(ctes.Any(cte => cte.Recursive) ? "WITH RECURSIVE " : "WITH ");
            for (var index = 0; index < ctes.Length; index++)
            {
                if (index > 0)
                {
                    sql.Append(", ");
                }

                var cte = ctes[index];
                sql.Append(dialect.QuoteIdentifier(cte.Name)).Append(" AS (");
                AppendQuery(sql, parameters, cte.Query, dialect);
                sql.Append(')');
            }

            sql.Append(' ');
        }

        AppendSelectBody(sql, parameters, query, dialect);
        foreach (var union in query.Unions ?? [])
        {
            sql.Append(union.All ? " UNION ALL " : " UNION ");
            if (union.Query.OrderBy.Length > 0
                || union.Query.Limit is not null
                || union.Query.Offset is not null
                || union.Query.Unions is { Length: > 0 })
            {
                sql.Append("SELECT * FROM (");
                AppendQuery(sql, parameters, union.Query, dialect);
                sql.Append(") AS ").Append(dialect.QuoteIdentifier("__union"));
            }
            else
            {
                AppendSelectBody(sql, parameters, union.Query, dialect);
            }
        }

        AppendOrderAndLimit(sql, parameters, query, dialect);
    }

    private static void AppendSelectBody(StringBuilder sql, List<QueryParameter> parameters, QueryState query, ISqlDialect dialect)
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
                if (expression.IsWildcard)
                {
                    if (expression.Column?.Alias is { } wildcardAlias)
                    {
                        sql.Append(dialect.QuoteIdentifier(wildcardAlias)).Append('.');
                    }

                    sql.Append('*');
                }
                else if (expression.RawSql is { } rawSql)
                {
                    RawSqlFragment.Append(sql, rawSql, index =>
                        AppendParameter(sql, parameters, rawSql.Values[index], dialect));
                }
                else if (expression.Subquery is { } subquery)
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
            if (join.On is { } on)
            {
                AppendClause(sql, parameters, query, " ON ", [new WhereTerm(false, on)], dialect);
            }
            else if (join.Left is not null && join.Right is not null)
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
    }

    private static void AppendOrderAndLimit(StringBuilder sql, List<QueryParameter> parameters, QueryState query, ISqlDialect dialect)
    {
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
                var alias = query.Unions is { Length: > 0 }
                    ? QueryStateValidator.GetUnionOrderByAlias(query, order.Expression, dialect)
                    : QueryStateValidator.GetOrderByAlias(query, order.Expression, dialect);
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
                if (binary.Operator is "+" or "-" or "*" or "/" or "%" or "DIV"
                    && (dialect is not IArithmeticProjectionDialect arithmeticDialect
                        || !arithmeticDialect.SupportsArithmeticBinaryOperator(binary.Operator)))
                {
                    throw new NotSupportedException(
                        $"The SQL dialect does not support the {binary.Operator} arithmetic projection operator.");
                }

                sql.Append('(');
                AppendArithmetic(sql, parameters, query, binary.Left, dialect);
                var renderedOperator = dialect is IArithmeticProjectionDialect projectionDialect
                    ? projectionDialect.GetArithmeticBinaryOperator(binary.Operator)
                    : binary.Operator;
                sql.Append(' ').Append(renderedOperator).Append(' ');
                AppendArithmetic(sql, parameters, query, binary.Right, dialect);
                sql.Append(')');
                break;
            case ArithmeticUnary unary:
                if (dialect is not IArithmeticProjectionDialect arithmeticUnaryDialect
                    || !arithmeticUnaryDialect.SupportsArithmeticUnaryOperator(unary.Operator))
                {
                    throw new NotSupportedException(
                        $"The SQL dialect does not support the {unary.Operator} arithmetic projection operator.");
                }

                sql.Append('(').Append(unary.Operator);
                AppendArithmetic(sql, parameters, query, unary.Operand, dialect);
                sql.Append(')');
                break;
            case ArithmeticCast cast:
                sql.Append("CAST(");
                AppendArithmetic(sql, parameters, query, cast.Operand, dialect);
                if (dialect is not IArithmeticProjectionDialect castDialect)
                {
                    throw new NotSupportedException("Arithmetic casts are not supported by the selected dialect.");
                }

                sql.Append(" AS ").Append(castDialect.GetArithmeticCastType(cast.Type)).Append(')');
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
        if (dialect is not IArithmeticProjectionDialect arithmeticDialect)
        {
            throw new NotSupportedException("Arithmetic functions are not supported by the selected dialect.");
        }

        var appendArguments = function.Arguments
            .Select(argument => (Action)(() => AppendArithmetic(sql, parameters, query, argument, dialect)))
            .ToArray();
        arithmeticDialect.AppendArithmeticFunction(sql, function.Name, appendArguments);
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
                case WhereBooleanPredicate boolean:
                    sql.Append(boolean.Value ? "1 = 1" : "1 = 0");
                    break;
                case WhereNegatedPredicate negated:
                    sql.Append("NOT (");
                    AppendConditions(sql, parameters, query, [new WhereTerm(false, negated.Predicate)], dialect);
                    sql.Append(')');
                    break;
                case WhereExpressionComparison comparison:
                    sql.Append('(');
                    AppendComparisonOperand(sql, parameters, query, comparison.Left, dialect);
                    sql.Append(' ').Append(comparison.Keyword).Append(' ');
                    AppendComparisonOperand(sql, parameters, query, comparison.Right, dialect);
                    sql.Append(')');
                    break;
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
                case WhereRawPredicate raw:
                    sql.Append('(');
                    RawSqlFragment.Append(sql, raw.Fragment, index =>
                        AppendParameter(sql, parameters, raw.Fragment.Values[index], dialect));
                    sql.Append(')');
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
            if (arithmetic is ArithmeticFunction { IsBoolean: true }
                && condition is { Operator: WhereOperator.Equal, Values: [true] })
            {
                AppendArithmetic(sql, parameters, query, arithmetic, dialect);
                return;
            }

            AppendComparisonOperand(sql, parameters, query, arithmetic, dialect);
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

            var numericDecimal = condition.Expression.Arithmetic is not null && condition.Values[index] is decimal
                && dialect is SqlQueryBuilderAot.Dialects.SqliteDialect;
            if (numericDecimal)
            {
                sql.Append("CAST(");
            }

            AppendParameter(sql, parameters, condition.Values[index], dialect);
            if (numericDecimal)
            {
                sql.Append(" AS NUMERIC)");
            }
        }

        if (condition.Operator == WhereOperator.In)
        {
            sql.Append(')');
        }
    }

    /// <summary>Appends a scalar operand, grouping functions that render as boolean comparisons.</summary>
    /// <param name="sql">The SQL destination.</param>
    /// <param name="parameters">The collected parameters.</param>
    /// <param name="query">The query being rendered.</param>
    /// <param name="expression">The scalar operand.</param>
    /// <param name="dialect">The SQL dialect.</param>
    private static void AppendComparisonOperand(
        StringBuilder sql, List<QueryParameter> parameters, QueryState query, ArithmeticExpression expression, ISqlDialect dialect)
    {
        var booleanFunction = expression is ArithmeticFunction { IsBoolean: true };
        if (booleanFunction)
        {
            sql.Append('(');
        }

        AppendArithmetic(sql, parameters, query, expression, dialect);
        if (booleanFunction)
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

        return expression.Aggregate is { } aggregate
            ? AggregateExpression.Format(aggregate, column)
            : column;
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
