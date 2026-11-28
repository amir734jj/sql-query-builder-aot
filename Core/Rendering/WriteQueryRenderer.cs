using System.Text;

namespace SqlQueryBuilderAot;

internal static class WriteQueryRenderer
{
    internal static IBuiltQuery Insert(string table, IReadOnlyList<string> columns, IReadOnlyList<object?[]> rows,
        ISqlDialect dialect)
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

        return new BuiltQuery(sql.ToString(), parameters);
    }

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

    internal static IBuiltQuery Delete(string table, WhereTerm[] conditions, ISqlDialect dialect)
    {
        Guard.NotNull(dialect);
        return Finish(new StringBuilder("DELETE FROM ").Append(dialect.QuoteIdentifier(table)), [], table, conditions, dialect);
    }

    private static IBuiltQuery Finish(StringBuilder sql, List<QueryParameter> parameters, string table,
        WhereTerm[] conditions, ISqlDialect dialect)
    {
        var context = new QueryState(table, table, false, false, [], [], conditions, [], [], []);
        QueryRenderer.AppendClause(sql, parameters, context, " WHERE ", conditions, dialect);
        return new BuiltQuery(sql.ToString(), parameters);
    }
}
