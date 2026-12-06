// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Rendering.Caching;

using System.Globalization;
using System.Text;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Dialects;
using SqlQueryBuilderAot.Models.Expressions;
using SqlQueryBuilderAot.Models.Inserts;
using SqlQueryBuilderAot.Models.Predicates;
using SqlQueryBuilderAot.Models.Schema;
using SqlQueryBuilderAot.States.Queries;
using SqlQueryBuilderAot.States.Schema;
using SqlQueryBuilderAot.Utilities.Json;

/// <summary>Builds a collision-free query shape and collects values in rendering order.</summary>
internal sealed class QueryCacheKey
{
    private readonly StringBuilder key = new();

    private readonly string dialect;

    /// <summary>Initializes a new instance of the <see cref="QueryCacheKey"/> class.</summary>
    /// <param name="dialect">The built-in dialect identifier.</param>
    /// <param name="kind">The statement kind.</param>
    internal QueryCacheKey(string dialect, string kind)
    {
        this.dialect = dialect;
        this.Add("sql-query-builder");
        this.Add(dialect);
        this.Add(kind);
    }

    /// <summary>Gets the serialized query shape.</summary>
    internal string Key => this.key.ToString();

    /// <summary>Gets the current parameter values in SQL order.</summary>
    internal List<object?> Values { get; } = [];

    /// <summary>Appends a DROP statement's identifiers and options.</summary>
    /// <param name="target">The table or index being dropped.</param>
    /// <param name="table">The optional index owner.</param>
    /// <param name="ifExists">Whether the object may be absent.</param>
    internal void DropObject(TableName target, TableName? table, bool ifExists)
    {
        this.Add(target);
        this.Add(table);
        this.Add(ifExists);
    }

    /// <summary>Appends an index definition, including its literal predicate.</summary>
    /// <param name="index">The validated index definition.</param>
    /// <param name="dialect">The literal-formatting dialect.</param>
    internal void CreateIndex(CreateIndexQueryState index, ISqlDialect dialect)
    {
        this.Add(index.Name);
        this.Add(index.Table);
        this.Add(index.Unique);
        this.Add(index.IfNotExists);
        this.Add(index.Columns.Count);
        foreach (var column in index.Columns)
        {
            this.Add(column.Name);
            this.Add((int)column.Direction);
        }

        this.Add(index.Conditions.Count);
        foreach (var (or, condition) in index.Conditions)
        {
            this.Add(or);
            this.Add(condition.Expression.Column!.Name);
            this.Add(condition.Keyword);
            this.Strings(condition.Values.Select(dialect.FormatLiteral).ToArray());
        }
    }

    /// <summary>Appends a SELECT shape and its parameter values.</summary>
    /// <param name="query">The query snapshot.</param>
    internal void Select(QueryState query)
    {
        var ctes = query.Ctes ?? [];
        this.Add(ctes.Length);
        foreach (var cte in ctes)
        {
            this.Add(cte.Name);
            this.Add(cte.Recursive);
            this.Select(cte.Query);
        }

        this.Add(query.Table);
        this.Add(query.Alias);
        this.Add(query.Qualify);
        this.Add(query.Distinct);
        this.Add(query.Columns.Length);
        foreach (var column in query.Columns)
        {
            this.Expression(column);
        }

        this.Add(query.Source is not null);
        if (query.Source is not null)
        {
            this.Select(query.Source);
        }

        this.Add(query.Joins.Length);
        foreach (var join in query.Joins)
        {
            this.Add(join.Keyword);
            this.Add(join.Table);
            this.Add(join.Alias);
            this.Column(join.Left);
            this.Column(join.Right);
            this.Add(join.Source is not null);
            if (join.Source is not null)
            {
                this.Select(join.Source);
            }

            this.Add(join.On is not null);
            if (join.On is { } on)
            {
                this.Terms([new WhereTerm(false, on)]);
            }
        }

        this.Terms(query.Conditions);
        this.Add(query.GroupBy.Length);
        foreach (var column in query.GroupBy)
        {
            this.Column(column);
        }

        this.Terms(query.Having);
        var unions = query.Unions ?? [];
        this.Add(unions.Length);
        foreach (var union in unions)
        {
            this.Add(union.All);
            this.Select(union.Query);
        }

        this.Add(query.OrderBy.Length);
        foreach (var (expression, direction) in query.OrderBy)
        {
            this.Expression(expression);
            this.Add(direction);
        }

        this.Add(query.Limit is not null);
        if (query.Limit is { } limit)
        {
            this.Values.Add(limit);
        }

        this.Add(query.Offset is not null);
        if (query.Offset is { } offset)
        {
            this.Values.Add(offset);
        }
    }

