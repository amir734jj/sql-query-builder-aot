using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Interfaces;
using SqlQueryBuilderAot.Models;

namespace SqlQueryBuilderAot.Utilities;

internal static class ModelCorrelation
{
    /// <summary>
    /// Parses an equality between two model properties into qualified column references.
    /// </summary>
    internal static (ColumnReference Left, ColumnReference Right) Parse<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TLeft,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TRight>(
        Expression<Func<TLeft, TRight, bool>> on, string leftAlias, string rightAlias, IQueryCache cache)
    {
        Guard.NotNull(on);
        if (on.Body is not BinaryExpression { NodeType: ExpressionType.Equal } equality
            || (equality.Method is not null && equality.Method.DeclaringType != typeof(string)))
        {
            throw new ArgumentException("Compare two direct model properties for equality.", nameof(on));
        }

        Expression left = equality.Left;
        Expression right = equality.Right;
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
