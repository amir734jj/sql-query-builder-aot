# sql-query-builder-aot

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

[Table("Users")]
public class User
{
    [Key, DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int Id { get; set; }

    [Required, StringLength(100)]
    public string Name { get; set; } = "";

    public int? DepartmentId { get; set; }
}

var cache = new LruQueryCache();
var queries = new SelectQueryBuilder(new SqliteDialect(), cache);
var query = queries.CreateSelect<User>()
    .Select(user => user.Id, user => user.Name)
    .Where(user => user.Name, WhereOperator.Like, "Ada%")
    .OrderBy(user => user.Id)
    .Build();
// SELECT "Id", "Name" FROM "Users" WHERE "Name" LIKE @p0 ORDER BY "Id" ASC
```

`Build()` returns `IBuiltQuery` with `Sql` and `Parameters`. For execution, see the
[SQLite/Dapper.AOT sample](Sample/Program.cs).

Names default to class/property names; `[Table]` and `[Column]` override them.
Most selectors must be direct public instance properties, not nested or `[NotMapped]`.

For strings, use `CreateSelect().Select("Id", "Name").From("Users")`.
All factories have typed and string-based versions.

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

SQLite, PostgreSQL, and MySQL also support restricted forms intended to preserve
C# behavior for correctly mapped values:

```csharp
var values = queries.CreateSelect<User>()
    .Select(user => new
    {
        Remainder = user.Id % 3,
        Negative = -(long)user.Id,
        Absolute = Math.Abs((long)user.Id),
        Label = user.Name ?? "unknown",
        Category = user.Id > 0 ? "positive" : "other"
    })
    .Build();
// SELECT "Id" % @p0 AS "Remainder", -CAST("Id" AS INTEGER) AS "Negative",
// CAST("Id" AS INTEGER) AS "Absolute", COALESCE("Name", @p1) AS "Label",
// CASE WHEN "Id" > @p2 THEN @p3 ELSE @p4 END AS "Category" FROM "Users"
```

Modulo requires an `int` or `long` property or literal and a positive literal
divisor. Widening integer casts to `int` or `long` are supported; narrowing and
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

var dto = queries.CreateSelect<User>()
    .Select(user => new UserResult { Taha = user.Name, NextId = user.Id + 1 })
    .OrderBy(x => x.NextId)
    .Build();
// SELECT "Name" AS "Taha", ("Id" + @p0) AS "NextId"
// FROM "Users" ORDER BY "NextId" ASC
```

`UserResult` needs public properties matching the initializer. The first typed
projection snapshots the source query and creates a subquery; subsequent `Where`,
`OrderBy`, and `Select` reference projected properties. If the second `Select`
is omitted, all projected properties are returned. Source joins, filters, and
grouping must be configured before this projection. Unsupported expressions are
rejected.

**Breaking change:** to select a single source property without a typed
projection, use `.Select([user => user.Name])`. This disambiguates it from the
typed projection overload. Multiple source properties remain
`.Select(user => user.Id, user => user.Name)`.
Native AOT preserves public projection properties through the typed overload.
C# emits expression-tree APIs marked as trimming-sensitive for object projections,
so publishing code containing these lambdas can still produce IL2026 warnings;
test the published application for each projection shape.

</details>

## Factory and caching

Reuse `SelectQueryBuilder(dialect, cache)`, but create a separate
mutable builder for each query. Use `new PostgreSqlDialect()` for PostgreSQL.

[IQueryCache](Core/Interfaces/IQueryCache.cs) stores SQL strings keyed by query
structure and dialect. For built-in dialects, cache hits reuse SQL without
rendering it again; parameter values remain on each built query and are not
cached. CREATE TABLE default literals are part of the cached statement and key.
Custom dialects bypass SQL caching because their behavior may be mutable.
Caches that return a different string instance for each hit may require
rendering again to reconstruct parameter offsets.
Cache-key generation also has a cost and can be slower than rendering simple
queries; benchmark your workload or use `NoCacheQueryCache`.
[LruQueryCache](Core/Caching/LruQueryCache.cs) and
[FifoQueryCache](Core/Caching/FifoQueryCache.cs) are thread-safe and shareable
across dialects. Both default to 10 entries and accept a positive `maxSize`
constructor argument. When full, LRU evicts the least recently used entry;
FIFO evicts the earliest inserted entry, regardless of access.
`LruQueryCache` replaces `InMemoryQueryCache`. An evicted entry can be computed
again, even while an earlier computation of that key is still running.
`IQueryCache.GetOrAdd` uses ordinal, case-sensitive string keys and string values.

Model mappings and inferred schemas use a separate
[IMetadataCache](Core/Interfaces/IMetadataCache.cs). Each `SelectQueryBuilder`
creates an unbounded [InMemoryMetadataCache](Core/Caching/InMemoryMetadataCache.cs)
by default; pass one as the third constructor argument to share or customize it.
Metadata caches must be thread-safe, compare keys ordinally, and preserve each
cached key's value type. Builder-generated metadata keys are opaque and stable
only within the current process.

To implement a custom bounded eviction strategy, derive from
[BoundedQueryCache](Core/Caching/BoundedQueryCache.cs) and override
`SelectEvictionKey`. Optional access, insertion, and eviction hooks can maintain
strategy-specific state. Strategy members run under the cache lock and must not
reenter the cache, retain the key enumeration, or block on other cache users.
For example, this strategy evicts the most recently used entry:

```csharp
public sealed class MostRecentlyUsedCache(int maxSize = 10) : BoundedQueryCache(maxSize)
{
    protected override bool UpdateOrderOnAccess => true;

    protected override string SelectEvictionKey(IEnumerable<string> keys) => keys.Last();
}
```

<details>
<summary>Using NoCacheQueryCache</summary>

Use `NoCacheQueryCache` to avoid retaining SQL strings. Model metadata is still
cached separately:

```csharp
var queries = new SelectQueryBuilder(new SqliteDialect(), new NoCacheQueryCache());
// (none; this example configures a builder only)
```

</details>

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
}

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
// SELECT "Id" FROM "Users"
// WHERE EXISTS (SELECT 1 FROM "Departments"
// WHERE "DepartmentId" = "Id" AND "Name" = @p0)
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
// SELECT "Name", (SELECT COUNT(*) FROM "Departments"
// WHERE "DepartmentId" = "DepartmentId") AS "DepartmentCount" FROM "Users"

var departmentCompany = queries.CreateSelect<User>()
    .Select([user => user.Name])
    .SelectSubquery<Department>(departments => departments
        .SelectSubquery<Company>(companies => companies.Select([company => company.Name]),
            "CompanyName", (department, company) => department.CompanyId == company.Id),
        "Company", (user, department) => user.DepartmentId == department.Id)
    .Build();
// SELECT "Name", (SELECT (SELECT "Name" FROM "Companies"
// WHERE "Department"."CompanyId" = "Company"."Id") AS "CompanyName"
// FROM "Departments" AS "Department"
// WHERE "User"."DepartmentId" = "Department"."Id") AS "Company" FROM "Users"

var filteredSource = queries.CreateSelect<User>()
    .FromSubquery<User>(sub => sub.Select(user => user.Id, user => user.Name)
        .Where(user => user.Id, WhereOperator.GreaterThan, 0))
    .Select([user => user.Name])
    .Build();
// SELECT "Name" FROM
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
    .Value(user => user.Id, 1)
    .Value(user => user.Name, "Ada")
    .Returning(user => user.Id, user => user.Name)
    .Build();
// INSERT INTO "Users" ("Id", "Name") VALUES (@p0, @p1)
// RETURNING "Id", "Name"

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
