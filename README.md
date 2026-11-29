# sql-query-builder-aot

[![Build status](https://github.com/amir734jj/sql-query-builder-aot/actions/workflows/publish-nuget.yml/badge.svg)](https://github.com/amir734jj/sql-query-builder-aot/actions/workflows/publish-nuget.yml)
[![Build status](https://github.com/amir734jj/sql-query-builder-aot/actions/workflows/benchmark.yml/badge.svg)](https://github.com/amir734jj/sql-query-builder-aot/actions/workflows/benchmark.yml)
[![NuGet Status](https://img.shields.io/nuget/v/SqlQueryBuilderAot.svg)](https://www.nuget.org/packages/SqlQueryBuilderAot/)


A .NET Standard 2.1 SQL builder with Native AOT support.

- **Dialects:** SQLite, PostgreSQL, and MySQL.
- **Statements:**
  - SELECT
  - INSERT
  - UPDATE
  - DELETE
  - CREATE TABLE
- **Output:** SQL and parameters; execution stays with
  [Dapper.AOT](https://github.com/DapperLib/DapperAOT) or your database provider.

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

- Core targets **netstandard2.1**: .NET Core 3.0+ and .NET 5+,
  **not legacy .NET Framework**.
- Native AOT sample and test consumers target .NET 11.
- Additional scalar types are supported when available in the runtime:
  - `DateOnly`
  - `TimeOnly`
  - `Half`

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

- `Build()` returns `IBuiltQuery` with `Sql` and `Parameters`. Pass both to your
  database provider; see the [SQLite/Dapper.AOT sample](Sample/Program.cs).
- Examples are independent and reuse the `queries` factory and `User` model.
- SQL examples use SQLite; other dialects may generate different SQL.
- Some examples use C# 12 syntax, including collection expressions.
- Names default to class/property names; `[Table]` and `[Column]` override them.
- Most selectors must be direct public instance properties, not nested or `[NotMapped]`.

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

- **Arithmetic:** numeric properties and literal constants support:
  - `+`
  - `-`
  - `*`
  - `/`
- These operators follow database semantics, which can differ from C# in division
  and overflow. The alias does not create a C# property.

SQLite, PostgreSQL, and MySQL also support restricted expressions intended to
preserve C# behavior for correctly mapped values:

- **Modulo:** an `int` or `long` property or literal with a positive literal divisor.
- **Casts:** widening integer casts to `int` or `long`; narrowing and
  floating-point casts are rejected.
- **Negation and `Math.Abs`:** operands proven not to overflow, such as a widening
  cast or supported modulo expression.
- **Coalescing:** strings and integral values.
- **Conditional expressions:** string or integral results and comparisons of
  non-nullable `int` or `long` properties and literals.
- Operands must themselves be supported safe expressions. Captured variables,
  arbitrary method calls, and other unsupported forms are rejected.
- Database columns must contain values valid for their mapped C# property types.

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

- The first typed projection snapshots the source query and creates a subquery.
  Subsequent `Where`, `OrderBy`, and `Select` reference projected properties.
- Omit the second `Select` to return all projected properties.
- Configure source joins, filters, and grouping before the projection.
- Unsupported expressions are rejected. Result models need public properties
  matching the initializer.
- For a single source property without a typed projection, use
  `.Select([user => user.Name])` to disambiguate the overload.
- For multiple source properties, use `.Select(user => user.Id, user => user.Name)`.
- Native AOT preserves public projection properties through the typed overload.
  Object-projection lambdas can still produce IL2026 warnings because C# emits
  trimming-sensitive expression-tree APIs; test each published projection shape.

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

- The second query reuses cached SQL for the same shape; each query keeps its own
  parameter values.
- Cache keys include:
  - Dialect
  - Tables and columns
  - Operators
  - Joins and subqueries
  - Parameter counts, but not parameter values
- `NULL` can change the query shape.
- CREATE TABLE defaults are SQL literals and are included in the key.

Choose an eviction strategy or disable SQL caching:

```csharp
var lru = new LruQueryCache(maxSize: 100);   // Evicts the least recently used.
var fifo = new FifoQueryCache(maxSize: 100); // Evicts the earliest inserted.
var noCache = new NoCacheQueryCache();        // Does not retain SQL.

var queries = new SelectQueryBuilder(new SqliteDialect(), fifo);
```

- LRU and FIFO are thread-safe, default to 10 entries, and require a positive `maxSize`.
- SQL caching is bypassed for custom dialects.
- Benchmark your workload: caching may be slower for simple queries.

<details>
<summary>Metadata caching and custom eviction strategies</summary>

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

- Strategy callbacks run under the cache lock. Do not:
  - Reenter the cache
  - Retain the keys
  - Wait on other cache users
- For a fully custom SQL cache, implement [IQueryCache](Core/Interfaces/IQueryCache.cs)
  with thread-safe, ordinal string keys and string values.
- Returning a different SQL string instance on each hit may cause rendering to run again.

</details>

## Benchmarks

Run the cross-library comparison in Release mode:

```bash
dotnet run -c Release --project Benchmark/Benchmark.csproj -- --iterationCount 30 --warmupCount 5 --launchCount 1 --filter '*LibraryComparisonBenchmarks*'
```

- The [benchmark workflow](.github/workflows/benchmark.yml) updates results after
  pushes to the default branch.
- Actions needs permission to push to that branch, including under branch protection rules.
- Newer pushes supersede in-progress runs; results commits use `[skip ci]`.
- In the charts, AOT means SQL-Query-Builder-AOT. Lower time and allocation are better.

<details>
<summary>Benchmark results and charts</summary>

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

- The table shows mean query-generation time and managed allocation per operation
  (1 KB = 1024 bytes), not total RAM usage.
- Queries are warm, parameterized SQLite queries; no database execution is timed.
- Dapper.SqlBuilder uses handwritten SQL fragments and defers provider parameter creation.
- EF Core creates and disposes a `DbCommand`.
- These APIs do different work, so the numbers are not a complete library comparison.
- This is a snapshot, not an AOT benchmark; results vary by machine and workload.
  See [the comparison code](Benchmark/LibraryComparisonBenchmarks.cs).

</details>

Cache-strategy benchmarks cover:

- Repeated SELECT and correlated EXISTS shapes.
- IN lists with 1, 16, or 256 parameters; inputs are preallocated outside the timed work.
- UPDATE and DELETE with RETURNING.
- Rotating shapes and mixed hot/cold shapes.
- Repeated shapes are warmed before measurement; these are not cold-start benchmarks.

```bash
dotnet run -c Release --project Benchmark/Benchmark.csproj -- --filter '*QueryBuildingBenchmarks*'
```

## Filtering and SELECT features

Supported SELECT features:

- WHERE comparisons and grouped AND/OR conditions
- IN collections
- JOINs and EXISTS
- IN and scalar subqueries
- FROM and JOIN subqueries
- GROUP BY, aggregates, and HAVING
- ORDER BY and DISTINCT

<details>
<summary>WHERE and IN examples and supported operators</summary>

- **WHERE comparison**

  ```csharp
  var filtered = queries.CreateSelect<User>()
      .Select(user => user.Id, user => user.Name)
      .Where(user => user.Id, WhereOperator.GreaterThan, 10)
      .AndWhere(user => user.Name, WhereOperator.Like, "Ada%")
      .Build();
  // SELECT "Id", "Name" FROM "Users" WHERE "Id" > @p0 AND "Name" LIKE @p1
  // @p0 = 10, @p1 = "Ada%"
  ```

- **IN collection**

  ```csharp
  var selectedIds = queries.CreateSelect<User>()
      .Select([user => user.Id])
      .Where(user => user.Id, WhereOperator.In, new[] { 1, 2, 3 })
      .Build();
  // SELECT "Id" FROM "Users" WHERE "Id" IN (@p0, @p1, @p2)
  // @p0 = 1, @p1 = 2, @p2 = 3
  ```

`WhereOperator` supports:

- `Equal`
- `NotEqual`
- `GreaterThan`
- `GreaterThanOrEqual`
- `LessThan`
- `LessThanOrEqual`
- `Like`
- `In`
- `Between`
- `IsNull`
- `IsNotNull`

- `Where` / `AndWhere` combine with AND; `OrWhere` adds OR.
- Equality with `null` or `DBNull.Value` becomes `IS NULL`; inequality becomes `IS NOT NULL`.
- `In` requires a non-empty collection without `null` or `DBNull.Value` elements.
- Comparisons and `Between` bounds that require non-null values reject `DBNull.Value` too.
- `Between` is inclusive; `Like` requires a string.
- Repeated `OrderBy` calls append keys; ascending is the default.
- `Distinct()` applies to the complete projection.
- String-based `Select` rejects null, empty, or whitespace column names without
  changing the existing selection.

</details>

<details>
<summary>Compile-time query diagnostics</summary>

The NuGet package includes a C# analyzer that reports warnings for statically
identifiable query errors:

| ID | Checks |
| --- | --- |
| `SQLAOT001` | Properties marked `[NotMapped]` in model selectors. |
| `SQLAOT002` | Invalid operators and known condition values, including empty `IN` lists, null/`DBNull.Value` elements, and missing or database-null `BETWEEN` bounds. |
| `SQLAOT003` | Unsupported projection expressions and duplicate projection aliases. |
| `SQLAOT004` | Inline scalar and `IN` subqueries with an incorrect number of selected columns. |
| `SQLAOT005` | Ungrouped selected columns in statically identifiable grouped queries. |
| `SQLAOT006` | Invalid joins, correlations, and inline MySQL `FULL JOIN` calls. |
| `SQLAOT007` | Empty/invalid RETURNING columns, duplicate mapped columns in a fluent chain, and inline MySQL RETURNING calls. |
| `SQLAOT008` | Invalid constant sort directions. |

For example, `Math.Abs(user.Id)` warns because it can overflow. Consider
`Math.Abs((long)user.Id)` instead. Configure severity using standard
`.editorconfig` settings, for example `dotnet_diagnostic.SQLAOT003.severity = error`.

Examples caught before execution:

- `.Returning("Id").Returning("Id")`: duplicate returning column.
- `.Returning(user => user.Name.Length)`: not a direct mapped property.
- `.Where(user => user.Id, WhereOperator.In, (object[])[1, DBNull.Value])`: null IN element.
- `.OrderBy(user => user.Id, (SortDirection)999)`: invalid direction.

- Checks directly visible expressions and simple fluent chains.
- Does not execute callbacks, follow mutable builders, or validate the live database schema.
- Runtime validation remains necessary.
- Runs only in the compiler, not in the application's Native AOT runtime dependencies.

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

Supported JOIN types:

- `Inner`
- `Left`
- `Right`
- `Full`
- `Cross`

- Non-cross joins require direct-property equality.
- Joined-model projections may be selected before the join.
- Filters and grouping require the model to be joined first.

The following examples use these models:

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

- `JoinInclusivity.Inclusive` is the default.
- Pass `Exclusive` to keep only unmatched rows for Left/Right/Full joins,
  evaluated on the final joined result.
- SQLite RIGHT/FULL JOIN requires 3.39+.
- MySQL does not support FULL JOIN.

EXISTS filters:

- `WhereExists`
- `WhereNotExists`
- Their `OrWhere...` variants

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

Subquery callbacks configure a SELECT using the same builder API.

- **IN subquery:** filter by values returned by another query.

```csharp
var usersInDepartments = queries.CreateSelect<User>()
    .Select([user => user.Name])
    .WhereInSubquery<Department>(user => user.DepartmentId,
        sub => sub.Select([department => department.Id])
            .Where(department => department.Name, WhereOperator.Equal, "Engineering"))
    .Build();
// SELECT "Name" FROM "Users" WHERE "DepartmentId" IN
// (SELECT "Id" FROM "Departments" WHERE "Name" = @p0)
```

- **Scalar subquery:** select a correlated aggregate.

```csharp
var departmentCounts = queries.CreateSelect<User>()
    .Select([user => user.Name])
    .SelectSubquery<Department>(
        sub => sub.Select(AggregateFunction.Count), "DepartmentCount",
        (user, department) => user.DepartmentId == department.Id)
    .Build();
// SELECT "t0"."Name", (SELECT COUNT(*) FROM "Departments" AS "t0e0"
// WHERE "t0"."DepartmentId" = "t0e0"."Id") AS "DepartmentCount"
// FROM "Users" AS "t0"
```

- **Nested subqueries:** correlate each subquery with its immediate parent.

```csharp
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
```

- **FROM subquery:** use a filtered query as the source.

```csharp
var filteredSource = queries.CreateSelect<User>()
    .FromSubquery<User>(sub => sub.Select(user => user.Id, user => user.Name)
        .Where(user => user.Id, WhereOperator.GreaterThan, 0))
    .Select([user => user.Name])
    .Build();
// SELECT "t0"."Name" FROM
// (SELECT "Id", "Name" FROM "Users" WHERE "Id" > @p0) AS "t0"
```

- **JOIN subquery:** join against a derived table.

```csharp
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

Subquery rules:

- **Nesting:** callbacks can contain subqueries, as in `departmentCompany`.
  There is no fixed library nesting limit; practical depth depends on the runtime
  and database. Typed correlations connect each subquery to its immediate parent.
- **Scalar comparisons:** `WhereSubquery` compares a column against a scalar
  subquery using a comparison operator.
- **NOT IN:** `WhereInSubquery` accepts `negated: true`. Database-defined NULL
  semantics apply; a NULL in the subquery can prevent matches.
- **OR:** both filter methods accept `or: true`.
- **Condition groups:** both methods work inside groups, including UPDATE and DELETE filters.
- **Column count:** scalar and IN subqueries must select exactly one column.
- **Row count:** callers must ensure scalar subqueries return at most one row;
  databases differ in how they handle more.
- **Correlation:** typed scalar and IN subqueries accept an optional direct-property
  equality `on` expression. Typed subquery filters, correlations, and derived joins
  reference the root model on the outer side.
- **Derived tables:** FROM and JOIN subqueries are not lateral and cannot reference
  the outer query. For typed builders, the outer or joined model's mapped column
  names must match the output; select every column referenced by the outer query.
- **Output names:** derived columns must have unique names; alias computed and
  aggregate selections.
- **String builders:** use column names and explicit derived-table aliases.
  A string JOIN takes outer and derived columns for equality, or no columns for CROSS JOIN.
  Use `SelectColumn` to select from a specific joined alias.
- **Snapshots:** subqueries are snapshotted when added and share parameter numbering
  with the outer query.
- **Typed projections:** add these operations before a typed projection.
  The projected builder itself exposes filtering, ordering, and selection.

</details>

<details>
<summary>GROUP BY and aggregates</summary>

Supported aggregate functions:

- `Count`
- `Sum`
- `Average`
- `Min`
- `Max`

Example with GROUP BY and HAVING:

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

- `Select` and `Having` accept a function and column selector, for example
  `Select(AggregateFunction.Sum, user => user.Id, alias: "TotalIds")`.
- For `COUNT(*)`, use `Select(AggregateFunction.Count)` or
  `Having(AggregateFunction.Count, operator, value)` without a column.
- `Having(column, operator, value)` filters a grouped column without an aggregate;
  the column must appear in `GroupBy`.
- Counting a column excludes nulls.
- Non-aggregate selected/ordered columns must appear in GROUP BY.
- Outer columns used to correlate a scalar selection must also appear in GROUP BY.
- Repeated HAVING conditions use AND.

</details>

## INSERT, UPDATE, and DELETE

**UPDATE/DELETE require WHERE**, unless explicitly opted into `AllowAllRows()`.
UPDATE requires at least one `Set` before the filter.

<details>
<summary>INSERT, UPDATE, and DELETE examples</summary>

- **Single-row INSERT with RETURNING**

```csharp
var insert = queries.CreateInsert<User>()
    .Value(user => user.Name, "Ada")
    .Returning(user => user.Id)
    .Build();
// INSERT INTO "Users" ("Name") VALUES (@p0) RETURNING "Id"
// @p0 = "Ada"
```

- **Multi-row INSERT**

```csharp
var multiRowInsert = queries.CreateInsert<User>()
    .Columns(user => user.Id, user => user.Name)
    .Values([new User { Id = 1, Name = "Ada" }, new User { Id = 2, Name = "Grace" }])
    .Build();
// INSERT INTO "Users" ("Id", "Name")
// VALUES (@p0, @p1), (@p2, @p3)
```

- **UPDATE with WHERE and RETURNING**

```csharp
var update = queries.CreateUpdate<User>()
    .Set(user => user.Name, "Ada Lovelace")
    .Where(user => user.Id, WhereOperator.Equal, 1)
    .Returning(user => user.Id, user => user.Name)
    .Build();
// UPDATE "Users" SET "Name" = @p0 WHERE "Id" = @p1 RETURNING "Id", "Name"
```

- **DELETE with WHERE and RETURNING**

```csharp
var delete = queries.CreateDelete<User>()
    .Where(user => user.Id, WhereOperator.Equal, 2)
    .Returning(user => user.Id, user => user.Name)
    .Build();
// DELETE FROM "Users" WHERE "Id" = @p0 RETURNING "Id", "Name"
```

- **String targets:**
  - `CreateInsert().Into(...)`
  - `CreateUpdate().Table(...)`
  - `CreateDelete().From(...)`
- **Single-row inserts:** chain `Value(column, value)` calls.
- **Multiple typed rows:** select `Columns` and pass models to `Values`.
  Only selected properties are inserted; values are captured when `Values` is called.
- **Multiple string-based rows:** specify `Into` first, then `Columns` and `Values`.
  Each row must match the insert columns.
- **Fluent stages:** single-row and multi-row styles are separate. Columns precede
  rows; `Build` is exposed only after values are supplied.
- **INSERT RETURNING:** comes after values. Retained earlier stages cannot mix styles or
  alter rows after `Returning`.
  - Supported by SQLite 3.35.0+ and PostgreSQL; execute as a query to read returned rows.
  - Not supported by MySQL.
  - Custom dialects can implement `IInsertReturningDialect` for the same syntax.
- **UPDATE/DELETE RETURNING:** available after a filter or `AllowAllRows()`.
  - UPDATE returns updated values; DELETE returns deleted values.
  - SQLite 3.35.0+ and PostgreSQL are supported; MySQL throws `NotSupportedException`.
  - Execute `Sql` with `Parameters` as a query to read the returned rows.
  - String builders use `.Returning("Id", "Name")`; typed builders use mapped selectors.
  - Repeated calls append columns; empty, invalid, and duplicate columns are rejected.
  - Filters can still be added after `Returning`; write safety remains unchanged.
  - Custom dialects opt in separately with `IUpdateReturningDialect` and
    `IDeleteReturningDialect`.
- **UPDATE/DELETE safety:** `Build` requires a filter or `AllowAllRows()`.
  `AllowAllRows()` preserves existing filters; callers remain responsible for
  predicates and transactions.
- **Grouped filters and EXISTS:** supported by UPDATE and DELETE through group callbacks.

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

Supported model attributes:

- `[Table]`
- `[Column]`
- `[NotMapped]`
- `[Key]`
- `[Required]`
- `[StringLength]`
- `[MaxLength]`
- `[DatabaseGenerated(DatabaseGeneratedOption.Identity)]`
- `[DefaultValue]`

Inference rules:

- Initializers are not defaults.
- Reference properties are nullable unless marked `[Required]` or used as keys,
  regardless of C# nullable annotations.
- Prefer `[StringLength]` for AOT: the `[MaxLength]` constructor can cause a trimming warning.
- Typed `Column(property, type, ...)` overrides inferred type/size options;
  other schema methods also accept selectors.
- Configure unique/foreign keys fluently; they are not inferred from navigation properties.
- Mark non-scalar properties `[NotMapped]`.

</details>

## Dialects

Built-in dialects are stateless and reusable:

| SQL detail | SQLite | PostgreSQL | MySQL 8.0.13+ |
| --- | --- | --- | --- |
| Generated keys | INTEGER PRIMARY KEY AUTOINCREMENT | GENERATED BY DEFAULT AS IDENTITY | AUTO_INCREMENT |
| Boolean / binary | INTEGER / BLOB | BOOLEAN / BYTEA | BOOLEAN / BLOB |
| GUID / date-time | TEXT | UUID / native date-time types | CHAR(36) / DATETIME(6) |
| Text length | TEXT; not enforced | VARCHAR(n) | VARCHAR(n) |

- SQLite and PostgreSQL use double-quoted identifiers; MySQL uses backticks.
- All dialects use named `@p0` parameters.
- Execute PostgreSQL queries through Npgsql.
- Execute MySQL queries through a compatible provider such as MySqlConnector.
- Providers can be used directly or through Dapper.

<details>
<summary>MySQL compatibility and limits</summary>

Use `new MySqlDialect()` for MySQL 8.0.13 or later.

- Unsupported:
  - `FULL JOIN`
  - INSERT/UPDATE/DELETE `RETURNING`
  - Timezone-aware timestamps
  - Intervals
  - Keys on unbounded `TEXT` or `BLOB` (index prefixes are not supported)
- Date and datetime defaults support years 1000–9999.
- Time and datetime defaults support microsecond precision.
- Decimal precision is limited to 65; scale is limited to 30.
- Database settings, index-size limits, and existing schemas may impose additional restrictions.

</details>

<details>
<summary>Custom dialects</summary>

Implement [ISqlDialect](Core/Interfaces/ISqlDialect.cs) to customize:

- Identifier quoting
- Parameter names
- Column types
- Schema literals
- Generated-key clauses

Custom dialect rules:

- Parameter names include their SQL marker and use a zero-based index shared across subqueries.
- Set `AutoIncrementIncludesPrimaryKey` if the generated-key clause declares the primary key.
- Escape SQL correctly and throw for unsupported features.
- Customize SQL details, not clause structure.
- Implement `IJoinTypeDialect` to reject unsupported join types.

</details>

## Debugging and limitations

- `query.ToString()` substitutes values for a **debug-only** preview.
- The preview does not change SQL/parameters and may expose sensitive data.
- Always execute `query.Sql` with `query.Parameters`, not the preview.
- Unsupported preview values and non-finite numbers throw.

Unsupported features:

- Pagination
- CTEs
- UNION
- Arbitrary SQL expressions
- Self/repeated joins
- Schema-qualified identifiers
- Upserts
- OUTPUT