    /// <summary>Appends an INSERT shape and its parameter values.</summary>
    /// <param name="table">The target table.</param>
    /// <param name="columns">The target columns.</param>
    /// <param name="rows">The parameter rows.</param>
    /// <param name="returning">The returning columns.</param>
    /// <param name="conflict">The optional conflict action.</param>
    internal void Insert(
        TableName table, IReadOnlyList<string> columns, IReadOnlyList<object?[]> rows, IReadOnlyList<string> returning, InsertConflictClause? conflict)
    {
        this.Add(table);
        this.Strings(columns);
        this.Add(rows.Count);
        foreach (var row in rows)
        {
            this.Add(row.Length);
            foreach (var value in row)
            {
                this.WriteValue(value);
            }
        }

        this.Strings(returning);
        this.Add(conflict is not null);
        if (conflict is not null)
        {
            this.Add(conflict.Columns is not null);
            if (conflict.Columns is not null)
            {
                this.Strings(conflict.Columns);
            }

            this.Add((int)conflict.Action);
            this.Add(conflict.Assignments.Length);
            foreach (var assignment in conflict.Assignments)
            {
                this.Add(assignment.Column);
                this.Add(assignment.FromInserted);
                if (!assignment.FromInserted)
                {
                    this.WriteValue(assignment.Value);
                }
            }
        }
    }

    /// <summary>Appends an UPDATE shape and its parameter values.</summary>
    /// <param name="table">The target table.</param>
    /// <param name="assignments">The column assignments.</param>
    /// <param name="conditions">The filter conditions.</param>
    /// <param name="returning">The returning columns.</param>
    internal void Update(
        TableName table, IReadOnlyList<(string Column, object? Value)> assignments, WhereTerm[] conditions, IReadOnlyList<string> returning)
    {
        this.Add(table);
        this.Add(assignments.Count);
        foreach (var (column, value) in assignments)
        {
            this.Add(column);
            this.WriteValue(value);
        }

        this.Terms(conditions);
        this.Strings(returning);
    }

    /// <summary>Appends a DELETE shape and its parameter values.</summary>
    /// <param name="table">The target table.</param>
    /// <param name="conditions">The filter conditions.</param>
    /// <param name="returning">The returning columns.</param>
    internal void Delete(TableName table, WhereTerm[] conditions, IReadOnlyList<string> returning)
    {
        this.Add(table);
        this.Terms(conditions);
        this.Strings(returning);
    }

    /// <summary>Appends a CREATE TABLE shape, including literal defaults.</summary>
    /// <param name="table">The validated table definition.</param>
    /// <param name="dialect">The dialect used to format defaults.</param>
    internal void CreateTable(CreateTableQueryState table, ISqlDialect dialect)
    {
        this.Add(table.Table);
        this.Add(table.IfNotExists);
        this.Add(table.Columns.Count);
        foreach (var column in table.Columns)
        {
            // Preserve dialect validation order before formatting a column's default.
            dialect.GetColumnType(column.Type, column.Length, column.Precision, column.Scale);
            this.Definition(column, dialect);
        }

        this.Strings(table.PrimaryKey);
        this.Add(table.GeneratedKey);
        this.Add(table.UniqueConstraints.Count);
        foreach (var columns in table.UniqueConstraints)
        {
            this.Strings(columns);
        }

        this.Add(table.ForeignKeys.Count);
        foreach (var foreignKey in table.ForeignKeys)
        {
            this.Strings(foreignKey.Columns);
            this.Add(foreignKey.Table);
            this.Strings(foreignKey.ReferencedColumns);
        }
    }

