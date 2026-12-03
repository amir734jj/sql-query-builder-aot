// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Rendering.Plans;

using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Plans;
using SqlQueryBuilderAot.Models.Expressions;
using SqlQueryBuilderAot.Models.Joins;
using SqlQueryBuilderAot.Models.Plans;
using SqlQueryBuilderAot.Models.Predicates;
using SqlQueryBuilderAot.Models.Schema;
using SqlQueryBuilderAot.States.Queries;
using SqlQueryBuilderAot.Utilities.Validation;

/// <summary>Applies dialect-independent, semantics-preserving transformations to query plans.</summary>
public sealed class QueryPlanOptimizer : IQueryPlanOptimizer
{
    /// <summary>Optimizes one resolved plan.</summary>
    /// <param name="plan">The resolved plan.</param>
    /// <returns>The optimized plan.</returns>
    public QueryPlan Optimize(QueryPlan plan)
    {
        Guard.NotNull(plan);
        return plan switch
        {
            SelectQueryPlan select => new SelectQueryPlan(Optimize(select.Query)),
            InsertQueryPlan => plan,
            UpdateQueryPlan => plan,
            DeleteQueryPlan => plan,
            CreateTableQueryPlan => plan,
            CreateIndexQueryPlan => plan,
            AlterTablePlan => plan,
            DropTableQueryPlan => plan,
            DropIndexQueryPlan => plan,
            _ => throw new InvalidOperationException($"Unsupported query plan type '{plan.GetType().Name}'."),
        };
    }

    private static QueryState Optimize(QueryState query)
    {
        var source = query.Source is null ? null : Optimize(query.Source);
        if (source is not null)
        {
            source = PruneProjection(source, query);
        }

        var joins = query.Joins.Select(OptimizeJoin).ToArray();
        var conditions = OptimizeTerms(query.Conditions);
        var having = OptimizeTerms(query.Having);
        var unions = query.Unions?.Select(union => union with { Query = Optimize(union.Query) }).ToArray();
        var ctes = query.Ctes?.Select(cte => cte with { Query = Optimize(cte.Query) }).ToArray();
        var orderBy = query.OrderBy.GroupBy(order => order.Expression).Select(group => group.First()).ToArray();

        return query with
        {
            Joins = joins,
            Conditions = conditions,
            Having = having,
            OrderBy = orderBy,
            Source = source,
            Unions = unions,
            Ctes = ctes,
            Offset = query.Offset == 0 ? null : query.Offset,
        };
    }

    private static JoinClause OptimizeJoin(JoinClause join)
    {
        var source = join.Source is null ? null : Optimize(join.Source);
        var on = join.On is null ? null : OptimizePredicate(join.On);
        var exclusion = join.Exclusion is null ? null : OptimizePredicate(join.Exclusion);
        return join with
        {
            Source = source,
            On = on,
            Exclusion = exclusion,
        };
    }

    private static QueryState PruneProjection(QueryState source, QueryState outer)
    {
        if (!CanPrune(source) || outer.Columns.Any(expression => expression.IsWildcard))
        {
            return source;
        }

        var required = new HashSet<string>(StringComparer.Ordinal);
        CollectRequiredColumns(outer, outer.Alias, required);
        var columns = source.Columns.Where(expression => required.Contains(OutputName(expression))).ToArray();
        return columns.Length == 0 ? source : source with { Columns = columns };
    }

    private static bool CanPrune(QueryState source)
    {
        return !source.Distinct
            && source.Unions is not { Length: > 0 }
            && source.Columns.All(expression =>
                expression.Column is not null
                && !expression.IsWildcard
                && expression.Aggregate is null
                && expression.Arithmetic is null
                && expression.Subquery is null);
    }

    private static string OutputName(SqlExpression expression)
    {
        return expression.Alias ?? expression.Column?.Name
            ?? throw new InvalidOperationException("A projected expression requires an output name.");
    }

