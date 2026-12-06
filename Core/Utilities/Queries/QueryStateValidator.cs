// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Utilities.Queries;

using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Dialects;
using SqlQueryBuilderAot.Models.Expressions;
using SqlQueryBuilderAot.Models.Predicates;
using SqlQueryBuilderAot.Models.Schema;
using SqlQueryBuilderAot.States.Queries;
using SqlQueryBuilderAot.Utilities.Formatting;
using SqlQueryBuilderAot.Utilities.Json;
using SqlQueryBuilderAot.Utilities.Validation;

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
            WhereNegatedPredicate negated => HasCorrelation([new WhereTerm(false, negated.Predicate)]),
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
        var ctes = query.Ctes ?? [];
        var capabilities = dialect as IDialectCapabilities;
        if (ctes.Length > 0 && capabilities?.SupportsCommonTableExpressions != true)
        {
            throw new NotSupportedException($"{capabilities?.DisplayName ?? "The SQL dialect"} does not support common table expressions.");
        }

        if (ctes.Any(cte => cte.Recursive) && capabilities?.SupportsRecursiveCommonTableExpressions != true)
        {
            throw new NotSupportedException($"{capabilities?.DisplayName ?? "The SQL dialect"} does not support recursive common table expressions.");
        }

        var unions = query.Unions ?? [];
        if (unions.Length > 0 && capabilities?.SupportsUnion != true)
        {
            throw new NotSupportedException($"{capabilities?.DisplayName ?? "The SQL dialect"} does not support UNION.");
        }

        foreach (var cte in ctes)
        {
            if (cte is { Recursive: true, Query.Unions: not { Length: > 0 } })
            {
                throw new InvalidOperationException("A recursive CTE must contain an anchor query and a UNION recursive branch.");
            }

            Validate(cte.Query, forExists: false, dialect);
        }

        if (query.Source is not null)
        {
            Validate(query.Source, forExists: false, dialect);
        }

        foreach (var join in query.Joins)
        {
            if (join.Source is not null)
            {
                Validate(join.Source, forExists: false, dialect);
            }

            if (dialect is IJoinTypeDialect joinDialect)
            {
                var type = join.Keyword switch
                {
                    "INNER" => JoinType.Inner,
                    "LEFT" => JoinType.Left,
                    "RIGHT" => JoinType.Right,
                    "FULL" => JoinType.Full,
                    "CROSS" => JoinType.Cross,
                    _ => throw new InvalidOperationException($"Unknown join keyword '{join.Keyword}'."),
                };
                if (!joinDialect.SupportsJoin(type))
                {
                    throw new NotSupportedException($"The SQL dialect does not support {join.Keyword} JOIN.");
                }
            }

            if (join.On is not null)
            {
                ValidateSubqueries([new WhereTerm(false, join.On)], dialect);
            }
        }

        ValidateSubqueries(query.Conditions, dialect);
        ValidateSubqueries(query.Having, dialect);
        foreach (var expression in query.Columns)
        {
            if (expression.Subquery is not null)
            {
                Validate(expression.Subquery, forExists: false, dialect);
            }
        }

        var columnCount = query.Columns.Length == 0 ? 1 : query.Columns.Length;
        foreach (var union in unions)
        {
            var unionColumnCount = union.Query.Columns.Length == 0 ? 1 : union.Query.Columns.Length;
            if (!query.Columns.Any(column => column.IsWildcard)
                && !union.Query.Columns.Any(column => column.IsWildcard)
                && columnCount != unionColumnCount)
            {
                throw new InvalidOperationException("UNION queries must select the same number of columns.");
            }

            Validate(union.Query, forExists, dialect);
        }

        if (unions.Length > 0 && query.OrderBy.Any(order => GetUnionOrderByAlias(query, order.Expression, dialect) is null))
        {
            throw new InvalidOperationException("ORDER BY in a UNION must reference a selected output column.");
        }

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

            if (grouped && (expression.IsWildcard
                || (expression.Aggregate is null && expression.Column is { } column && !query.GroupBy.Contains(column))))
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
            GetOrderByAlias(query, order.Expression, dialect) is null && !IsGrouped(order.Expression, query.GroupBy)))
        {
            throw new InvalidOperationException("Non-aggregate sort columns must appear in GROUP BY.");
        }

        if (query.Having.Any(term => term.Predicate is WhereCondition
            { Expression: { Aggregate: null, Column: { } column } } && !query.GroupBy.Contains(column)))
        {
            throw new InvalidOperationException("Every non-aggregate HAVING column must appear in GROUP BY.");
        }

        if (query.Distinct && dialect is IDialectCapabilities
            { SupportsDistinctOrderByUnselectedColumns: false })
        {
            var comparer = SqlIdentifier.ColumnComparer(dialect);
            foreach (var (expression, _) in query.OrderBy)
            {
                if (expression.Arithmetic is not null
                    || expression.Column is not { } column
                    || (GetOrderByAlias(query, expression, dialect) is null && !query.Columns.Any(selected =>
                    (selected.IsWildcard && (selected.Column?.Alias is null
                        || comparer.Equals(selected.Column.Alias, column.Alias ?? query.Alias)))
                    || (selected is { Aggregate: null, Arithmetic: null, Subquery: null, JsonPath: null, Column: { } selectedColumn }
                    && comparer.Equals(selectedColumn.Name, column.Name)
                    && comparer.Equals(selectedColumn.Alias ?? query.Alias, column.Alias ?? query.Alias)))))
                {
                    throw new InvalidOperationException(
                        "The SQL dialect requires DISTINCT ORDER BY columns to appear in the SELECT list.");
                }
            }
        }
    }

    /// <summary>Resolves an unqualified sort name to a selected output alias.</summary>
    /// <param name="query">The query being sorted.</param>
    /// <param name="expression">The sort expression.</param>
    /// <param name="dialect">The SQL dialect.</param>
    /// <returns>The output alias, or null for a source-column sort.</returns>
    internal static string? GetOrderByAlias(QueryState query, SqlExpression expression, ISqlDialect dialect)
    {
        if (expression.Arithmetic is not null || expression.Column is not { } column)
        {
            return null;
        }

        return column.Alias is null
            ? query.Columns.FirstOrDefault(expression => expression.Alias is not null
                && SqlIdentifier.ColumnComparer(dialect).Equals(expression.Alias, column.Name))?.Alias
            : null;
    }

    /// <summary>Resolves an ORDER BY expression to a selected output name for a compound SELECT.</summary>
    /// <param name="query">The compound query being sorted.</param>
    /// <param name="expression">The sort expression.</param>
    /// <param name="dialect">The SQL dialect.</param>
    /// <returns>The selected output name, or null when the expression is not selected.</returns>
    internal static string? GetUnionOrderByAlias(QueryState query, SqlExpression expression, ISqlDialect dialect)
    {
        var alias = GetOrderByAlias(query, expression, dialect);
        if (alias is not null)
        {
            return alias;
        }

        if (expression.Arithmetic is not null || expression.Column is not { } orderedColumn)
        {
            return null;
        }

        var comparer = SqlIdentifier.ColumnComparer(dialect);
        if (query.Columns.Any(selected => selected.IsWildcard
            && (selected.Column?.Alias is null || orderedColumn.Alias is null
                || comparer.Equals(selected.Column.Alias, orderedColumn.Alias))))
        {
            return orderedColumn.Name;
        }

        var matches = query.Columns.Where(selected =>
                selected.Arithmetic is null
                && selected.Subquery is null
                && selected.JsonPath is null
                && selected.Column is { } selectedColumn
                && comparer.Equals(selectedColumn.Name, orderedColumn.Name)
                && (orderedColumn.Alias is null || comparer.Equals(selectedColumn.Alias, orderedColumn.Alias)))
            .ToArray();
        if (matches.Length != 1)
        {
            return null;
        }

        var matching = matches[0];
        return matching.Alias ?? matching.Column!.Name;
    }

    private static bool IsGrouped(SqlExpression expression, ColumnReference[] groupBy)
    {
        if (expression.Arithmetic is { } arithmetic)
        {
            return IsGrouped(arithmetic, groupBy);
        }

        return expression.Column is { } column && groupBy.Contains(column);
    }

    private static void ValidateSubqueries(WhereTerm[] terms, ISqlDialect dialect)
    {
        foreach (var term in terms)
        {
            switch (term.Predicate)
            {
                case WherePredicateGroup group:
                    ValidateSubqueries(group.Terms, dialect);
                    break;
                case WhereNegatedPredicate negated:
                    ValidateSubqueries([new WhereTerm(false, negated.Predicate)], dialect);
                    break;
                case WhereExistsPredicate exists:
                    Validate(exists.Query, forExists: true, dialect);
                    break;
                case WhereSubqueryPredicate subquery:
                    if (subquery.Keyword is "IN" or "NOT IN"
                        && subquery.Query.Limit is not null
                        && dialect is IDialectCapabilities { SupportsLimitedInSubquery: false })
                    {
                        throw new NotSupportedException(
                            "The SQL dialect does not support LIMIT in IN or NOT IN subqueries.");
                    }

                    Validate(subquery.Query, forExists: false, dialect);
                    break;
            }
        }
    }

    private static bool IsGrouped(ArithmeticExpression expression, ColumnReference[] groupBy) => expression switch
    {
        ArithmeticColumn column => groupBy.Contains(column.Column),
        ArithmeticBinary binary => IsGrouped(binary.Left, groupBy) && IsGrouped(binary.Right, groupBy),
        ArithmeticUnary unary => IsGrouped(unary.Operand, groupBy),
        ArithmeticCast cast => IsGrouped(cast.Operand, groupBy),
        ArithmeticFunction function => function.Arguments.All(argument => IsGrouped(argument, groupBy)),
        ArithmeticCoalesce coalesce => IsGrouped(coalesce.Left, groupBy) && IsGrouped(coalesce.Right, groupBy),
        ArithmeticConditional conditional =>
            IsGrouped(conditional.Test, groupBy) && IsGrouped(conditional.IfTrue, groupBy) && IsGrouped(conditional.IfFalse, groupBy),
        ArithmeticValue => true,
        _ => false,
    };

    private static void ValidateGroupedCorrelation(WhereTerm[] terms, QueryState outer)
    {
        foreach (var term in terms)
        {
            if (term.Predicate is WherePredicateGroup group)
            {
                ValidateGroupedCorrelation(group.Terms, outer);
            }
            else if (term.Predicate is WhereNegatedPredicate negated)
            {
                ValidateGroupedCorrelation([new WhereTerm(false, negated.Predicate)], outer);
            }
            else if (term.Predicate is WhereExpressionComparison comparison)
            {
                ValidateArithmetic(comparison.Left);
                ValidateArithmetic(comparison.Right);
            }
            else if (term.Predicate is WhereColumnsPredicate columns)
            {
                ValidateColumn(columns.Left);
                ValidateColumn(columns.Right);
            }
        }

        void ValidateArithmetic(ArithmeticExpression expression)
        {
            switch (expression)
            {
                case ArithmeticColumn column:
                    ValidateColumn(column.Column);
                    break;
                case ArithmeticBinary binary:
                    ValidateArithmetic(binary.Left);
                    ValidateArithmetic(binary.Right);
                    break;
                case ArithmeticCoalesce coalesce:
                    ValidateArithmetic(coalesce.Left);
                    ValidateArithmetic(coalesce.Right);
                    break;
                case ArithmeticFunction function:
                    foreach (var argument in function.Arguments)
                    {
                        ValidateArithmetic(argument);
                    }

                    break;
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
                foreach (var argument in function.Arguments)
                {
                    ValidateGroupedArithmetic(argument, groupBy);
                }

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