    /// <summary>Appends a schema operation, including literal defaults and CHECK values.</summary>
    /// <param name="table">The schema snapshot.</param>
    /// <param name="dialect">The literal-formatting dialect.</param>
    internal void AlterTable(AlterTableQueryState table, ISqlDialect dialect)
    {
        this.Add(table.Table);
        switch (table.Action)
        {
            case AlterTableAction.ColumnChange change:
                this.Add(change.Add ? "add-column" : "change-column");
                this.Definition(change.Column, dialect);
                break;
            case AlterTableAction.TypeChange type:
                this.Add("column-type");
                this.Definition(type.Column, dialect);
                break;
            case AlterTableAction.NullabilityChange nullable:
                this.Add("nullable");
                this.Add(nullable.Name);
                this.Add(nullable.Nullable);
                break;
            case AlterTableAction.DropColumn drop:
                this.Add("drop-column");
                this.Add(drop.Name);
                break;
            case AlterTableAction.RenameColumn rename:
                this.Add("rename-column");
                this.Add(rename.Name);
                this.Add(rename.NewName);
                break;
            case AlterTableAction.RenameTable rename:
                this.Add("rename-table");
                this.Add(rename.Name);
                break;
            case AlterTableAction.KeyConstraint key:
                this.Add("key");
                this.Add(key.Name);
                this.Add((int)key.Type);
                this.Strings(key.Columns);
                break;
            case AlterTableAction.ForeignKeyConstraint foreign:
                this.Add("foreign-key");
                this.Add(foreign.Name);
                this.Strings(foreign.Key.Columns);
                this.Add(foreign.Key.Table);
                this.Strings(foreign.Key.ReferencedColumns);
                break;
            case AlterTableAction.CheckConstraint check:
                this.Add("check");
                this.Add(check.Name);
                this.Add(check.Condition.Expression.Column!.Name);
                this.Add(check.Condition.Keyword);
                this.Strings(check.Condition.Values.Select(dialect.FormatLiteral).ToArray());
                break;
            case AlterTableAction.DropConstraint drop:
                this.Add("drop-constraint");
                this.Add(drop.Name);
                this.Add((int)drop.Type);
                break;
            default:
                throw new NotSupportedException("Unknown ALTER TABLE operation.");
        }
    }

    private void Add(TableName? table)
    {
        this.Add(table?.Name);
        this.Add(table?.Schema);
    }

    private void Definition(ColumnDefinition column, ISqlDialect dialect)
    {
        this.Add(column.Name);
        this.Add((int)column.Type);
        this.Add(column.Nullable);
        this.Add(column.Length);
        this.Add(column.Precision);
        this.Add(column.Scale);
        this.Add(column.HasDefault);
        if (column.HasDefault)
        {
            this.Add(dialect.FormatLiteral(column.DefaultValue));
        }
    }

    private void WriteValue(object? value)
    {
        switch (value)
        {
            case JsonExpression.Document document:
                this.Add("json-document");
                this.Values.Add(document.Text);
                break;
            case JsonExpression.SetPath update:
                this.Add("json-path-update");
                this.Add(update.Path);
                if (update.Source is not null)
                {
                    this.WriteValue(update.Source);
                }
                else
                {
                    this.Add("original-column");
                }

                this.Values.Add(update.Text);
                break;
            default:
                this.Add("parameter");
                this.Values.Add(value);
                break;
        }
    }

    private void Expression(SqlExpression expression)
    {
        this.Add(expression.Alias);
        if (expression.Subquery is not null)
        {
            this.Add("subquery");
            this.Select(expression.Subquery);
        }
        else if (expression.RawSql is { } rawSql)
        {
            this.Add("raw-sql");
            this.Add(rawSql.Template);
            RawSqlFragment.VisitParameters(rawSql, index => this.Values.Add(rawSql.Values[index]));
        }
        else if (expression.Arithmetic is not null)
        {
            this.Add("arithmetic");
            this.Arithmetic(expression.Arithmetic);
        }
        else
        {
            this.Add("column");
            this.BasicExpression(expression);
        }
    }