    private static WhereTerm[] OptimizeTerms(WhereTerm[] terms)
    {
        if (terms.Length == 0)
        {
            return terms;
        }

        var optimized = new List<WhereTerm>(terms.Length);
        var branch = new List<WhereTerm>();
        var branchFalse = false;
        var anyBranchTrue = false;

        void Flush()
        {
            if (!branchFalse)
            {
                if (branch.Count == 0)
                {
                    anyBranchTrue = true;
                    return;
                }

                for (var index = 0; index < branch.Count; index++)
                {
                    var term = branch[index];
                    optimized.Add(new WhereTerm(optimized.Count > 0 && index == 0, term.Predicate));
                }
            }

            branch.Clear();
            branchFalse = false;
        }

        for (var index = 0; index < terms.Length; index++)
        {
            var original = terms[index];
            if (index > 0 && original.IsOr)
            {
                Flush();
            }

            var predicate = OptimizePredicate(original.Predicate);
            if (predicate is WhereBooleanPredicate constant)
            {
                if (!constant.Value)
                {
                    branchFalse = true;
                }

                continue;
            }

            branch.Add(new WhereTerm(original.IsOr, predicate));
        }

        Flush();
        if (anyBranchTrue)
        {
            return [];
        }

        return optimized.Count == 0
            ? [new WhereTerm(false, new WhereBooleanPredicate(false))]
            : optimized.ToArray();
    }

    private static WherePredicate OptimizePredicate(WherePredicate predicate)
    {
        switch (predicate)
        {
            case WhereBooleanPredicate:
                return predicate;
            case WhereNegatedPredicate negated:
                var child = OptimizePredicate(negated.Predicate);
                return child is WhereBooleanPredicate constant
                    ? new WhereBooleanPredicate(!constant.Value)
                    : new WhereNegatedPredicate(child);
            case WherePredicateGroup group:
                var terms = OptimizeTerms(group.Terms);
                if (terms.Length == 0)
                {
                    return new WhereBooleanPredicate(true);
                }

                if (terms is [{ Predicate: WhereBooleanPredicate single }])
                {
                    return single;
                }

                return terms.Length == 1
                    ? terms[0].Predicate
                    : group with { Terms = terms };
            case WhereExpressionComparison comparison
                when comparison.Left is ArithmeticValue left
                     && comparison.Right is ArithmeticValue right
                     && TryCompare(left.Value, comparison.Keyword, right.Value, out var result):
                return new WhereBooleanPredicate(result);
            case WhereCondition condition
                when condition.Expression.Arithmetic is ArithmeticValue value
                     && TryEvaluate(value.Value, condition.Operator, condition.Values, out var evaluated):
                return new WhereBooleanPredicate(evaluated);
            case WhereExistsPredicate exists:
                return exists with { Query = Optimize(exists.Query) };
            case WhereSubqueryPredicate subquery:
                return subquery with { Query = Optimize(subquery.Query) };
            default:
                return predicate;
        }
    }

    private static bool TryEvaluate(object? value, WhereOperator operation, object?[] values, out bool result)
    {
        result = false;
        if (operation is WhereOperator.IsNull or WhereOperator.IsNotNull)
        {
            result = value is null == (operation == WhereOperator.IsNull);
            return true;
        }

        if (operation == WhereOperator.In)
        {
            result = values.Any(candidate => Equals(value, candidate));
            return true;
        }

        if (operation == WhereOperator.Between && values.Length == 2)
        {
            if (!TryCompare(value, ">=", values[0], out var lower)
                || !TryCompare(value, "<=", values[1], out var upper))
            {
                return false;
            }

            result = lower && upper;
            return true;
        }

        var keyword = operation switch
        {
            WhereOperator.Equal => "=",
            WhereOperator.NotEqual => "<>",
            WhereOperator.GreaterThan => ">",
            WhereOperator.GreaterThanOrEqual => ">=",
            WhereOperator.LessThan => "<",
            WhereOperator.LessThanOrEqual => "<=",
            _ => null,
        };
        return keyword is not null && values.Length == 1 && TryCompare(value, keyword, values[0], out result);
    }

