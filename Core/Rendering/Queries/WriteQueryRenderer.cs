// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Rendering.Queries;

using System.Text;
using SqlQueryBuilderAot.Interfaces.Dialects;
using SqlQueryBuilderAot.Interfaces.Dialects.Json;
using SqlQueryBuilderAot.Interfaces.Dialects.Returning;
using SqlQueryBuilderAot.Interfaces.Dialects.Syntax;
using SqlQueryBuilderAot.Models.Expressions;
using SqlQueryBuilderAot.Models.Inserts;
using SqlQueryBuilderAot.Models.Output;
using SqlQueryBuilderAot.Models.Predicates;
using SqlQueryBuilderAot.Models.Schema;
using SqlQueryBuilderAot.States.Queries;
using SqlQueryBuilderAot.Utilities.Formatting;
using SqlQueryBuilderAot.Utilities.Validation;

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
    /// <param name="conflict">The optional conflict action.</param>
    /// <param name="dialect">The dialect value.</param>
    internal static BuiltQuery Insert(
        TableName table,
        IReadOnlyList<string> columns,
        IReadOnlyList<object?[]> rows,
        IReadOnlyList<string> returning,
        InsertConflictClause? conflict,
        ISqlDialect dialect)
    {
        Guard.NotNull(dialect);
        var sql = new StringBuilder("INSERT INTO ").Append(table.Quote(dialect));
        if (dialect is IDialectCapabilities { RequiresUpsertTargetAlias: true }
            && SqlIdentifier.ColumnComparer(dialect).Equals(table.Name, "excluded")
            && conflict is { Action: InsertConflictAction.Update }
            && conflict.Assignments.Any(assignment => assignment.FromInserted))
        {
            sql.Append(" AS ").Append(dialect.QuoteIdentifier("upsert_target"));
        }

        sql.Append(" (").AppendJoin(", ", columns.Select(dialect.QuoteIdentifier)).Append(") VALUES ");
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

        if (conflict is not null)
        {
            AppendConflict(sql, parameters, conflict, dialect);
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
        TableName table,
        IReadOnlyList<(string Column, object? Value)> assignments,
        WhereTerm[] conditions,
        IReadOnlyList<string> returning,
        ISqlDialect dialect)
    {
        Guard.NotNull(dialect);
        var sql = new StringBuilder("UPDATE ").Append(table.Quote(dialect)).Append(" SET ");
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
    internal static BuiltQuery Delete(TableName table, WhereTerm[] conditions, IReadOnlyList<string> returning, ISqlDialect dialect)
    {
        Guard.NotNull(dialect);
        return Finish(
            new StringBuilder("DELETE FROM ").Append(table.Quote(dialect)),
            [],
            table,
            conditions,
            returning,
            dialect,
            dialect is IDeleteReturningDialect,
            "DELETE");
    }

    private static void AppendConflict(
        StringBuilder sql, List<QueryParameter> parameters, InsertConflictClause conflict, ISqlDialect dialect)
    {
        var capabilities = dialect as IDialectCapabilities;
        if (capabilities?.InsertConflictSyntax == InsertConflictSyntax.None)
        {
            throw new NotSupportedException("The SQL dialect does not support insert conflict handling.");
        }

        var duplicateKey = capabilities?.InsertConflictSyntax == InsertConflictSyntax.OnDuplicateKey;
        if (duplicateKey)
        {
            if (conflict.Columns is not null)
            {
                throw new NotSupportedException(
                    "This SQL dialect cannot represent a targeted ON CONFLICT action; use ON DUPLICATE KEY UPDATE.");
            }

            if (conflict.Action != InsertConflictAction.Update)
            {
                throw new NotSupportedException("This SQL dialect does not support DO NOTHING for duplicate-key inserts.");
            }

            sql.Append(" ON DUPLICATE KEY UPDATE ");
        }
        else
        {
            if (conflict.Columns is null
                || (conflict.Action == InsertConflictAction.Update && conflict.Columns.Length == 0))
            {
                throw new NotSupportedException(
                    "This SQL dialect requires a targeted ON CONFLICT clause for insert updates.");
            }

            sql.Append(" ON CONFLICT");
            if (conflict.Columns is { Length: > 0 } columns)
            {
                sql.Append(" (").AppendJoin(", ", columns.Select(dialect.QuoteIdentifier)).Append(')');
            }

            if (conflict.Action == InsertConflictAction.Nothing)
            {
                sql.Append(" DO NOTHING");
                return;
            }

            sql.Append(" DO UPDATE SET ");
        }

        for (var index = 0; index < conflict.Assignments.Length; index++)
        {
            if (index > 0)
            {
                sql.Append(", ");
            }

            var assignment = conflict.Assignments[index];
            var column = dialect.QuoteIdentifier(assignment.Column);
            sql.Append(column).Append(" = ");
            if (!assignment.FromInserted)
            {
                AppendValue(sql, parameters, assignment.Value, dialect);
            }
            else if (capabilities?.UpsertUsesValuesReference == true)
            {
                sql.Append("VALUES(").Append(column).Append(')');
            }
            else
            {
                sql.Append("excluded.").Append(column);
            }
        }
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
        TableName table,
        WhereTerm[] conditions,
        IReadOnlyList<string> returning,
        ISqlDialect dialect,
        bool supportsReturning,
        string statement)
    {
        var context = new QueryState(table, table.Name, false, false, [], [], conditions, [], [], []);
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
