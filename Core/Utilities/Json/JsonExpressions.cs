// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Utilities.Json;

using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Dialects;
using SqlQueryBuilderAot.Interfaces.Dialects.Json;
using SqlQueryBuilderAot.Models.Expressions;
using SqlQueryBuilderAot.Models.Predicates;
using SqlQueryBuilderAot.Models.Schema;
using SqlQueryBuilderAot.Utilities.Validation;

/// <summary>Validates shared JSON projection, predicate, and write requirements.</summary>
internal static class JsonExpressions
{
    /// <summary>Creates a validated JSON text expression.</summary>
    /// <param name="column">The mapped or name-based JSON column.</param>
    /// <param name="path">The portable JSON path.</param>
    /// <param name="dialect">The SQL dialect.</param>
    /// <param name="alias">An optional output alias.</param>
    /// <returns>The immutable expression.</returns>
    internal static SqlExpression Text(ColumnReference column, string path, ISqlDialect dialect, string? alias = null)
    {
        Guard.NotNullOrWhiteSpace(column.Name, "column");
        JsonPath.Parse(path);
        if (alias is not null)
        {
            Guard.NotNullOrWhiteSpace(alias);
        }

        if (dialect is not IJsonTextDialect)
        {
            throw new NotSupportedException("The SQL dialect does not support JSON text extraction.");
        }

        return new SqlExpression(column, Alias: alias, JsonPath: path);
    }

    /// <summary>Creates a JSON text predicate with string comparison values.</summary>
    /// <param name="column">The JSON column.</param>
    /// <param name="path">The portable JSON path.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The string value, string collection, or lower bound.</param>
    /// <param name="upperBound">The upper string bound.</param>
    /// <param name="dialect">The SQL dialect.</param>
    /// <returns>The validated predicate and its snapshotted values.</returns>
    internal static WhereCondition Condition(
        ColumnReference column, string path, WhereOperator @operator, object? value, object? upperBound, ISqlDialect dialect)
    {
        var condition = WhereCondition.Create(Text(column, path, dialect), @operator, value, upperBound);
        for (var index = 0; index < condition.Values.Length; index++)
        {
            if (condition.Values[index] is not string)
            {
                throw new ArgumentException(
                    "JSON text comparisons require string values; numbers and booleans can be compared as their text representations.",
                    index == 1 && @operator == WhereOperator.Between ? nameof(upperBound) : nameof(value));
            }
        }

        return condition;
    }

    /// <summary>Validates write capability and nonempty serialized JSON text, when non-null.</summary>
    /// <param name="json">The serialized JSON text; null means SQL NULL for whole-document writes.</param>
    /// <param name="dialect">The SQL dialect.</param>
    internal static void ValidateWrite(string? json, ISqlDialect dialect)
    {
        if (json is not null)
        {
            Guard.NotNullOrWhiteSpace(json);
        }

        if (dialect is not IJsonWriteDialect)
        {
            throw new NotSupportedException("The SQL dialect does not support JSON writes.");
        }
    }
}