    private static bool TryCompare(object? left, string operation, object? right, out bool result)
    {
        result = false;
        if (operation is "=" or "<>")
        {
            var equal = Equals(left, right);
            result = operation == "=" ? equal : !equal;
            return true;
        }

        if (left is null || right is null
            || left.GetType() != right.GetType()
            || left is not IComparable comparable)
        {
            return false;
        }

        try
        {
            var comparison = comparable.CompareTo(right);
            result = operation switch
            {
                ">" => comparison > 0,
                ">=" => comparison >= 0,
                "<" => comparison < 0,
                "<=" => comparison <= 0,
                _ => false,
            };
            return operation is ">" or ">=" or "<" or "<=";
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static void CollectRequiredColumns(QueryState query, string? sourceAlias, HashSet<string> required)
    {
        if (sourceAlias is null)
        {
            return;
        }

        var unqualified = query.Qualify && query.Alias == sourceAlias;
        foreach (var expression in query.Columns)
        {
            Collect(expression, sourceAlias, required, unqualified);
        }

        foreach (var term in query.Conditions)
        {
            Collect(term.Predicate, sourceAlias, required, unqualified);
        }

        foreach (var term in query.Having)
        {
            Collect(term.Predicate, sourceAlias, required, unqualified);
        }

        foreach (var (expression, _) in query.OrderBy)
        {
            Collect(expression, sourceAlias, required, unqualified);
        }

        foreach (var column in query.GroupBy)
        {
            Collect(column, sourceAlias, required, unqualified);
        }

        foreach (var join in query.Joins)
        {
            Collect(join.Left, sourceAlias, required, unqualified);
            Collect(join.Right, sourceAlias, required, unqualified);
            if (join.On is { } on)
            {
                Collect(on, sourceAlias, required, unqualified);
            }

            if (join.Exclusion is { } exclusion)
            {
                Collect(exclusion, sourceAlias, required, unqualified);
            }
        }
    }

    private static void Collect(
        WherePredicate predicate, string alias, HashSet<string> required, bool unqualified)
    {
        switch (predicate)
        {
            case WherePredicateGroup group:
                foreach (var term in group.Terms)
                {
                    Collect(term.Predicate, alias, required, unqualified);
                }

                break;
            case WhereNegatedPredicate negated:
                Collect(negated.Predicate, alias, required, unqualified);
                break;
            case WhereCondition condition:
                Collect(condition.Expression, alias, required, unqualified);
                break;
            case WhereExpressionComparison comparison:
                Collect(comparison.Left, alias, required, unqualified);
                Collect(comparison.Right, alias, required, unqualified);
                break;
            case WhereColumnsPredicate columns:
                Collect(columns.Left, alias, required, unqualified);
                Collect(columns.Right, alias, required, unqualified);
                break;
        }
    }

    private static void Collect(
        SqlExpression expression, string alias, HashSet<string> required, bool unqualified)
    {
        Collect(expression.Column, alias, required, unqualified);
        if (expression.Arithmetic is { } arithmetic)
        {
            Collect(arithmetic, alias, required, unqualified);
        }
    }

    private static void Collect(
        ArithmeticExpression expression, string alias, HashSet<string> required, bool unqualified)
    {
        switch (expression)
        {
            case ArithmeticColumn column:
                Collect(column.Column, alias, required, unqualified);
                break;
            case ArithmeticBinary binary:
                Collect(binary.Left, alias, required, unqualified);
                Collect(binary.Right, alias, required, unqualified);
                break;
            case ArithmeticUnary unary:
                Collect(unary.Operand, alias, required, unqualified);
                break;
            case ArithmeticCast cast:
                Collect(cast.Operand, alias, required, unqualified);
                break;
            case ArithmeticFunction function:
                foreach (var argument in function.Arguments)
                {
                    Collect(argument, alias, required, unqualified);
                }

                break;
            case ArithmeticCoalesce coalesce:
                Collect(coalesce.Left, alias, required, unqualified);
                Collect(coalesce.Right, alias, required, unqualified);
                break;
            case ArithmeticConditional conditional:
                Collect(conditional.Test, alias, required, unqualified);
                Collect(conditional.IfTrue, alias, required, unqualified);
                Collect(conditional.IfFalse, alias, required, unqualified);
                break;
        }
    }

    private static void Collect(
        ColumnReference? column, string alias, HashSet<string> required, bool unqualified)
    {
        if (column is not null && (column.Alias == alias || (column.Alias is null && unqualified)))
        {
            required.Add(column.Name);
        }
    }
}