    private void BasicExpression(SqlExpression expression)
    {
        this.Column(expression.Column);
        this.Add(expression.JsonPath);
        this.Add(expression.Aggregate is null ? null : ((int)expression.Aggregate.Value).ToString(CultureInfo.InvariantCulture));
        this.Add(expression.IsWildcard ? "wildcard" : null);
    }

    private void Arithmetic(ArithmeticExpression expression)
    {
        switch (expression)
        {
            case ArithmeticColumn column:
                this.Add("column");
                this.Column(column.Column);
                break;
            case ArithmeticValue value:
                this.Add("value");
                this.Values.Add(value.Value);
                break;
            case ArithmeticBinary binary:
                this.Add("binary");
                this.Add(binary.Operator);
                this.Arithmetic(binary.Left);
                this.Arithmetic(binary.Right);
                break;
            case ArithmeticUnary unary:
                this.Add("unary");
                this.Add(unary.Operator);
                this.Arithmetic(unary.Operand);
                break;
            case ArithmeticCast cast:
                this.Add("cast");
                this.Add((int)cast.Type);
                this.Arithmetic(cast.Operand);
                break;
            case ArithmeticFunction function:
                this.Add("function");
                this.Add(function.Name);
                this.Add(function.Arguments.Length);
                var argumentValueStarts = new int[function.Arguments.Length];
                IEnumerable<int> argumentOrder = Enumerable.Range(0, function.Arguments.Length);
                if (this.dialect is "mysql" or "mariadb"
                    && function.Name.StartsWith("STR_CONTAINS", StringComparison.Ordinal))
                {
                    argumentOrder = [1, 0];
                }

                foreach (var index in argumentOrder)
                {
                    argumentValueStarts[index] = this.Values.Count;
                    this.Arithmetic(function.Arguments[index]);
                }

                if (this.dialect == "sqlite" && function.Name is "NUM_FLOOR" or "NUM_CEILING" or "NUM_TRUNCATE" or "BIT_XOR_32" or "BIT_XOR_64")
                {
                    var argumentValues = this.Values.Skip(argumentValueStarts[0]).ToArray();
                    var repeats = function.Name == "NUM_TRUNCATE" ? 3 : function.Name.StartsWith("NUM_", StringComparison.Ordinal) ? 5 : 1;
                    for (var index = 0; index < repeats; index++)
                    {
                        this.Values.AddRange(argumentValues);
                    }
                }
                else if (function.Name.StartsWith("STR_STARTS_WITH", StringComparison.Ordinal)
                    || function.Name.StartsWith("STR_ENDS_WITH", StringComparison.Ordinal))
                {
                    var repeats = 1;
                    if (this.dialect == "sqlite"
                        && function.Name.StartsWith("STR_ENDS_WITH", StringComparison.Ordinal))
                    {
                        repeats = 2;
                    }

                    var argumentValues = this.Values.Skip(argumentValueStarts[1]).ToArray();
                    for (var index = 0; index < repeats; index++)
                    {
                        this.Values.AddRange(argumentValues);
                    }
                }
                else if (this.dialect == "postgresql" && function.Name is "NUM_MIN" or "NUM_MAX")
                {
                    var originalValues = this.Values.ToArray();
                    for (var index = 0; index < function.Arguments.Length; index++)
                    {
                        var end = index + 1 < function.Arguments.Length
                            ? argumentValueStarts[index + 1]
                            : originalValues.Length;
                        this.Values.AddRange(originalValues.Skip(argumentValueStarts[index])
                            .Take(end - argumentValueStarts[index]));
                    }
                }
                else if (this.dialect == "sqlite"
                    && (function.Name.StartsWith("DATEADD_MONTHS_", StringComparison.Ordinal)
                        || function.Name.StartsWith("DATEADD_YEARS_", StringComparison.Ordinal)))
                {
                    this.Values.AddRange(this.Values.Skip(argumentValueStarts[1]).ToArray());
                }

                break;
            case ArithmeticCoalesce coalesce:
                this.Add("coalesce");
                this.Arithmetic(coalesce.Left);
                this.Arithmetic(coalesce.Right);
                break;
            case ArithmeticConditional conditional:
                this.Add("conditional");
                this.Arithmetic(conditional.Test);
                this.Arithmetic(conditional.IfTrue);
                this.Arithmetic(conditional.IfFalse);
                break;
            default:
                throw new InvalidOperationException("Unknown arithmetic expression.");
        }
    }

