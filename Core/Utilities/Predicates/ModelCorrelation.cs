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
            || (equality.Method is not null && equality.Method.DeclaringType != typeof(string)))
        {
            throw new ArgumentException("Compare two direct model properties for equality.", nameof(on));
        }

        var left = equality.Left;
        var right = equality.Right;
        var leftMember = left is UnaryExpression { NodeType: ExpressionType.Convert, Method: null } conversion
            ? conversion.Operand
            : left;
        if (leftMember is MemberExpression { Expression: var owner } && owner == on.Parameters[1])
        {
            (left, right) = (right, left);
        }

        return (
            new ColumnReference(ModelMetadata<TLeft>.GetColumnName(left, on.Parameters[0], cache), leftAlias),
            new ColumnReference(ModelMetadata<TRight>.GetColumnName(right, on.Parameters[1], cache), rightAlias));
    }
}
