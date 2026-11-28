using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;

namespace SqlQueryBuilderAot.Interfaces;

public interface ICreateTableQueryBuilder
{
    ICreateTableQueryBuilder Table(string table);
    ICreateTableQueryBuilder IfNotExists();
    ICreateTableQueryBuilder Column(string name, ColumnType type, bool nullable = true,
        int? length = null, int? precision = null, int? scale = null);
    ICreateTableQueryBuilder PrimaryKey(params string[] columns);
    ICreateTableQueryBuilder AutoIncrement(string column);
    ICreateTableQueryBuilder Unique(params string[] columns);
    ICreateTableQueryBuilder Default(string column, object? value);
    ICreateTableQueryBuilder ForeignKey(string[] columns, string referencedTable, params string[] referencedColumns);
    IBuiltQuery Build();
}

public interface ICreateTableQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>
{
    ICreateTableQueryBuilder<T> IfNotExists();
    ICreateTableQueryBuilder<T> Column<TValue>(Expression<Func<T, TValue>> property, ColumnType type,
        bool? nullable = null, int? length = null, int? precision = null, int? scale = null);
    ICreateTableQueryBuilder<T> PrimaryKey(params Expression<Func<T, object?>>[] properties);
    ICreateTableQueryBuilder<T> AutoIncrement<TValue>(Expression<Func<T, TValue>> property);
    ICreateTableQueryBuilder<T> Unique(params Expression<Func<T, object?>>[] properties);
    ICreateTableQueryBuilder<T> Default<TValue>(Expression<Func<T, TValue>> property, TValue value);
    ICreateTableQueryBuilder<T> ForeignKey<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TReferenced>(
        Expression<Func<T, object?>>[] properties,
        params Expression<Func<TReferenced, object?>>[] referencedProperties);
    IBuiltQuery Build();
}