    private void Terms(WhereTerm[] terms)
    {
        this.Add(terms.Length);
        foreach (var term in terms)
        {
            this.Add(term.IsOr);
            switch (term.Predicate)
            {
                case WhereNegatedPredicate negated:
                    this.Add("not");
                    this.Terms([new WhereTerm(false, negated.Predicate)]);
                    break;
                case WhereRawPredicate raw:
                    this.Add("raw-sql");
                    this.Add(raw.Fragment.Template);
                    RawSqlFragment.VisitParameters(raw.Fragment, index => this.Values.Add(raw.Fragment.Values[index]));
                    break;
                case WhereExpressionComparison comparison:
                    this.Add("expression-comparison");
                    this.Arithmetic(comparison.Left);
                    this.Add(comparison.Keyword);
                    this.Arithmetic(comparison.Right);
                    break;
                case WherePredicateGroup group:
                    this.Add("group");
                    this.Terms(group.Terms);
                    break;
                case WhereExistsPredicate exists:
                    this.Add("exists");
                    this.Add(exists.Negated);
                    this.Select(exists.Query);
                    break;
                case WhereColumnsPredicate columns:
                    this.Add("columns");
                    this.Column(columns.Left);
                    this.Add(columns.Keyword);
                    this.Column(columns.Right);
                    break;
                case WhereSubqueryPredicate subquery:
                    this.Add("subquery");
                    this.Column(subquery.Column);
                    this.Add(subquery.Keyword);
                    this.Select(subquery.Query);
                    break;
                case WhereCondition condition:
                    this.Add("condition");
                    if (condition.Expression.Arithmetic is { } arithmetic)
                    {
                        this.Add("arithmetic");
                        this.Arithmetic(arithmetic);
                    }
                    else
                    {
                        this.BasicExpression(condition.Expression);
                    }

                    this.Add((int)condition.Operator);
                    this.Add(condition.Keyword);
                    if (condition.Expression.Arithmetic is ArithmeticFunction { IsBoolean: true }
                        && condition is { Operator: WhereOperator.Equal, Values: [true] })
                    {
                        this.Add(0);
                    }
                    else
                    {
                        this.Add(condition.Values.Length);
                        if (this.dialect == "sqlite" && condition.Expression.Arithmetic is not null)
                        {
                            foreach (var value in condition.Values)
                            {
                                this.Add(value is decimal);
                            }
                        }

                        this.Values.AddRange(condition.Values);
                    }

                    break;
                default:
                    throw new InvalidOperationException("Unknown WHERE predicate.");
            }
        }
    }

    private void Column(ColumnReference? column)
    {
        this.Add(column is not null);
        if (column is not null)
        {
            this.Add(column.Name);
            this.Add(column.Alias);
        }
    }

    private void Strings(IReadOnlyList<string> strings)
    {
        this.Add(strings.Count);
        foreach (var value in strings)
        {
            this.Add(value);
        }
    }

    private void Add(bool value) => this.key.Append(value ? "1:1" : "1:0");

    private void Add(int value) => this.Add(value.ToString(CultureInfo.InvariantCulture));

    private void Add(int? value)
    {
        if (value.HasValue)
        {
            this.Add(value.Value);
        }
        else
        {
            this.Add((string?)null);
        }
    }

    private void Add(string? value)
    {
        if (value is null)
        {
            this.key.Append("-1:");
        }
        else
        {
            this.key.Append(value.Length).Append(':').Append(value);
        }
    }
}