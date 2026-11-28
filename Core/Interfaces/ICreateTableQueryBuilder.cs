using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Enums;

namespace SqlQueryBuilderAot.Interfaces;

public interface ICreateTableQueryBuilder
{
    ICreateTableColumnsQueryBuilder Table(string table);
}

public interface ICreateTableColumnsQueryBuilder
{
    ICreateTableColumnsQueryBuilder IfNotExists();
    ICreateTableReadyQueryBuilder Column(string name, ColumnType type, bool nullable = true,
        int? length = null, int? precision = null, int? scale = null);
}

public interface ICreateTableReadyQueryBuilder
{
    ICreateTableReadyQueryBuilder IfNotExists();
    ICreateTableReadyQueryBuilder Column(string name, ColumnType type, bool nullable = true,
        int? length = null, int? precision = null, int? scale = null);
    ICreateTableReadyQueryBuilder PrimaryKey(params string[] columns);
    ICreateTableReadyQueryBuilder AutoIncrement(string column);
    ICreateTableReadyQueryBuilder Unique(params string[] columns);
    ICreateTableReadyQueryBuilder Default(string column, object? value);
    ICreateTableReadyQueryBuilder ForeignKey(string[] columns, string referencedTable, params string[] referencedColumns);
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
