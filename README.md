# sql-query-builder-aot

A .NET Standard 2.1 SQL builder with SQLite/PostgreSQL dialects and Native AOT
support. Build SELECT, INSERT, UPDATE, DELETE, and CREATE TABLE statements.
It generates SQL and parameters; execution stays with [Dapper.AOT](https://github.com/DapperLib/DapperAOT) or your database provider.

## Why this library?

- **Native AOT:** model property metadata is preserved explicitly; expressions
  are inspected, never compiled. No runtime code generation.
- **Safer composition:** query values are parameterized and identifiers are escaped.
- **Typed or string-based:** use mapped model properties or explicit column names.
- **Extensible dialects:** customize SQL details through `ISqlDialect`, without
  adding database-provider dependencies.

## Runtime compatibility

Core targets **netstandard2.1**, supporting .NET Core 3.0+ and .NET 5+, but
**not legacy .NET Framework**. Native AOT compatibility is verified in a .NET 10
consumer. `DateOnly`, `TimeOnly`, and `Half` are supported when available in the runtime.

## Quick start

Reference [Core](Core/Core.csproj) and import `SqlQueryBuilderAot`:

```csharp
using SqlQueryBuilderAot;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

[Table("Users")]
public class User
{
    [Key, DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int Id { get; set; }

    [Required, StringLength(100)]
    public string Name { get; set; } = "";

    public int? DepartmentId { get; set; }
}

var cache = new InMemoryQueryCache();
var queries = new SelectQueryBuilder(new SqliteDialect(), cache);
var query = queries.CreateSelect<User>()
    .Select(user => user.Id, user => user.Name)
    .Where(user => user.Name, WhereOperator.Like, "Ada%")
    .OrderBy(user => user.Id)
    .Build();
```

`Build()` returns `IBuiltQuery` with `Sql` and `Parameters`. For execution, see the
[SQLite/Dapper.AOT sample](Sample/Program.cs).

Names default to class/property names; `[Table]` and `[Column]` override them.
Selectors must be direct public instance properties, not computed, nested, or `[NotMapped]`.

For strings, use `CreateSelect().Select("Id", "Name").From("Users")`.
All factories have typed and string-based versions.

## Factory and caching

Reuse `SelectQueryBuilder(dialect, cache)`, but create a separate
mutable builder for each query. Use `new PostgreSqlDialect()` for PostgreSQL.

[IQueryCache](Core/Interfaces/IQueryCache.cs) caches model mappings and inferred
schemas, never query SQL or parameter values. [InMemoryQueryCache](Core/Caching/InMemoryQueryCache.cs)
is thread-safe, shareable across dialects, and retains entries for its lifetime.
Custom caches must be thread-safe and preserve each key's value type.

## Filtering and SELECT features

`WhereOperator` supports `Equal`, `NotEqual`, `GreaterThan`, `GreaterThanOrEqual`,
`LessThan`, `LessThanOrEqual`, `Like`, `In`, `Between`, `IsNull`, and `IsNotNull`.

- `Where` / `AndWhere` combine with AND; `OrWhere` adds OR.
- Null equality becomes `IS NULL`; null inequality becomes `IS NOT NULL`.
- `In` requires a non-empty collection without null elements.
- `Between` is inclusive; `Like` requires a string.
- Repeated `OrderBy` calls append keys; ascending is the default.
- `Distinct()` applies to the complete projection.

Group conditions to control AND/OR precedence:

```csharp
var filtered = queries.CreateSelect<User>().Select(user => user.Id)
    .Where(group => group
        .Where(user => user.Name, WhereOperator.Like, "Ada%")
        .OrWhere(user => user.Name, WhereOperator.Like, "Grace%"))
    .Build();
```

### JOINs and EXISTS

JOINs support `Inner`, `Left`, `Right`, `Full`, and `Cross`. Non-cross joins
require direct-property equality. Join a model before referencing its columns:

```csharp
[Table("Departments")]
public class Department
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
}

var joined = queries.CreateSelect<User>().Select(user => user.Id)
    .Join<Department>(JoinType.Left, (user, department) => user.DepartmentId == department.Id)
    .Select<Department>(department => department.Name)
    .Build();
```

`JoinInclusivity.Inclusive` is the default. Pass `Exclusive` to keep only
unmatched rows for Left/Right/Full joins, evaluated on the final joined result.
SQLite RIGHT/FULL JOIN requires 3.39+.

Use `WhereExists`, `WhereNotExists`, and their `OrWhere...` variants:

```csharp
var exists = queries.CreateSelect<User>().Select(user => user.Id)
    .WhereExists<Department>(
        subquery => subquery.Where(department => department.Name, WhereOperator.Equal, "Engineering"),
        (user, department) => user.DepartmentId == department.Id)
    .Build();
```

Omit the equality callback for an uncorrelated subquery. String subqueries use
`From` and `WhereColumns` with distinct aliases; group OR filters to preserve correlation.

### GROUP BY and aggregates

Aggregate functions are Count, Sum, Average, Min, and Max:

```csharp
var totals = queries.CreateSelect<User>()
    .Select(user => user.Name).SelectCount("Total")
    .GroupBy(user => user.Name)
    .HavingCount(WhereOperator.GreaterThan, 1)
    .OrderBy(user => user.Name)
    .Build();
```

`SelectAggregate` and `Having` accept a function and column selector.
`SelectCount()` means COUNT(*); counting a column excludes nulls.
Non-aggregate selected/ordered columns must appear in GROUP BY.
Repeated HAVING conditions use AND.

## INSERT, UPDATE, and DELETE

```csharp
var insert = queries.CreateInsert<User>()
    .Value(user => user.Id, 1)
    .Value(user => user.Name, "Ada")
    .Returning(user => user.Id, user => user.Name)
    .Build();

var multiRowInsert = queries.CreateInsert<User>()
    .Columns(user => user.Id, user => user.Name)
    .Values([new User { Id = 1, Name = "Ada" }, new User { Id = 2, Name = "Grace" }])
    .Build();

var update = queries.CreateUpdate<User>()
    .Set(user => user.Name, "Ada Lovelace")
    .Where(user => user.Id, WhereOperator.Equal, 1)
    .Build();

var delete = queries.CreateDelete<User>()
    .Where(user => user.Id, WhereOperator.Equal, 2)
    .Build();
```

String targets use `CreateInsert().Into(...)`, `CreateUpdate().Table(...)`,
and `CreateDelete().From(...)`. Chained `Value(column, value)` calls insert one row.
For multiple typed rows, select `Columns` and pass models to `Values`;
only the selected properties are inserted. Values are captured when `Values`
is called. The string-based builder uses `Columns` and `Values`, and each row
must match the insert columns. The fluent interfaces separate single-row and
multi-row styles; if a caller retains the original builder reference, mixing the
styles still throws.
`Returning` requests inserted columns from SQLite (3.35.0 or later) and PostgreSQL;
execute the built query as a query to read the returned rows. Custom dialects can
implement `IInsertReturningDialect` when they support the same syntax.

**UPDATE/DELETE require WHERE**, unless explicitly opted into `AllowAllRows()`.
This preserves existing filters; callers remain responsible for predicates and
transactions. Both support groups and EXISTS through group callbacks.

## CREATE TABLE

Infer mapped scalar properties with `CreateTable<User>()`, or define columns explicitly:

```csharp
var schema = queries.CreateTable()
    .Table("Users").IfNotExists()
    .Column("Id", ColumnType.Integer)
    .Column("Name", ColumnType.Text, nullable: false, length: 100)
    .PrimaryKey("Id").AutoIncrement("Id").Unique("Name")
    .Build();
```

- Primary/unique keys can be composite. Primary keys force NOT NULL.
- Auto-increment requires a single-column integer primary key with no default.
- `ForeignKey(["DepartmentId"], "Departments", "Id")` adds a foreign key.
  Enable `PRAGMA foreign_keys = ON` in SQLite.
- `Default(column, value)` accepts compatible CLR literals, not raw SQL.
- SQLite does not enforce text length or decimal precision/scale.
- `IfNotExists()` does not migrate existing schemas; ALTER TABLE is not supported.

Inference respects `[Table]`, `[Column]`, `[NotMapped]`, `[Key]`, `[Required]`,
`[StringLength]` / `[MaxLength]`, `[DatabaseGenerated(Identity)]`, and `[DefaultValue]`.
Initializers are not defaults. Reference properties are nullable unless Required
or keys, regardless of C# nullable annotations.
Prefer StringLength for AOT: the MaxLength constructor can cause a trimming warning.

Typed `Column(property, type, ...)` overrides inferred type/size options;
other schema methods also accept selectors. Unique/foreign keys are configured
fluently, not inferred from navigation properties; mark non-scalar properties NotMapped.

## Dialects

Built-in dialects are stateless and reusable:

| SQL detail | SQLite | PostgreSQL |
| --- | --- | --- |
| Generated keys | INTEGER PRIMARY KEY AUTOINCREMENT | GENERATED BY DEFAULT AS IDENTITY |
| Boolean / binary | INTEGER / BLOB | BOOLEAN / BYTEA |
| GUID / date-time | TEXT | UUID / native date-time types |
| Text length | TEXT; not enforced | VARCHAR(n) |

Both use double-quoted identifiers and named `@p0` parameters. Execute PostgreSQL
queries through Npgsql, directly or through Dapper.

Implement [ISqlDialect](Core/Interfaces/ISqlDialect.cs) to customize identifier
quoting, parameter names, column types, schema literals, and generated-key clauses.
Parameter names include their SQL marker and use a zero-based index shared across
subqueries. Set `AutoIncrementIncludesPrimaryKey` if the generated-key clause
declares the primary key. Custom dialects must escape SQL correctly and throw for
unsupported features; they customize SQL details, not clause structure.

## Debugging and limitations

`query.ToString()` substitutes values for a **debug-only** preview.
It does not change SQL/parameters and may expose sensitive data.
Always execute `query.Sql` with `query.Parameters`, not the preview.
Unsupported preview values and non-finite numbers throw.

Unsupported features include pagination, CTEs/UNION, arbitrary SQL expressions,
self/repeated joins, schema-qualified identifiers, upserts, UPDATE/DELETE RETURNING, and OUTPUT.
