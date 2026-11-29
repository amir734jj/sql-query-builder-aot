// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Utilities;

using SqlQueryBuilderAot.Dialects;
using SqlQueryBuilderAot.Interfaces;
using SqlQueryBuilderAot.Models;
using SqlQueryBuilderAot.States;

/// <summary>Gets or sets the QueryStateValidator value.</summary>
internal static class QueryStateValidator
{
    /// <summary>
    /// Checks whether conditions contain a correlated subquery.
    /// </summary>
    /// <returns>The operation result.</returns>
    /// <param name="terms">The terms value.</param>
    internal static bool HasCorrelation(IReadOnlyList<WhereTerm> terms)
    {
        return terms.Any(term => term.Predicate switch
        {
            WhereExistsPredicate exists => exists.Correlated,
            WhereSubqueryPredicate subquery => subquery.Correlated,
            WherePredicateGroup group => HasCorrelation(group.Terms),
            _ => false,
        });
    }

    /// <summary>
    /// Validates projections, grouping, and HAVING rules for a SELECT.
    /// </summary>
    /// <param name="query">The query value.</param>
    /// <param name="forExists">The for exists value.</param>
    /// <param name="dialect">The SQL dialect.</param>
    internal static void Validate(QueryState query, bool forExists, ISqlDialect dialect)
    {
        if (query.Offset is not null && query.Limit is null)
        {
            throw new InvalidOperationException("OFFSET requires LIMIT.");
        }

        if (query.Columns.Length == 0 && !forExists)
        {
            throw new InvalidOperationException("At least one column must be specified.");
        }

        if (query.Columns.Length == 0 && query.Having.Length > 0)
        {
            throw new InvalidOperationException("An EXISTS query with HAVING requires an aggregate projection.");
        }

        var grouped = query.GroupBy.Length > 0 || query.Columns.Any(column => column.Aggregate is not null) || query.Having.Length > 0;
        foreach (var expression in query.Columns)
        {
            if (expression.Column is not null)
            {
                Guard.NotNullOrWhiteSpace(expression.Column.Name);
            }

            if (grouped && expression.Aggregate is null && expression.Column is { } column && !query.GroupBy.Contains(column))
            {
                throw new InvalidOperationException("Every non-aggregate selected column must appear in GROUP BY.");
            }

            if (grouped && expression.Arithmetic is { } arithmetic)
            {
                ValidateGroupedArithmetic(arithmetic, query.GroupBy);
            }

            if (grouped && expression is { SubqueryCorrelated: true, Subquery: { } subquery })
            {
                ValidateGroupedCorrelation(subquery.Conditions, query);
            }
        }

        if (grouped && query.OrderBy.Any(order =>
            GetOrderByAlias(query, order.Column, dialect) is null && !query.GroupBy.Contains(order.Column)))
        {
            throw new InvalidOperationException("Non-aggregate sort columns must appear in GROUP BY.");
        }

        if (query.Having.Any(term => term.Predicate is WhereCondition
            { Expression: { Aggregate: null, Column: { } column } } && !query.GroupBy.Contains(column)))
        {
            throw new InvalidOperationException("Every non-aggregate HAVING column must appear in GROUP BY.");
        }

        if (query.Distinct && dialect is PostgreSqlDialect or MySqlDialect)
        {
            var comparer = SqlIdentifier.ColumnComparer(dialect);
            foreach (var (column, _) in query.OrderBy)
            {
                if (GetOrderByAlias(query, column, dialect) is null && !query.Columns.Any(expression =>
                    expression is { Aggregate: null, Arithmetic: null, Subquery: null, JsonPath: null, Column: { } selected }
                    && comparer.Equals(selected.Name, column.Name)
                    && comparer.Equals(selected.Alias ?? query.Alias, column.Alias ?? query.Alias)))
                {
                    throw new InvalidOperationException("SELECT DISTINCT requires ORDER BY columns to appear in the SELECT list for PostgreSQL and MySQL.");
                }
            }
        }
    }

    /// <summary>Resolves an unqualified sort name to a selected output alias.</summary>
    /// <param name="query">The query being sorted.</param>
    /// <param name="column">The sort column.</param>
    /// <param name="dialect">The SQL dialect.</param>
    /// <returns>The output alias, or null for a source-column sort.</returns>
    internal static string? GetOrderByAlias(QueryState query, ColumnReference column, ISqlDialect dialect)
    {
        return column.Alias is null
            ? query.Columns.FirstOrDefault(expression => expression.Alias is not null
                && SqlIdentifier.ColumnComparer(dialect).Equals(expression.Alias, column.Name))?.Alias
            : null;
    }

    private static void ValidateGroupedCorrelation(WhereTerm[] terms, QueryState outer)
    {
        foreach (var term in terms)
        {
            if (term.Predicate is WherePredicateGroup group)
            {
                ValidateGroupedCorrelation(group.Terms, outer);
            }
            else if (term.Predicate is WhereColumnsPredicate columns)
            {
                ValidateColumn(columns.Left);
                ValidateColumn(columns.Right);
            }
        }

        void ValidateColumn(ColumnReference column)
        {
            if (column.Alias == outer.Alias && !outer.GroupBy.Contains(column))
            {
                throw new InvalidOperationException(
                    "Every outer column referenced by a correlated scalar projection must appear in GROUP BY.");
            }
        }
    }

    /// <summary>
    /// Ensures columns in a grouped arithmetic expression appear in GROUP BY.
    /// </summary>
    /// <param name="expression">The expression value.</param>
    /// <param name="groupBy">The group by value.</param>
    private static void ValidateGroupedArithmetic(ArithmeticExpression expression, ColumnReference[] groupBy)
    {
        switch (expression)
        {
            case ArithmeticColumn column when !groupBy.Contains(column.Column):
                throw new InvalidOperationException("Every non-aggregate selected column must appear in GROUP BY.");
            case ArithmeticBinary binary:
                ValidateGroupedArithmetic(binary.Left, groupBy);
                ValidateGroupedArithmetic(binary.Right, groupBy);
                break;
            case ArithmeticUnary unary:
                ValidateGroupedArithmetic(unary.Operand, groupBy);
                break;
            case ArithmeticCast cast:
                ValidateGroupedArithmetic(cast.Operand, groupBy);
                break;
            case ArithmeticFunction function:
                ValidateGroupedArithmetic(function.Operand, groupBy);
                break;
            case ArithmeticCoalesce coalesce:
                ValidateGroupedArithmetic(coalesce.Left, groupBy);
                ValidateGroupedArithmetic(coalesce.Right, groupBy);
                break;
            case ArithmeticConditional conditional:
                ValidateGroupedArithmetic(conditional.Test, groupBy);
                ValidateGroupedArithmetic(conditional.IfTrue, groupBy);
                ValidateGroupedArithmetic(conditional.IfFalse, groupBy);
                break;
        }
    }
}
