using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;

namespace SqlQueryBuilderAot;

public interface IInsertQueryBuilder
{
    IInsertQueryBuilder Into(string table);
    IInsertQueryBuilder Columns(params string[] columns);
    IInsertQueryBuilder Values(params object?[] values);
    IBuiltQuery Build();
}

public interface IInsertQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>
{
    IInsertQueryBuilder<T> Columns(params Expression<Func<T, object?>>[] properties);
    IInsertQueryBuilder<T> Values(params object?[] values);
    IBuiltQuery Build();
}
