using System.Text;
using SqlQueryBuilderAot.Interfaces;
using SqlQueryBuilderAot.Models;
using SqlQueryBuilderAot.States;
using SqlQueryBuilderAot.Utilities;

namespace SqlQueryBuilderAot.Rendering;

internal static class WriteQueryRenderer
{
    /// <summary>
    /// Renders an INSERT statement, its parameters, and any supported RETURNING clause.
    /// </summary>
    internal static IBuiltQuery Insert(string table, IReadOnlyList<string> columns, IReadOnlyList<object?[]> rows,
        IReadOnlyList<string> returning, ISqlDialect dialect)
    {
        Guard.NotNull(dialect);
        var sql = new StringBuilder("INSERT INTO ").Append(dialect.QuoteIdentifier(table))
            .Append(" (").AppendJoin(", ", columns.Select(dialect.QuoteIdentifier)).Append(") VALUES ");
        var parameters = new List<QueryParameter>();
        for (var index = 0; index < rows.Count; index++)
        {
            if (index > 0)
            {
                sql.Append(", ");
            }

            sql.Append('(');
            for (var valueIndex = 0; valueIndex < rows[index].Length; valueIndex++)
            {
                if (valueIndex > 0)
                {
                    sql.Append(", ");
                }

                QueryRenderer.AppendParameter(sql, parameters, rows[index][valueIndex], dialect);
            }

            sql.Append(')');
        }

        if (returning.Count > 0)
        {
            if (dialect is not IInsertReturningDialect)
            {
                throw new NotSupportedException("The SQL dialect does not support INSERT RETURNING.");
            }

            sql.Append(" RETURNING ").AppendJoin(", ", returning.Select(dialect.QuoteIdentifier));
        }

        return new BuiltQuery(sql.ToString(), parameters);
    }

    /// <summary>
    /// Renders an UPDATE statement and its parameters.
    /// </summary>
    internal static IBuiltQuery Update(string table, IReadOnlyList<(string Column, object? Value)> assignments,
        WhereTerm[] conditions, ISqlDialect dialect)
    {
        Guard.NotNull(dialect);
        var sql = new StringBuilder("UPDATE ").Append(dialect.QuoteIdentifier(table)).Append(" SET ");
        var parameters = new List<QueryParameter>();
        for (var index = 0; index < assignments.Count; index++)
        {
            if (index > 0)
            {
                sql.Append(", ");
            }

            sql.Append(dialect.QuoteIdentifier(assignments[index].Column)).Append(" = ");
            QueryRenderer.AppendParameter(sql, parameters, assignments[index].Value, dialect);
        }

        return Finish(sql, parameters, table, conditions, dialect);
    }

    /// <summary>
    /// Renders a DELETE statement and its parameters.
    /// </summary>
    internal static IBuiltQuery Delete(string table, WhereTerm[] conditions, ISqlDialect dialect)
    {
        Guard.NotNull(dialect);
        return Finish(new StringBuilder("DELETE FROM ").Append(dialect.QuoteIdentifier(table)), [], table, conditions, dialect);
    }

    /// <summary>
    /// Appends write filters and returns the rendered statement and parameters.
    /// </summary>
    private static IBuiltQuery Finish(StringBuilder sql, List<QueryParameter> parameters, string table,
        WhereTerm[] conditions, ISqlDialect dialect)
    {
        var context = new QueryState(table, table, false, false, [], [], conditions, [], [], []);
        QueryRenderer.AppendClause(sql, parameters, context, " WHERE ", conditions, dialect);
        return new BuiltQuery(sql.ToString(), parameters);
    }
}
