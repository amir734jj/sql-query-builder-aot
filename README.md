# sql-query-builder-aot

[![Build status](https://github.com/amir734jj/sql-query-builder-aot/actions/workflows/publish-nuget.yml/badge.svg)](https://github.com/amir734jj/sql-query-builder-aot/actions/workflows/publish-nuget.yml)
[![Build status](https://github.com/amir734jj/sql-query-builder-aot/actions/workflows/benchmark.yml/badge.svg)](https://github.com/amir734jj/sql-query-builder-aot/actions/workflows/benchmark.yml)
[![NuGet Status](https://img.shields.io/nuget/v/SqlQueryBuilderAot.svg)](https://www.nuget.org/packages/SqlQueryBuilderAot/)


A .NET Standard 2.1 SQL builder with SQLite, PostgreSQL, and MySQL dialects and Native AOT
support. Build SELECT, INSERT, UPDATE, DELETE, and CREATE TABLE statements.
It generates SQL and parameters; execution stays with [Dapper.AOT](https://github.com/DapperLib/DapperAOT) or your database provider.

## Why this library?

- **Native AOT:** model property metadata is preserved explicitly; expressions
  are inspected, never compiled. No runtime code generation.
- **Safer composition:** query values are parameterized and identifiers are escaped.
- **Typed or string-based:** use mapped model properties or explicit column names.
- **Extensible dialects:** customize SQL details through `ISqlDialect`, without
  adding database-provider dependencies.

## What this library is NOT:
- Not an ORM, it's a fancy SQL builder

## Runtime compatibility

Core targets **netstandard2.1**, supporting .NET Core 3.0+ and .NET 5+, but
**not legacy .NET Framework**. Native AOT compatibility is verified in a .NET 10
consumer. `DateOnly`, `TimeOnly`, and `Half` are supported when available in the runtime.

## Quick start

Reference [Core](Core/Core.csproj) and import `SqlQueryBuilderAot`:

```csharp
using SqlQueryBuilderAot;
using SqlQueryBuilderAot.Caching;
using SqlQueryBuilderAot.Dialects;
using SqlQueryBuilderAot.Enums;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

var cache = new LruQueryCache();
var queries = new SelectQueryBuilder(new SqliteDialect(), cache);
var query = queries.CreateSelect<User>()
    .Select(user => user.Id, user => user.Name)
    .Where(user => user.Name, WhereOperator.Like, "Ada%")
    .OrderBy(user => user.Id)
    .Build();
// SELECT "Id", "Name" FROM "Users" WHERE "Name" LIKE @p0 ORDER BY "Id" ASC
// @p0 = "Ada%"

[Table("Users")]
public class User
{
    [Key, DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int Id { get; set; }

    [Required, StringLength(100)]
    public string Name { get; set; } = "";

    public int? DepartmentId { get; set; }
}
```

`Build()` returns `IBuiltQuery` with `Sql` and `Parameters`. Pass both to your
database provider; see the [SQLite/Dapper.AOT sample](Sample/Program.cs).
The following independent examples use the same `queries` factory and `User`
model, and show SQLite SQL. Other dialects may generate different SQL. Some
examples use C# 12 syntax, including collection expressions.

Names default to class/property names; `[Table]` and `[Column]` override them.
Most selectors must be direct public instance properties, not nested or `[NotMapped]`.

All factories have typed and string-based versions:

```csharp
var byName = queries.CreateSelect().Select("Id", "Name").From("Users")
    .Where("Id", WhereOperator.Equal, 7).Build();
// SELECT "Id", "Name" FROM "Users" WHERE "Id" = @p0
// @p0 = 7
```

<details>
<summary>Arithmetic and typed projections</summary>

An aliased numeric selection can use arithmetic:

```csharp
var nextIds = queries.CreateSelect<User>()
    .Select(user => user.Id + 1, alias: "NextId")
    .Build();
// SELECT ("Id" + @p0) AS "NextId" FROM "Users"
```

Existing arithmetic projections support numeric properties, literal constants,
and `+`, `-`, `*`, and `/`. These operators follow database semantics, which
can differ from C# in division and overflow. The alias does not create a C#
property.

SQLite, PostgreSQL, and MySQL also support restricted expressions intended to
preserve C# behavior for correctly mapped values. Modulo requires an `int` or
`long` property or literal and a positive literal divisor. Widening integer
casts to `int` or `long` are supported; narrowing and
floating-point casts are rejected. Negation and `Math.Abs` require an operand
proven not to overflow, such as a widening cast or supported modulo expression.
Coalescing supports strings and integral values; conditional expressions support
those result types and comparisons of non-nullable `int` or `long` properties
and literals. Operands in these forms must themselves be supported safe
expressions. Other forms, including captured variables and arbitrary method
calls, are rejected. The database columns must contain values valid for their
mapped C# property types.

Use an anonymous type or a result model to reference projected properties:

```csharp
var projected = queries.CreateSelect<User>()
    .Select(user => new { Taha = user.Name, NextId = user.Id + 1 })
    .Where(x => x.NextId, WhereOperator.GreaterThan, 1)
    .Select(x => x.Taha)
    .Build();
// SELECT "projection"."Taha" FROM
// (SELECT "Name" AS "Taha", ("Id" + @p0) AS "NextId" FROM "Users") AS "projection"
// WHERE "projection"."NextId" > @p1
// @p0 = 1, @p1 = 1
```

The first typed projection snapshots the source query and creates a subquery;
subsequent `Where`, `OrderBy`, and `Select` reference projected properties. If
the second `Select` is omitted, all projected properties are returned. Source
joins, filters, and grouping must be configured before this projection.
Unsupported expressions are rejected. Result models need public properties
matching the initializer.

To select a single source property without a typed
projection, use `.Select([user => user.Name])`. This disambiguates it from the
typed projection overload. Multiple source properties remain
`.Select(user => user.Id, user => user.Name)`.
Native AOT preserves public projection properties through the typed overload.
C# emits expression-tree APIs marked as trimming-sensitive for object projections,
so publishing code containing these lambdas can still produce IL2026 warnings;
test the published application for each projection shape.

</details>

## Factory and caching

Reuse the factory and cache, but create a new mutable builder for each query:

```csharp
var cache = new LruQueryCache(maxSize: 10);
var queries = new SelectQueryBuilder(new SqliteDialect(), cache);

var ada = queries.CreateSelect<User>()
    .Select([user => user.Id])
    .Where(user => user.Name, WhereOperator.Equal, "Ada")
    .Build();

var grace = queries.CreateSelect<User>()
    .Select([user => user.Id])
    .Where(user => user.Name, WhereOperator.Equal, "Grace")
    .Build();

// Both: SELECT "Id" FROM "Users" WHERE "Name" = @p0
// ada.Parameters:   @p0 = "Ada"
// grace.Parameters: @p0 = "Grace"
```

The second query reuses the cached SQL for the same shape; each query keeps its
own parameter values. Keys include the dialect, tables, columns, operators,
joins, subqueries, and parameter counts, but not parameter values. `NULL` can
change the query shape. CREATE TABLE defaults are SQL literals and are included
in the key.

Choose an eviction strategy or disable SQL caching:

```csharp
var lru = new LruQueryCache(maxSize: 100);   // Evicts the least recently used.
var fifo = new FifoQueryCache(maxSize: 100); // Evicts the earliest inserted.
var noCache = new NoCacheQueryCache();        // Does not retain SQL.

var queries = new SelectQueryBuilder(new SqliteDialect(), fifo);
```

LRU and FIFO are thread-safe, default to 10 entries, and require a positive
`maxSize`. SQL caching is bypassed for custom dialects. Benchmark your workload:
caching may be slower for simple queries.

Model metadata uses a separate cache, even with `NoCacheQueryCache`. Share it
between factories when needed:

```csharp
var metadata = new InMemoryMetadataCache();
var sqlite = new SelectQueryBuilder(new SqliteDialect(), new LruQueryCache(), metadata);
var postgres = new SelectQueryBuilder(new PostgreSqlDialect(), new LruQueryCache(), metadata);
```

By default, each factory creates its own unbounded metadata cache. See
[IMetadataCache](Core/Interfaces/IMetadataCache.cs) for custom implementations.

For a custom eviction strategy, derive from
[BoundedQueryCache](Core/Caching/BoundedQueryCache.cs). For example:

```csharp
using System.Collections.Generic;
using System.Linq;
using SqlQueryBuilderAot.Caching;

public sealed class MostRecentlyUsedCache(int maxSize = 10) : BoundedQueryCache(maxSize)
{
    protected override bool UpdateOrderOnAccess => true;

    protected override string SelectEvictionKey(IEnumerable<string> keys) => keys.Last();
}
```

Strategy callbacks run under the cache lock: don't reenter the cache, retain
the keys, or wait on other cache users. For a fully custom SQL cache, implement
[IQueryCache](Core/Interfaces/IQueryCache.cs) with thread-safe, ordinal string
keys and string values. Returning a different SQL string instance on each hit
may cause rendering to run again.

## Benchmarks

Run the cross-library comparison in Release mode:

```bash
dotnet run -c Release --project Benchmark/Benchmark.csproj -- --iterationCount 30 --warmupCount 5 --launchCount 1 --filter '*LibraryComparisonBenchmarks*'
```

The [benchmark workflow](.github/workflows/benchmark.yml) updates the results
below after pushes to the default branch. Publishing requires Actions to have
permission to push to that branch, including any branch protection rules.
Newer pushes supersede in-progress runs. The results commit uses `[skip ci]`
to avoid triggering another run. In the charts, AOT means
SQL-Query-Builder-AOT. Lower time and allocation are better.

<!-- benchmark-results:start -->
Results for [commit `6090d3716525`](https://github.com/amir734jj/sql-query-builder-aot/commit/6090d371652515f34d4d212563de16533cd8b158):
AMD EPYC 7763, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon), .NET 10.0.15 (10.0.15, 10.0.1526.53008),
SDK 11.0.100, BenchmarkDotNet 0.15.8.
One launch, 5 warmups, 30 measurements; mean time and managed allocation per operation.

| Library | Simple SELECT | Correlated EXISTS |
| --- | --: | --: |
| This library, no SQL cache | 3.03 us / 4.56 KB | 7.72 us / 10.45 KB |
| This library, LRU cache hit | 3.65 us / 5.36 KB | 8.32 us / 10.15 KB |
| SqlKata | 7.42 us / 14.30 KB | 35.85 us / 59.15 KB |
| Dapper.SqlBuilder | 0.29 us / 1.04 KB | 0.43 us / 1.87 KB |
| EF Core SQLite | 17.96 us / 8.06 KB | 50.24 us / 16.89 KB |

```mermaid
%%{init: {'xyChart': {'height': 300}}}%%
xychart-beta vertical
    title "Simple SELECT - time"
    x-axis ["AOT uncached", "AOT LRU", "SqlKata", "Dapper", "EF Core"]
    y-axis "Mean time (us)" 0 --> 18
    bar [3.0295436407725, 3.64618042891366, 7.41658075078328, 0.292150975592931, 17.9554233986183]
```

```mermaid
%%{init: {'xyChart': {'height': 300}}}%%
xychart-beta vertical
    title "Simple SELECT - allocation"
    x-axis ["AOT uncached", "AOT LRU", "SqlKata", "Dapper", "EF Core"]
    y-axis "Managed allocation (KB/op)" 0 --> 15
    bar [4.5625, 5.359375, 14.296875, 1.0390625, 8.0625]
```

```mermaid
%%{init: {'xyChart': {'height': 300}}}%%
xychart-beta vertical
    title "Correlated EXISTS - time"
    x-axis ["AOT uncached", "AOT LRU", "SqlKata", "Dapper", "EF Core"]
    y-axis "Mean time (us)" 0 --> 51
    bar [7.71541999974744, 8.32043196207682, 35.8535952539062, 0.43324619328181, 50.2412170410156]
```

```mermaid
%%{init: {'xyChart': {'height': 300}}}%%
xychart-beta vertical
    title "Correlated EXISTS - allocation"
    x-axis ["AOT uncached", "AOT LRU", "SqlKata", "Dapper", "EF Core"]
    y-axis "Managed allocation (KB/op)" 0 --> 60
    bar [10.4453125, 10.1484375, 59.1513671875, 1.8671875, 16.8916015625]
```
<!-- benchmark-results:end -->

The table shows mean query-generation time and managed allocation per operation
(1 KB = 1024 bytes), not total RAM usage.
These are warm, parameterized SQLite queries; no database execution is timed.
Dapper.SqlBuilder uses handwritten SQL fragments and defers provider parameter
creation, while EF Core creates and disposes a `DbCommand`. Their APIs do
different work, so these numbers aren't a complete library comparison. This
is a snapshot, not an AOT benchmark; results vary by machine and workload.
See [the comparison code](Benchmark/LibraryComparisonBenchmarks.cs).

To compare this library's cache strategies, including rotating and mixed
hot/cold query shapes:

```bash
dotnet run -c Release --project Benchmark/Benchmark.csproj -- --filter '*QueryBuildingBenchmarks*'
```

## Filtering and SELECT features

`WhereOperator` supports `Equal`, `NotEqual`, `GreaterThan`, `GreaterThanOrEqual`,
`LessThan`, `LessThanOrEqual`, `Like`, `In`, `Between`, `IsNull`, and `IsNotNull`.

- `Where` / `AndWhere` combine with AND; `OrWhere` adds OR.
- Null equality becomes `IS NULL`; null inequality becomes `IS NOT NULL`.
- `In` requires a non-empty collection without null elements.
- `Between` is inclusive; `Like` requires a string.
- Repeated `OrderBy` calls append keys; ascending is the default.
- `Distinct()` applies to the complete projection.

<details>
<summary>Compile-time query diagnostics</summary>

The NuGet package includes a C# analyzer that reports warnings for statically
identifiable query errors:

| ID | Checks |
| --- | --- |
| `SQLAOT001` | Properties marked `[NotMapped]` in model selectors. |
| `SQLAOT002` | Invalid constant operators and condition values, such as an empty `IN` list or missing `BETWEEN` bound. |
| `SQLAOT003` | Unsupported projection expressions and duplicate projection aliases. |
| `SQLAOT004` | Inline scalar and `IN` subqueries with an incorrect number of selected columns. |
| `SQLAOT005` | Ungrouped selected columns in statically identifiable grouped queries. |
| `SQLAOT006` | Invalid joins, correlations, and inline MySQL `FULL JOIN` calls. |

For example, `Math.Abs(user.Id)` warns because it can overflow. Consider
`Math.Abs((long)user.Id)` instead. Configure severity using standard
`.editorconfig` settings, for example `dotnet_diagnostic.SQLAOT003.severity = error`.

The analyzer checks directly visible expressions and simple fluent chains; it
does not execute callbacks or follow mutable builders and cannot validate the
live database schema. Runtime validation remains necessary. The analyzer runs
only in the compiler and is not included in the application's Native AOT
runtime dependencies.

</details>

<details>
<summary>Grouped conditions</summary>

Group conditions to control AND/OR precedence:

```csharp
var filtered = queries.CreateSelect<User>().Select([user => user.Id])
    .Where(group => group
        .Where(user => user.Name, WhereOperator.Like, "Ada%")
        .OrWhere(user => user.Name, WhereOperator.Like, "Grace%"))
    .Build();
// SELECT "Id" FROM "Users"
// WHERE ("Name" LIKE @p0 OR "Name" LIKE @p1)
```

</details>

<details>
<summary>JOINs and EXISTS</summary>

JOINs support `Inner`, `Left`, `Right`, `Full`, and `Cross`. Non-cross joins
require direct-property equality. Joined-model projections may be selected before
the join; filters and grouping still require the model to be joined first:

```csharp
[Table("Departments")]
public class Department
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public int? CompanyId { get; set; }
}

[Table("Companies")]
public class Company
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
}
```

```csharp
var joined = queries.CreateSelect<User>().Select([user => user.Id])
    .Select<Department>(department => department.Name)
    .Join<Department>(JoinType.Left, (user, department) => user.DepartmentId == department.Id)
    .Build();
// SELECT "t0"."Id", "t1"."Name" FROM "Users" AS "t0"
// LEFT JOIN "Departments" AS "t1"
// ON "t0"."DepartmentId" = "t1"."Id"
```

`JoinInclusivity.Inclusive` is the default. Pass `Exclusive` to keep only
unmatched rows for Left/Right/Full joins, evaluated on the final joined result.
SQLite RIGHT/FULL JOIN requires 3.39+. MySQL does not support FULL JOIN.

Use `WhereExists`, `WhereNotExists`, and their `OrWhere...` variants:

```csharp
var exists = queries.CreateSelect<User>().Select([user => user.Id])
    .WhereExists<Department>(
        subquery => subquery.Where(department => department.Name, WhereOperator.Equal, "Engineering"),
        (user, department) => user.DepartmentId == department.Id)
    .Build();
// SELECT "t0"."Id" FROM "Users" AS "t0"
// WHERE EXISTS (SELECT 1 FROM "Departments" AS "t0e0"
// WHERE "t0"."DepartmentId" = "t0e0"."Id" AND ("t0e0"."Name" = @p0))
// @p0 = "Engineering"
```

Omit the equality callback for an uncorrelated subquery. String subqueries use
`From` and `WhereColumns` with distinct aliases; group OR filters to preserve correlation.

</details>

<details>
<summary>IN, scalar, FROM, and JOIN subqueries</summary>

Subquery callbacks configure a SELECT using the same builder API. For example:

```csharp
var usersInDepartments = queries.CreateSelect<User>()
    .Select([user => user.Name])
    .WhereInSubquery<Department>(user => user.DepartmentId,
        sub => sub.Select([department => department.Id])
            .Where(department => department.Name, WhereOperator.Equal, "Engineering"))
    .Build();
// SELECT "Name" FROM "Users" WHERE "DepartmentId" IN
// (SELECT "Id" FROM "Departments" WHERE "Name" = @p0)

var departmentCounts = queries.CreateSelect<User>()
    .Select([user => user.Name])
    .SelectSubquery<Department>(
        sub => sub.Select(AggregateFunction.Count), "DepartmentCount",
        (user, department) => user.DepartmentId == department.Id)
    .Build();
// SELECT "t0"."Name", (SELECT COUNT(*) FROM "Departments" AS "t0e0"
// WHERE "t0"."DepartmentId" = "t0e0"."Id") AS "DepartmentCount"
// FROM "Users" AS "t0"

var departmentCompany = queries.CreateSelect<User>()
    .Select([user => user.Name])
    .SelectSubquery<Department>(departments => departments
        .SelectSubquery<Company>(companies => companies.Select([company => company.Name]),
            "CompanyName", (department, company) => department.CompanyId == company.Id),
        "Company", (user, department) => user.DepartmentId == department.Id)
    .Build();
// SELECT "t0"."Name", (SELECT (SELECT "t0e0e0"."Name"
// FROM "Companies" AS "t0e0e0" WHERE "t0e0"."CompanyId" = "t0e0e0"."Id")
// AS "CompanyName" FROM "Departments" AS "t0e0"
// WHERE "t0"."DepartmentId" = "t0e0"."Id") AS "Company" FROM "Users" AS "t0"

var filteredSource = queries.CreateSelect<User>()
    .FromSubquery<User>(sub => sub.Select(user => user.Id, user => user.Name)
        .Where(user => user.Id, WhereOperator.GreaterThan, 0))
    .Select([user => user.Name])
    .Build();
// SELECT "t0"."Name" FROM
// (SELECT "Id", "Name" FROM "Users" WHERE "Id" > @p0) AS "t0"

var joined = queries.CreateSelect<User>()
    .Select([user => user.Name])
    .Select<Department>(department => department.Name)
    .JoinSubquery<Department, Department>(JoinType.Left,
        sub => sub.Select(department => department.Id, department => department.Name),
        (user, department) => user.DepartmentId == department.Id)
    .Build();
// SELECT "t0"."Name", "t1"."Name" FROM "Users" AS "t0"
// LEFT JOIN (SELECT "Id", "Name" FROM "Departments") AS "t1"
// ON "t0"."DepartmentId" = "t1"."Id"
```

Subquery callbacks can themselves contain subqueries, as in `departmentCompany`.
There is no fixed library nesting limit; practical depth is limited by the runtime
and database. Typed correlations connect each subquery to its immediate parent.

`WhereSubquery` compares a column against a scalar subquery using a comparison
operator. `WhereInSubquery` also accepts `negated: true` for `NOT IN`, and both
accept `or: true` to combine with OR. They are also available inside condition
groups, including UPDATE and DELETE filters. SQL `NOT IN` has database-defined
NULL semantics; a NULL in the subquery can prevent matches.

Scalar and IN subqueries must select exactly one column. The caller must ensure
a scalar subquery returns at most one row; databases differ in how they handle
more. Typed scalar and IN subqueries accept an optional direct-property equality
`on` expression for correlation. Typed subquery filters, correlations, and
derived joins reference the root model on the outer side. FROM and JOIN
subqueries are not lateral and cannot reference the outer query. For typed derived tables, the outer or joined
model's mapped column names must match the subquery output; select all columns
referenced by the outer query. Derived output columns must have unique names;
alias computed and aggregate selections.

String-based builders offer the same operations with column names and explicit
derived-table aliases. A string JOIN takes the outer and derived column names
for an equality condition, or no columns for a CROSS JOIN. Use `SelectColumn`
to select a column from a specific joined alias. Subqueries are
snapshotted when added and share parameter numbering with the outer query.
These operations are available on SELECT builders before a typed projection;
the projected builder itself exposes filtering, ordering, and selection.

</details>

<details>
<summary>GROUP BY and aggregates</summary>

Aggregate functions are Count, Sum, Average, Min, and Max:

```csharp
var totals = queries.CreateSelect<User>()
    .Select([user => user.Name]).Select(AggregateFunction.Count, alias: "Total")
    .GroupBy(user => user.Name)
    .Having(AggregateFunction.Count, WhereOperator.GreaterThan, 1)
    .OrderBy(user => user.Name)
    .Build();
// SELECT "Name", COUNT(*) AS "Total" FROM "Users"
// GROUP BY "Name" HAVING COUNT(*) > @p0 ORDER BY "Name" ASC
```

`Select` and `Having` accept a function and column selector, for example
`Select(AggregateFunction.Sum, user => user.Id, alias: "TotalIds")`.
For `COUNT(*)`, use `Select(AggregateFunction.Count)` or
`Having(AggregateFunction.Count, operator, value)` without a column.
`Having(column, operator, value)` filters a grouped column without an aggregate;
the column must appear in `GroupBy`.
Counting a column excludes nulls.
Non-aggregate selected/ordered columns must appear in GROUP BY.
Repeated HAVING conditions use AND.

</details>

## INSERT, UPDATE, and DELETE

**UPDATE/DELETE require WHERE**, unless explicitly opted into `AllowAllRows()`.
UPDATE requires at least one `Set` before the filter.

<details>
<summary>INSERT, UPDATE, and DELETE examples</summary>

```csharp
var insert = queries.CreateInsert<User>()
    .Value(user => user.Name, "Ada")
    .Returning(user => user.Id)
    .Build();
// INSERT INTO "Users" ("Name") VALUES (@p0) RETURNING "Id"
// @p0 = "Ada"

var multiRowInsert = queries.CreateInsert<User>()
    .Columns(user => user.Id, user => user.Name)
    .Values([new User { Id = 1, Name = "Ada" }, new User { Id = 2, Name = "Grace" }])
    .Build();
// INSERT INTO "Users" ("Id", "Name")
// VALUES (@p0, @p1), (@p2, @p3)

var update = queries.CreateUpdate<User>()
    .Set(user => user.Name, "Ada Lovelace")
    .Where(user => user.Id, WhereOperator.Equal, 1)
    .Build();
// UPDATE "Users" SET "Name" = @p0 WHERE "Id" = @p1

var delete = queries.CreateDelete<User>()
    .Where(user => user.Id, WhereOperator.Equal, 2)
    .Build();
// DELETE FROM "Users" WHERE "Id" = @p0
```

String targets use `CreateInsert().Into(...)`, `CreateUpdate().Table(...)`,
and `CreateDelete().From(...)`. Chained `Value(column, value)` calls insert one row.
For multiple typed rows, select `Columns` and pass models to `Values`;
only the selected properties are inserted. Values are captured when `Values`
is called. The string-based builder uses `Columns` and `Values`, and each row
must match the insert columns. Specify the string target with `Into` first.
The fluent interfaces separate single-row and multi-row styles, require columns
before rows, and expose `Build` only after values are supplied. `Returning` comes
after the values. Retained earlier stages cannot be used to mix styles or alter
rows after `Returning`.
`Returning` requests inserted columns from SQLite (3.35.0 or later) and PostgreSQL;
execute the built query as a query to read the returned rows. MySQL does not
support INSERT RETURNING. Custom dialects can
implement `IInsertReturningDialect` when they support the same syntax.

`AllowAllRows()` preserves existing filters; callers remain responsible for
predicates and transactions. Neither builder exposes `Build` until a filter or
`AllowAllRows()` is supplied. Both support groups and EXISTS through group callbacks.

</details>

## CREATE TABLE

Infer mapped scalar properties with `CreateTable<User>()`, or define columns explicitly:

```csharp
var schema = queries.CreateTable()
    .Table("Users").IfNotExists()
    .Column("Id", ColumnType.Integer)
    .Column("Name", ColumnType.Text, nullable: false, length: 100)
    .PrimaryKey("Id").AutoIncrement("Id").Unique("Name")
    .Build();
// CREATE TABLE IF NOT EXISTS "Users"
// ("Id" INTEGER PRIMARY KEY AUTOINCREMENT NOT NULL,
// "Name" TEXT NOT NULL, UNIQUE ("Name"))
```

The string builder requires a table and at least one column before `Build`.

<details>
<summary>Schema options and model inference</summary>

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

</details>

## Dialects

Built-in dialects are stateless and reusable:

| SQL detail | SQLite | PostgreSQL | MySQL 8.0.13+ |
| --- | --- | --- | --- |
| Generated keys | INTEGER PRIMARY KEY AUTOINCREMENT | GENERATED BY DEFAULT AS IDENTITY | AUTO_INCREMENT |
| Boolean / binary | INTEGER / BLOB | BOOLEAN / BYTEA | BOOLEAN / BLOB |
| GUID / date-time | TEXT | UUID / native date-time types | CHAR(36) / DATETIME(6) |
| Text length | TEXT; not enforced | VARCHAR(n) | VARCHAR(n) |

SQLite and PostgreSQL use double-quoted identifiers; MySQL uses backticks. All use
named `@p0` parameters. Execute PostgreSQL queries through Npgsql and MySQL queries
through a compatible provider such as MySqlConnector, directly or through Dapper.

Use `new MySqlDialect()` for MySQL 8.0.13 or later. MySQL rejects `FULL JOIN`,
`INSERT ... RETURNING`, timezone-aware timestamps, and intervals. The builder
also rejects keys on unbounded `TEXT` or `BLOB`, since index prefixes are not
supported. MySQL date and datetime defaults support years 1000–9999; time and
datetime defaults support microsecond precision. Decimal precision and scale
are limited to 65 and 30 respectively. Database settings,
index-size limits, and existing schemas may impose additional restrictions.

<details>
<summary>Custom dialects</summary>

Implement [ISqlDialect](Core/Interfaces/ISqlDialect.cs) to customize identifier
quoting, parameter names, column types, schema literals, and generated-key clauses.
Parameter names include their SQL marker and use a zero-based index shared across
subqueries. Set `AutoIncrementIncludesPrimaryKey` if the generated-key clause
declares the primary key. Custom dialects must escape SQL correctly and throw for
unsupported features; they customize SQL details, not clause structure.
Implement `IJoinTypeDialect` to reject unsupported join types.

</details>

## Debugging and limitations

`query.ToString()` substitutes values for a **debug-only** preview.
It does not change SQL/parameters and may expose sensitive data.
Always execute `query.Sql` with `query.Parameters`, not the preview.
Unsupported preview values and non-finite numbers throw.

Unsupported features include pagination, CTEs/UNION, arbitrary SQL expressions,
self/repeated joins, schema-qualified identifiers, upserts, UPDATE/DELETE RETURNING, and OUTPUT.
