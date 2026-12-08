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
            UpdateQueryPlan update => update with { Conditions = OptimizeWriteTerms(update.Conditions) },
            DeleteQueryPlan delete => delete with { Conditions = OptimizeWriteTerms(delete.Conditions) },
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
        var joins = query.Joins.Select(OptimizeJoin).ToArray();
        var columns = query.Columns.Select(expression => expression.Subquery is { } subquery
            ? expression with { Subquery = Optimize(subquery) }
            : expression).ToArray();
        var conditions = OptimizeTerms(query.Conditions);
        var having = OptimizeTerms(query.Having);
        var unions = query.Unions?.Select(union => union with { Query = Optimize(union.Query) }).ToArray();
        var ctes = query.Ctes?.Select(cte => cte with { Query = Optimize(cte.Query) }).ToArray();
        var orderBy = query.OrderBy.GroupBy(order => order.Expression).Select(group => group.First()).ToArray();

        var optimized = query with
        {
            Columns = columns,
            Joins = joins,
            Conditions = conditions,
            GroupBy = query.GroupBy.Distinct().ToArray(),
            Having = having,
            OrderBy = orderBy,
            Source = source,
            Unions = unions,
            Ctes = ctes,
            Offset = query.Offset == 0 ? null : query.Offset,
        };

        return optimized with
        {
            Source = source is null ? null : PruneProjection(source, optimized, optimized.Alias),
            Joins = joins.Select(join => join.Source is { } joinedSource
                ? join with { Source = PruneProjection(joinedSource, optimized, join.Alias) }
                : join).ToArray(),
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

    private static QueryState PruneProjection(QueryState source, QueryState outer, string? alias)
    {
        if (!CanPrune(source) || outer.Columns.Any(expression => expression.IsWildcard))
        {
            return source;
        }

        var required = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // The source's own projections are not references to its output.
        CollectRequiredColumns(outer, alias, required, source);
        if (required.Contains("*"))
        {
            return source;
        }

        var columns = source.Columns.Where(expression => required.Contains(OutputName(expression))).ToArray();
        return columns.Length == 0 ? source : source with { Columns = columns };
    }

    private static bool CanPrune(QueryState source)
    {
        return source is { Distinct: false, GroupBy.Length: 0, Having.Length: 0, OrderBy.Length: 0, Unions: not { Length: > 0 } }
               && source.Columns.All(expression =>
                   expression.Column is not null
                   && expression is { IsWildcard: false, Aggregate: null, Arithmetic: null, JsonPath: null, Subquery: null });
    }

    private static string OutputName(SqlExpression expression)
    {
        return expression.Alias ?? expression.Column?.Name
            ?? throw new InvalidOperationException("A projected expression requires an output name.");
    }

    private static WhereTerm[] OptimizeWriteTerms(WhereTerm[] terms)
    {
        var optimized = OptimizeTerms(terms);
        return terms.Length > 0 && optimized.Length == 0
            ? [new WhereTerm(false, new WhereBooleanPredicate(true))]
            : optimized;
    }

    private static WhereTerm[] OptimizeTerms(WhereTerm[] terms)
    {
        if (terms.Length == 0)
        {
            return terms;
        }

        var optimized = new List<WhereTerm>(terms.Length);
        var branch = new List<WhereTerm>();
        var seen = new List<WherePredicate>();
        var branches = new List<WhereTerm[]>();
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

                if (!branches.Any(previous => EquivalentTerms(previous, branch)))
                {
                    branches.Add(branch.ToArray());
                    for (var index = 0; index < branch.Count; index++)
                    {
                        var term = branch[index];
                        optimized.Add(new WhereTerm(optimized.Count > 0 && index == 0, term.Predicate));
                    }
                }
            }

            branch.Clear();
            seen.Clear();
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

            if (DeduplicateConjunction(predicate, seen) is { } distinct)
            {
                branch.Add(new WhereTerm(false, distinct));
            }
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

    private static WherePredicate? DeduplicateConjunction(WherePredicate predicate, List<WherePredicate> seen)
    {
        if (predicate is WherePredicateGroup group && group.Terms.All(term => !term.IsOr))
        {
            var terms = new List<WhereTerm>(group.Terms.Length);
            foreach (var term in group.Terms)
            {
                if (DeduplicateConjunction(term.Predicate, seen) is { } distinct)
                {
                    terms.Add(new WhereTerm(false, distinct));
                }
            }

            return terms.Count switch
            {
                0 => null,
                1 => terms[0].Predicate,
                _ => group with { Terms = terms.ToArray() },
            };
        }

        if (seen.Any(previous => Equivalent(previous, predicate)))
        {
            return null;
        }

        seen.Add(predicate);
        return predicate;
    }

    private static bool EquivalentTerms(IReadOnlyList<WhereTerm> left, IReadOnlyList<WhereTerm> right)
    {
        if (left.Count != right.Count)
        {
            return false;
        }

        if (left.Skip(1).Any(term => term.IsOr) || right.Skip(1).Any(term => term.IsOr))
        {
            return left.Select((term, index) => term.IsOr == right[index].IsOr
                && Equivalent(term.Predicate, right[index].Predicate)).All(equal => equal);
        }

        var matched = new bool[right.Count];
        foreach (var term in left)
        {
            var index = -1;
            for (var candidate = 0; candidate < right.Count; candidate++)
            {
                if (!matched[candidate] && Equivalent(term.Predicate, right[candidate].Predicate))
                {
                    index = candidate;
                    break;
                }
            }

            if (index < 0)
            {
                return false;
            }

            matched[index] = true;
        }

        return true;
    }

    private static bool Equivalent(WherePredicate left, WherePredicate right)
    {
        return (left, right) switch
        {
            (WhereCondition first, WhereCondition second) =>
                EquivalentExpression(first.Expression, second.Expression)
                && first.Operator == second.Operator
                && first.Keyword == second.Keyword
                && first.Values.Length == second.Values.Length
                && first.Values.Select((value, index) => EquivalentValue(value, second.Values[index])).All(equal => equal),
            (WhereColumnsPredicate first, WhereColumnsPredicate second) => first == second,
            (WhereExpressionComparison first, WhereExpressionComparison second) =>
                first.Keyword == second.Keyword
                && EquivalentArithmetic(first.Left, second.Left)
                && EquivalentArithmetic(first.Right, second.Right),
            (WhereNegatedPredicate first, WhereNegatedPredicate second) => Equivalent(first.Predicate, second.Predicate),
            (WherePredicateGroup first, WherePredicateGroup second) => EquivalentTerms(first.Terms, second.Terms),
            _ => false,
        };
    }

    private static bool EquivalentExpression(SqlExpression left, SqlExpression right)
    {
        if (left.Subquery is not null || right.Subquery is not null)
        {
            return false;
        }

        return left with { Arithmetic = null } == right with { Arithmetic = null }
            && EquivalentArithmetic(left.Arithmetic, right.Arithmetic);
    }

    private static bool EquivalentArithmetic(ArithmeticExpression? left, ArithmeticExpression? right)
    {
        return (left, right) switch
        {
            (null, null) => true,
            (ArithmeticColumn first, ArithmeticColumn second) => first.Column == second.Column,
            (ArithmeticValue first, ArithmeticValue second) => EquivalentValue(first.Value, second.Value),
            (ArithmeticBinary { Operator: "+" or "-" or "*" } first, ArithmeticBinary second) =>
                first.Operator == second.Operator
                && EquivalentArithmetic(first.Left, second.Left)
                && EquivalentArithmetic(first.Right, second.Right),
            (ArithmeticCoalesce first, ArithmeticCoalesce second) =>
                EquivalentArithmetic(first.Left, second.Left)
                && EquivalentArithmetic(first.Right, second.Right),
            (ArithmeticFunction
            {
                Kind: ArithmeticFunctionKind.StringContains
                    or ArithmeticFunctionKind.StringStartsWith
                    or ArithmeticFunctionKind.StringEndsWith
                    or ArithmeticFunctionKind.StringReplace
                    or ArithmeticFunctionKind.Floor
                    or ArithmeticFunctionKind.Ceiling
                    or ArithmeticFunctionKind.Truncate,
            }

            first, ArithmeticFunction second) =>
                first.Kind == second.Kind
                && first.Arguments.Length == second.Arguments.Length
                && first.Arguments.Select((argument, index) =>
                    EquivalentArithmetic(argument, second.Arguments[index])).All(equal => equal),
            _ => false,
        };
    }

    private static bool EquivalentValue(object? left, object? right)
    {
        return (left, right) switch
        {
            (null, null) => true,
            (DateTime first, DateTime second) => first.Ticks == second.Ticks && first.Kind == second.Kind,
            (DateTimeOffset first, DateTimeOffset second) => first.EqualsExact(second),
            (decimal first, decimal second) => decimal.GetBits(first).SequenceEqual(decimal.GetBits(second)),
            (float first, float second) => BitConverter.SingleToInt32Bits(first) == BitConverter.SingleToInt32Bits(second),
            (double first, double second) => BitConverter.DoubleToInt64Bits(first) == BitConverter.DoubleToInt64Bits(second),
            _ => left is not null && right is not null && left.GetType() == right.GetType()
                && left is string or bool or char or byte or sbyte or short or ushort
                    or int or uint or long or ulong or float or double or decimal or Guid or TimeSpan
                && left.Equals(right),
        };
    }

    private static WherePredicate OptimizePredicate(WherePredicate predicate)
    {
        switch (predicate)
        {
            case WhereBooleanPredicate:
                return predicate;
            case WhereNegatedPredicate negated:
                var child = OptimizePredicate(negated.Predicate);
                return child switch
                {
                    WhereBooleanPredicate constant => new WhereBooleanPredicate(!constant.Value),
                    WhereNegatedPredicate inner => inner.Predicate,
                    _ => new WhereNegatedPredicate(child),
                };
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
            case WhereExpressionComparison { Left: ArithmeticValue left, Right: ArithmeticValue right } comparison
                when TryCompare(left.Value, comparison.Keyword, right.Value, out var result):
                return new WhereBooleanPredicate(result);
            case WhereCondition { Operator: WhereOperator.In, Keyword: "IN" or "NOT IN" } membership:
                var values = new List<object>(membership.Values.Length);
                foreach (var item in membership.Values)
                {
                    if (!values.Any(value => EquivalentValue(value, item)))
                    {
                        values.Add(item);
                    }
                }

                var deduplicated = membership with { Values = values.ToArray() };
                return values.Count == 1
                    ? deduplicated with
                    {
                        Operator = membership.Keyword == "IN" ? WhereOperator.Equal : WhereOperator.NotEqual,
                        Keyword = membership.Keyword == "IN" ? "=" : "<>",
                    }
                    : deduplicated;
            case WhereCondition { Expression.Arithmetic: ArithmeticValue value } condition
                when TryEvaluate(value.Value, condition.Operator, condition.Values, out var evaluated):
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
        if (left is not (byte or sbyte or short or ushort or int or uint or long)
            || right is null
            || left.GetType() != right.GetType()
            || left is not IComparable comparable)
        {
            return false;
        }

        var comparison = comparable.CompareTo(right);
        result = operation switch
        {
            "=" => comparison == 0,
            "<>" => comparison != 0,
            ">" => comparison > 0,
            ">=" => comparison >= 0,
            "<" => comparison < 0,
            "<=" => comparison <= 0,
            _ => false,
        };
        return operation is "=" or "<>" or ">" or ">=" or "<" or "<=";
    }

    private static void CollectRequiredColumns(
        QueryState query, string? sourceAlias, HashSet<string> required, QueryState? excludedSource = null)
    {
        if (sourceAlias is null)
        {
            return;
        }

        if (query.Source is { } source && !ReferenceEquals(source, excludedSource))
        {
            CollectRequiredColumns(source, sourceAlias, required);
        }

        var unqualified = query.Qualify && string.Equals(query.Alias, sourceAlias, StringComparison.OrdinalIgnoreCase);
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
            if (join.Source is { } joinedSource && !ReferenceEquals(joinedSource, excludedSource))
            {
                CollectRequiredColumns(joinedSource, sourceAlias, required);
            }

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

        foreach (var union in query.Unions ?? [])
        {
            CollectRequiredColumns(union.Query, sourceAlias, required);
        }

        foreach (var cte in query.Ctes ?? [])
        {
            CollectRequiredColumns(cte.Query, sourceAlias, required);
        }
    }

    private static void Collect(
        WherePredicate predicate, string alias, HashSet<string> required, bool unqualified)
    {
        switch (predicate)
        {
            case WhereRawPredicate:
                // Raw SQL can reference any column, including correlated outer columns.
                required.Add("*");
                break;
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
            case WhereSubqueryPredicate subquery:
                Collect(subquery.Column, alias, required, unqualified);
                CollectRequiredColumns(subquery.Query, alias, required);
                break;
            case WhereExistsPredicate exists:
                CollectRequiredColumns(exists.Query, alias, required);
                break;
        }
    }

    private static void Collect(
        SqlExpression expression, string alias, HashSet<string> required, bool unqualified)
    {
        if (expression.RawSql is not null)
        {
            required.Add("*");
        }

        Collect(expression.Column, alias, required, unqualified);
        if (expression.Arithmetic is { } arithmetic)
        {
            Collect(arithmetic, alias, required, unqualified);
        }

        if (expression.Subquery is { } subquery)
        {
            CollectRequiredColumns(subquery, alias, required);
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
        if (column is not null
            && (string.Equals(column.Alias, alias, StringComparison.OrdinalIgnoreCase) || (column.Alias is null && unqualified)))
        {
            required.Add(column.Name);
        }
    }
}
