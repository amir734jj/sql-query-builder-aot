// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Utilities.Expressions;

using System.Linq.Expressions;
using System.Reflection;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Interfaces.Caching;
using SqlQueryBuilderAot.Interfaces.Dialects;
using SqlQueryBuilderAot.Models.Expressions;
using SqlQueryBuilderAot.Models.Schema;
using SqlQueryBuilderAot.Utilities.Metadata;

/// <summary>Gets or sets the ProjectionParser value.</summary>
/// <typeparam name="T">The t type.</typeparam>
internal static class ProjectionParser<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>
{
    /// <summary>
    /// Converts an object projection into aliased SQL expressions.
    /// </summary>
    /// <returns>The operation result.</returns>
    /// <param name="projection">The projection value.</param>
    /// <param name="cache">The cache value.</param>
    /// <param name="dialect">The dialect value.</param>
    /// <typeparam name="TResult">The tresult type.</typeparam>
    internal static SqlExpression[] Parse<TResult>(Expression<Func<T, TResult>> projection, IMetadataCache cache, ISqlDialect dialect)
    {
        IEnumerable<(MemberInfo Member, Expression Value)> bindings = projection.Body switch
        {
            NewExpression { Members: not null } create =>
                create.Members.Zip(create.Arguments, (member, value) => (member, value)),
            MemberInitExpression { NewExpression.Arguments.Count: 0 } init =>
                init.Bindings.Select(binding => binding is MemberAssignment assignment
                    ? (assignment.Member, assignment.Expression)
                    : throw new ArgumentException("Only property assignments are supported in projections.")),
            _ => throw new ArgumentException("Use an anonymous object or object initializer for a typed projection.", nameof(projection)),
        };
        var aliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<SqlExpression>();
        foreach (var (member, value) in bindings)
        {
            if (member is not PropertyInfo property || property.GetMethod is not { IsPublic: true, IsStatic: false }
                || !aliases.Add(member.Name))
            {
                throw new ArgumentException("Projected members must be uniquely named public properties.", nameof(projection));
            }

            var propertyBody = value;
            if (value is UnaryExpression { NodeType: ExpressionType.Convert, Method: null } conversion
                && (conversion.Type == typeof(object)
                    || Nullable.GetUnderlyingType(conversion.Type) == conversion.Operand.Type))
            {
                propertyBody = conversion.Operand;
            }

            var directProperty = propertyBody is MemberExpression { Expression: var owner }
                && owner == projection.Parameters[0];
            if (!directProperty)
            {
                result.Add(new SqlExpression(
                    null,
                    Alias: member.Name,
                    Arithmetic: ArithmeticProjection<T>.Parse(value, projection.Parameters[0], cache, dialect)));
            }
            else
            {
                var name = ModelMetadata<T>.GetColumnName(value, projection.Parameters[0], cache);
                result.Add(new SqlExpression(new ColumnReference(name, ProjectionSource: typeof(T)), Alias: member.Name));
            }
        }

        if (result.Count == 0)
        {
            throw new ArgumentException("At least one projected property is required.", nameof(projection));
        }

        return result.ToArray();
    }
}
