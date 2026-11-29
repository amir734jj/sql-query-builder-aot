// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Rendering;

using System.Text;
using SqlQueryBuilderAot.Interfaces;
using SqlQueryBuilderAot.Models;
using SqlQueryBuilderAot.States;
using SqlQueryBuilderAot.Utilities;

/// <summary>Gets or sets the WriteQueryRenderer value.</summary>
internal static class WriteQueryRenderer
{
    /// <summary>
    /// Renders an INSERT statement, its parameters, and any supported RETURNING clause.
    /// </summary>
    /// <returns>The operation result.</returns>
    /// <param name="table">The table value.</param>
    /// <param name="columns">The columns value.</param>
    /// <param name="rows">The rows value.</param>
    /// <param name="returning">The returning value.</param>
    /// <param name="dialect">The dialect value.</param>
    internal static BuiltQuery Insert(
        string table,
        IReadOnlyList<string> columns,
        IReadOnlyList<object?[]> rows,
        IReadOnlyList<string> returning,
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

                AppendValue(sql, parameters, rows[index][valueIndex], dialect);
            }

            sql.Append(')');
        }

        AppendReturning(sql, returning, dialect, dialect is IInsertReturningDialect, "INSERT");

        return new BuiltQuery(sql.ToString(), parameters);
    }

    /// <summary>
    /// Renders an UPDATE statement and its parameters.
    /// </summary>
    /// <returns>The operation result.</returns>
    /// <param name="table">The table value.</param>
    /// <param name="assignments">The assignments value.</param>
    /// <param name="conditions">The conditions value.</param>
    /// <param name="returning">The returning columns.</param>
    /// <param name="dialect">The dialect value.</param>
    internal static BuiltQuery Update(
        string table,
        IReadOnlyList<(string Column, object? Value)> assignments,
        WhereTerm[] conditions,
        IReadOnlyList<string> returning,
        ISqlDialect dialect)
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
            AppendValue(sql, parameters, assignments[index].Value, dialect, assignments[index].Column);
        }

        return Finish(sql, parameters, table, conditions, returning, dialect, dialect is IUpdateReturningDialect, "UPDATE");
    }

    /// <summary>
    /// Renders a DELETE statement and its parameters.
    /// </summary>
    /// <returns>The operation result.</returns>
    /// <param name="table">The table value.</param>
    /// <param name="conditions">The conditions value.</param>
    /// <param name="returning">The returning columns.</param>
    /// <param name="dialect">The dialect value.</param>
    internal static BuiltQuery Delete(string table, WhereTerm[] conditions, IReadOnlyList<string> returning, ISqlDialect dialect)
    {
        Guard.NotNull(dialect);
        return Finish(
            new StringBuilder("DELETE FROM ").Append(dialect.QuoteIdentifier(table)),
            [],
            table,
            conditions,
            returning,
            dialect,
            dialect is IDeleteReturningDialect,
            "DELETE");
    }

    /// <summary>
    /// Appends write filters and returns the rendered statement and parameters.
    /// </summary>
    /// <param name="sql">The sql value.</param>
    /// <param name="parameters">The parameters value.</param>
    /// <param name="table">The table value.</param>
    /// <param name="conditions">The conditions value.</param>
    /// <param name="returning">The returning columns.</param>
    /// <param name="dialect">The dialect value.</param>
    /// <param name="supportsReturning">Whether the dialect supports this statement's RETURNING clause.</param>
    /// <param name="statement">The statement kind.</param>
    /// <returns>The operation result.</returns>
    private static BuiltQuery Finish(
        StringBuilder sql,
        List<QueryParameter> parameters,
        string table,
        WhereTerm[] conditions,
        IReadOnlyList<string> returning,
        ISqlDialect dialect,
        bool supportsReturning,
        string statement)
    {
        var context = new QueryState(table, table, false, false, [], [], conditions, [], [], []);
        QueryRenderer.AppendClause(sql, parameters, context, " WHERE ", conditions, dialect);
        AppendReturning(sql, returning, dialect, supportsReturning, statement);
        return new BuiltQuery(sql.ToString(), parameters);
    }

    private static void AppendValue(
        StringBuilder sql, List<QueryParameter> parameters, object? value, ISqlDialect dialect, string? column = null)
    {
        if (value is not JsonExpression expression)
        {
            QueryRenderer.AppendParameter(sql, parameters, value, dialect);
            return;
        }

        if (dialect is not IJsonWriteDialect jsonDialect)
        {
            throw new NotSupportedException("The SQL dialect does not support JSON writes.");
        }

        switch (expression)
        {
            case JsonExpression.Document document:
                jsonDialect.AppendJsonValue(sql, () => QueryRenderer.AppendParameter(sql, parameters, document.Text, dialect));
                break;
            case JsonExpression.SetPath update:
                jsonDialect.AppendJsonSet(
                    sql,
                    update.Path,
                    () =>
                    {
                        if (update.Source is not null)
                        {
                            AppendValue(sql, parameters, update.Source, dialect, column);
                        }
                        else
                        {
                            Guard.NotNullOrWhiteSpace(column);
                            sql.Append(dialect.QuoteIdentifier(column));
                        }
                    },
                    () => jsonDialect.AppendJsonValue(sql, () => QueryRenderer.AppendParameter(sql, parameters, update.Text, dialect)));
                break;
            default:
                throw new InvalidOperationException("Unknown JSON write expression.");
        }
    }

    private static void AppendReturning(
        StringBuilder sql, IReadOnlyList<string> returning, ISqlDialect dialect, bool supported, string statement)
    {
        if (returning.Count == 0)
        {
            return;
        }

        if (!supported)
        {
            throw new NotSupportedException($"The SQL dialect does not support {statement} RETURNING.");
        }

        sql.Append(" RETURNING ").AppendJoin(", ", returning.Select(dialect.QuoteIdentifier));
    }
}
