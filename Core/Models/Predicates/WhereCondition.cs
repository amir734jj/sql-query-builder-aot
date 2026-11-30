// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Models.Predicates;

using System.Collections;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Models.Expressions;
using SqlQueryBuilderAot.Models.Schema;
using SqlQueryBuilderAot.Utilities.Validation;

/// <summary>Gets or sets the WhereCondition value.</summary>
/// <param name="Expression">The expression value.</param>
/// <param name="Operator">The operator value.</param>
/// <param name="Keyword">The keyword value.</param>
/// <param name="Values">The values value.</param>
internal sealed record WhereCondition(SqlExpression Expression, WhereOperator Operator, string Keyword, object[] Values) : WherePredicate
{
    /// <summary>
    /// Validates a comparison and creates its SQL condition and values.
    /// </summary>
    /// <returns>The operation result.</returns>
    /// <param name="column">The column value.</param>
    /// <param name="operator">The operator value.</param>
    /// <param name="value">The value value.</param>
    /// <param name="upperBound">The upper bound value.</param>
    internal static WhereCondition Create(ColumnReference column, WhereOperator @operator, object? value, object? upperBound)
    {
        return Create(new SqlExpression(column), @operator, value, upperBound);
    }

    /// <summary>Creates a condition comparing a translated expression.</summary>
    /// <param name="arithmetic">The translated expression.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The value to compare.</param>
    /// <param name="upperBound">The optional upper bound.</param>
    /// <returns>The validated condition.</returns>
    internal static WhereCondition Create(ArithmeticExpression arithmetic, WhereOperator @operator, object? value, object? upperBound)
    {
        return Create(new SqlExpression(null, Arithmetic: arithmetic), @operator, value, upperBound);
    }

    /// <summary>
    /// Validates a comparison and creates its SQL condition and values.
    /// </summary>
    /// <returns>The operation result.</returns>
    /// <param name="expression">The expression value.</param>
    /// <param name="operator">The operator value.</param>
    /// <param name="value">The value value.</param>
    /// <param name="upperBound">The upper bound value.</param>
    internal static WhereCondition Create(SqlExpression expression, WhereOperator @operator, object? value, object? upperBound)
    {
        if (expression.Column is not null)
        {
            Guard.NotNullOrWhiteSpace(expression.Column.Name);
        }

        value = value is DBNull ? null : value;
        var keyword = @operator switch
        {
            WhereOperator.Equal => value is null ? "IS NULL" : "=",
            WhereOperator.NotEqual => value is null ? "IS NOT NULL" : "<>",
            WhereOperator.GreaterThan => ">",
            WhereOperator.GreaterThanOrEqual => ">=",
            WhereOperator.LessThan => "<",
            WhereOperator.LessThanOrEqual => "<=",
            WhereOperator.Like => "LIKE",
            WhereOperator.In => "IN",
            WhereOperator.Between => "BETWEEN",
            WhereOperator.IsNull => "IS NULL",
            WhereOperator.IsNotNull => "IS NOT NULL",
            _ => throw new ArgumentOutOfRangeException(nameof(@operator), @operator, "Unknown WHERE operator."),
        };
        if (@operator != WhereOperator.Between && upperBound is not null)
        {
            throw new ArgumentException("An upper bound is only supported for Between.", nameof(upperBound));
        }

        object[] values;
        if (@operator is WhereOperator.IsNull or WhereOperator.IsNotNull)
        {
            if (value is not null)
            {
                throw new ArgumentException("Null checks do not accept a value.", nameof(value));
            }

            values = [];
        }
        else if (@operator == WhereOperator.In)
        {
            if (value is not IEnumerable sequence || value is string)
            {
                throw new ArgumentException("In requires a non-empty collection of non-null values.", nameof(value));
            }

            var items = new List<object>();
            foreach (var item in sequence)
            {
                if (item is null or DBNull)
                {
                    throw new ArgumentException("In does not accept null elements.", nameof(value));
                }

                items.Add(item);
            }

            if (items.Count == 0)
            {
                throw new ArgumentException("In requires at least one value.", nameof(value));
            }

            values = items.ToArray();
        }
        else if (@operator == WhereOperator.Between)
        {
            upperBound = upperBound is DBNull ? null : upperBound;
            Guard.NotNull(value);
            Guard.NotNull(upperBound);
            values = [value, upperBound];
        }
        else if (value is null)
        {
            if (@operator is not (WhereOperator.Equal or WhereOperator.NotEqual))
            {
                throw new ArgumentNullException(nameof(value), "This operator requires a non-null value.");
            }

            values = [];
        }
        else
        {
            if (@operator == WhereOperator.Like && value is not string)
            {
                throw new ArgumentException("Like requires a string pattern.", nameof(value));
            }

            values = [value];
        }

        return new WhereCondition(expression, @operator, keyword, values);
    }
}
