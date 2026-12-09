// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Utilities.Predicates;

using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Interfaces.Caching;
using SqlQueryBuilderAot.Models.Schema;
using SqlQueryBuilderAot.Utilities.Metadata;
using SqlQueryBuilderAot.Utilities.Validation;

/// <summary>Gets or sets the ModelCorrelation value.</summary>
internal static class ModelCorrelation
{
    /// <summary>
    /// Parses an equality between two model properties into qualified column references.
    /// </summary>
    /// <returns>The operation result.</returns>
    /// <param name="on">The on value.</param>
    /// <param name="leftAlias">The left alias value.</param>
    /// <param name="rightAlias">The right alias value.</param>
    /// <param name="cache">The cache value.</param>
    /// <typeparam name="TLeft">The tleft type.</typeparam>
    /// <typeparam name="TRight">The tright type.</typeparam>
    internal static (ColumnReference Left, ColumnReference Right) Parse<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TLeft,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TRight>(
        Expression<Func<TLeft, TRight, bool>> on, string leftAlias, string rightAlias, IMetadataCache cache)
    {
        Guard.NotNull(on);
        if (on.Body is not BinaryExpression { NodeType: ExpressionType.Equal } equality
            || (equality.Method is not null
                && equality.Method.DeclaringType != typeof(string)
                && equality.Method.DeclaringType != typeof(Guid)))
        {
            throw new ArgumentException("Compare two direct model properties for equality.", nameof(on));
        }

        var left = PredicateParser.Unwrap(equality.Left);
        var right = PredicateParser.Unwrap(equality.Right);
        var leftIsLeftParameter = IsPropertyOf(left, on.Parameters[0]);
        var leftIsRightParameter = IsPropertyOf(left, on.Parameters[1]);
        var rightIsLeftParameter = IsPropertyOf(right, on.Parameters[0]);
        var rightIsRightParameter = IsPropertyOf(right, on.Parameters[1]);

        if (leftIsRightParameter && rightIsLeftParameter)
        {
            (left, right) = (right, left);
        }
        else if (!leftIsLeftParameter || !rightIsRightParameter)
        {
            throw new ArgumentException("Compare two direct model properties for equality.", nameof(on));
        }

        return (
            new ColumnReference(ModelMetadata<TLeft>.GetColumnName(left, on.Parameters[0], cache), leftAlias),
            new ColumnReference(ModelMetadata<TRight>.GetColumnName(right, on.Parameters[1], cache), rightAlias));
    }

    private static bool IsPropertyOf(Expression expression, ParameterExpression parameter) =>
        expression is MemberExpression
        {
            Expression: ParameterExpression owner,
            Member: System.Reflection.PropertyInfo,
        }
        && owner == parameter;
}
