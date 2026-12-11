# Sql-Query-Builder-AOT

[![NuGet publishing](https://github.com/amir734jj/sql-query-builder-aot/actions/workflows/publish-nuget.yml/badge.svg)](https://github.com/amir734jj/sql-query-builder-aot/actions/workflows/publish-nuget.yml)
[![Tests and benchmarks](https://github.com/amir734jj/sql-query-builder-aot/actions/workflows/ci.yml/badge.svg)](https://github.com/amir734jj/sql-query-builder-aot/actions/workflows/ci.yml)
[![NuGet Status](https://img.shields.io/nuget/v/SqlQueryBuilderAot.svg)](https://www.nuget.org/packages/SqlQueryBuilderAot/)

A .NET Standard 2.1 SQL query builder with Native AOT support. It generates SQL
and parameters; it does not open connections or execute queries. Execute the
results with [Dapper.AOT](https://github.com/DapperLib/DapperAOT) or your database
provider. Supports .NET Core 3.0+ and .NET 5+, but not legacy .NET Framework.

## Supported functionality

- **[Typed and string-based queries](#quick-start):** mapped model properties or
  explicit table/column names, parameterized values, escaped identifiers, and schema mappings.
- **[SELECT and filtering](#filtering-and-select-features):** comparisons, boolean
  expression predicates, grouped AND/OR conditions, IN/NOT IN collections, LIKE,
  BETWEEN, null checks, DISTINCT, and ORDER BY.
- **[Pagination](#pagination) and [projections](#projections-and-expressions):** LIMIT/OFFSET, anonymous and
  result-model projections, arithmetic, string functions, date expressions, and coalescing.
- **[Joins, CTEs, and subqueries](#filtering-and-select-features):** INNER/LEFT/RIGHT/FULL/CROSS
  joins where supported, composite join keys, self/repeated joins with aliases,
  ordinary and recursive CTEs,
  named join filters, EXISTS/NOT EXISTS, IN and scalar subqueries, nested correlations,
  and FROM/JOIN derived tables.
- **[UNION and UNION ALL](#filtering-and-select-features):** combine compatible
  SELECT results, with or without duplicate removal.
- **[Grouping and aggregates](#filtering-and-select-features):** GROUP BY, HAVING,
  COUNT, SUM, AVG, MIN, and MAX, including `COUNT(DISTINCT column)`.
- **[INSERT, UPDATE, and DELETE](#insert-update-and-delete):** single-row and batch
  inserts, filtered writes, explicit all-row writes, and RETURNING where supported.
- **[Upserts](#insert-update-and-delete):** conflict targets, DO NOTHING,
  updates from incoming or explicit values, and MySQL/MariaDB duplicate-key updates.
- **[JSON queries](#filtering-and-select-features) and
  [writes](#insert-update-and-delete):** text extraction, JSON-path filters,
  document inserts/replacements, and partial path updates.
- **[CREATE TABLE](#create-table):** explicit columns, defaults, generated keys,
  primary/unique keys, and foreign keys.
- **[CREATE INDEX](#create-index):** composite, unique, sorted, and partial indexes
  where supported.
- **[ALTER TABLE](#alter-table):** add/drop/rename columns, rename tables, and
  change types, nullability, or constraints where supported.
- **[DROP TABLE and DROP INDEX](#drop-table-and-drop-index):** typed or named targets
  with existence guards where supported.
- **[Caching](#factory-and-caching):** reusable factories, separate query-plan and
  metadata caches, configurable memory caching, and uncached operation.
- **[Query plans and optimization](#query-plans-and-optimization):** build and render
  plans separately, with optional optimizations and configurable pipelines.
- **[Dialects](#dialects):** SQLite, PostgreSQL, MySQL 8.0.13+, MariaDB 13.0+,
  and custom dialect contracts.
- **[Compile-time diagnostics](#compile-time-diagnostics):** bundled analyzer checks
  for invalid selectors, predicates, projections, writes, schema definitions, and dialect combinations;
  examples appear under [SELECT features](#filtering-and-select-features).
- **[Debug previews](#debugging-and-limitations):** formatted SQL and optional
  parameter substitution for inspection.
- **Native AOT:** expression inspection without expression compilation or runtime
  code generation.

## Guide

- **Getting started:** [Quick start](#quick-start) and [query examples and model mappings](#query-examples-and-model-mappings).
- **Building queries:** [Projections and expressions](#projections-and-expressions),
  [SELECT and filtering](#filtering-and-select-features), and [INSERT, UPDATE, and DELETE](#insert-update-and-delete).
- **Schema changes:** [CREATE TABLE](#create-table), [CREATE INDEX](#create-index),
  [ALTER TABLE](#alter-table), and [DROP TABLE / INDEX](#drop-table-and-drop-index).
- **Configuration:** [Query plans and optimization](#query-plans-and-optimization)
  and [factory and caching](#factory-and-caching).
- **Reference:** [Dialects](#dialects), [compile-time diagnostics](#compile-time-diagnostics),
  and [debugging and limitations](#debugging-and-limitations).
- **Development:** [Benchmarks](#benchmarks) and [database integration tests](#database-integration-tests).

## Quick start

Install the package:

```bash
dotnet add package SqlQueryBuilderAot
```

Import `SqlQueryBuilderAot` and choose a dialect:

<details open>
<summary>PostgreSQL quick-start: filter users by name and order by ID</summary>

```csharp
using SqlQueryBuilderAot;
using SqlQueryBuilderAot.Caching.Metadata;
using SqlQueryBuilderAot.Caching.Query;
using SqlQueryBuilderAot.Dialects;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Rendering.Plans;
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq;

var queryBuilder = new SqlQueryBuilder(new PostgreSqlDialect());
var query = queryBuilder.CreateSelect<User>()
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

    public DateTime CreatedAt { get; set; }

    public bool IsActive { get; set; }

    public int Score { get; set; }

    [NotMapped]
    public string Hidden { get; set; } = "";
}
```

</details>

`Build()` returns an `IBuiltQuery` containing `Sql` and `Parameters`. Pass both
to your database provider. You do not need to configure a query plan or optimizer
to use the builder.

## Query plans and optimization

Use `BuildPlan()` when you want to inspect or optimize a query before rendering
it. This returns a resolved, dialect-neutral `QueryPlan`.

The package includes `QueryPlanOptimizer`, an optional optimizer for SELECT,
UPDATE, and DELETE plans. It removes equivalent predicates within AND branches,
including repeated scalar expressions, while preserving query semantics. It does
not infer string matches from equality. The examples below show how to render a
plan directly, optimize it, or configure a pipeline.

<details>
<summary>Build a plan and render it directly</summary>

```csharp
var plan = queryBuilder.CreateSelect<User>()
    .Select(user => user.Id)
    .Where(user => user.Name, WhereOperator.Equal, "Ada")
    .BuildPlan();

var query = new SqlQueryRenderer(new PostgreSqlDialect()).Render(plan);
// SELECT "Id" FROM "Users" WHERE "Name" = @p0
// @p0 = "Ada"
```

The renderer selects identifier quoting, parameter placeholders, and supported
SQL syntax for its dialect.

</details>

<details>
<summary>Optimize a plan explicitly</summary>

```csharp
var optimizer = new QueryPlanOptimizer();
var renderer = new SqlQueryRenderer(new PostgreSqlDialect());

var plan = queryBuilder.CreateSelect<User>()
    .Select(user => user.Id)
    .Where(user => user.Name, WhereOperator.Equal, "Ada")
    .BuildPlan();

var query = renderer.Render(optimizer.Optimize(plan));
// SELECT "Id" FROM "Users" WHERE "Name" = @p0
// @p0 = "Ada"
```

No optimization runs unless you call the optimizer.

</details>

<details>
<summary>Configure a query pipeline with optimization and caches</summary>

```csharp
var pipeline = new SqlQueryPipeline(new PostgreSqlDialect())
    .SetOptimizers(new QueryPlanOptimizer())
    .SetQueryCache(new DictionaryQueryCache())
    .SetMetadataCache(new DictionaryMetadataCache());

var query = pipeline.Build(builder =>
    builder.CreateSelect<User>()
        .Select([user => user.Id])
        .Where(user => user.Name, WhereOperator.Equal, "Ada"));
// SELECT "Id" FROM "Users" WHERE "Name" = @p0
// @p0 = "Ada"
```

The pipeline accepts a builder callback, a completed builder, or an existing
`QueryPlan`. Optimizer stages run in order; query-plan and metadata caches use
dictionary-backed implementations unless replaced.

</details>

### Optimization rules and limitations

| Optimization | Before (values inlined) | After (values inlined) |
| --- | --- | --- |
| Constant predicates | `WHERE 1 = 1 AND "Id" = 7` | `WHERE "Id" = 7` |
| Constant integer comparisons | `WHERE 7 > 6 AND "Id" = 7` | `WHERE "Id" = 7` |
| Double negation | `WHERE NOT (NOT ("Id" > 7))` | `WHERE "Id" > 7` |
| Duplicate AND predicates | `WHERE "Id" = 7 AND "Id" = 7` | `WHERE "Id" = 7` |
| Duplicate OR branches | `WHERE "Id" = 7 OR "Id" = 7` | `WHERE "Id" = 7` |
| Reordered duplicate AND branches | `WHERE ("Id" = 7 AND "Name" = 'Ada') OR ("Name" = 'Ada' AND "Id" = 7)` | `WHERE ("Id" = 7 AND "Name" = 'Ada')` |
| Duplicate arithmetic predicates | `WHERE ("Id" * 2) > 7 AND ("Id" * 2) > 7` | `WHERE ("Id" * 2) > 7` |
| Duplicate supported function predicates | `WHERE FLOOR("Score") > 1 AND FLOOR("Score") > 1` | `WHERE FLOOR("Score") > 1` |
| Duplicate IN values | `WHERE "Id" IN (7, 7, 8)` | `WHERE "Id" IN (7, 8)` |
| Single-value IN | `WHERE "Id" IN (7)` | `WHERE "Id" = 7` |
| Single-value NOT IN | `WHERE "Id" NOT IN (7)` | `WHERE "Id" <> 7` |
| Duplicate grouping | `GROUP BY "Id", "Id"` | `GROUP BY "Id"` |
| Zero offset | `LIMIT 10 OFFSET 0` | `LIMIT 10` |
| Duplicate ordering | `ORDER BY "Id" ASC, "Id" ASC` | `ORDER BY "Id" ASC` |
| Unused FROM columns (only `"d"."Id"` used outside) | `FROM (SELECT "Id", "Name" FROM "Users") AS "d"` | `FROM (SELECT "Id" FROM "Users") AS "d"` |
| Unused JOIN columns (only `"d"."Id"` used outside) | `JOIN (SELECT "Id", "Name" FROM "Departments") AS "d" ON "u"."DepartmentId" = "d"."Id"` | `JOIN (SELECT "Id" FROM "Departments") AS "d" ON "u"."DepartmentId" = "d"."Id"` |

Predicate optimizations also apply to UPDATE and DELETE plans. An explicit write
filter that simplifies to true remains as `WHERE 1 = 1`.

Constant comparison folding is limited to matching integer parameter types that
fit in a signed 64-bit integer; other comparisons remain in SQL. Duplicate
membership values are removed only when their types and representations match.
Arithmetic deduplication handles matching `+`, `-`, `*`, `COALESCE`, string
contains/starts-with/ends-with/replace, floor, ceiling, and truncate expressions;
division and other functions are left unchanged. Projection pruning applies only
to eligible derived queries without shape-sensitive features such as `DISTINCT`,
grouping, ordering, or unions. References inside nested derived sources are
retained, and a correlated wildcard prevents pruning of that source. Raw SQL
in an outer or nested query conservatively prevents pruning of potentially
referenced derived sources.

## Query examples and model mappings

Examples reuse `queryBuilder` and `User` from the [quick start](#quick-start).
Unless noted otherwise, they use PostgreSQL.

### Reading the examples

<details>
<summary>SQL comments, dialect differences, and parameter conventions</summary>

- SQL comments show the generated statement and its parameter values.
- When dialects differ only in identifier quoting, the example shows PostgreSQL
  SQL once. Other syntax differences are labeled by dialect.
- Unsupported operations are marked as generating no SQL. Parameter values are
  shared unless a dialect needs a different parameter layout.

</details>

### Model mappings

- Names default to class/property names; `[Table]` and `[Column]` override them.
- Most selectors must be direct public instance properties, not nested or `[NotMapped]`.

<details>
<summary>Schema-qualified names and SQLite mapping rules</summary>

- `[Table("Users", Schema = "sales")]` explicitly targets `"sales"."Users"` (or
  `` `sales`.`Users` `` for MySQL/MariaDB). Each part is quoted separately.
  The mapping applies to typed SELECTs, joins, subqueries, writes, CREATE TABLE,
  ALTER TABLE, and foreign-key references. Omit `Schema` to keep names unqualified.
  In SQLite, `Schema` names `main`, `temp`, or an attached database; foreign keys
  must stay within the same database. Name-based APIs still treat dotted strings
  as literal identifiers, not schema-qualified names.

</details>

### String-based queries

<details>
<summary>Select columns by name</summary>

```csharp
var byName = queryBuilder.CreateSelect().Select("Id", "Name").From("Users")
    .Where("Id", WhereOperator.Equal, 7).Build();
// SELECT "Id", "Name" FROM "Users" WHERE "Id" = @p0
// @p0 = 7
```

Use `.SelectAll()` (an alias for `.Select("*")`) on typed or name-based builders
for `SELECT *`, or `.SelectColumn("*", "u")` for
`SELECT "u".*` from a source with alias `u`. Wildcards have an unknown output
shape and cannot be used where a single column or uniquely named derived-table
columns are required. For a literal column named `*`, use
`.SelectColumn("*", "u", "outputName")`.

</details>

### Pagination

<details>
<summary>Return an ordered page of results</summary>

Use `Limit` and `Offset` on string-based, typed, or projected SELECT builders:

```csharp
var page = queryBuilder.CreateSelect<User>()
    .Select(user => user.Id, user => user.Name)
    .OrderBy(user => user.Id)
    .Limit(10).Offset(20).Build();
// SELECT "Id", "Name" FROM "Users" ORDER BY "Id" ASC LIMIT @p0 OFFSET @p1
// @p0 = 10, @p1 = 20
```

- Counts must be non-negative; `Limit(0)` returns no rows.
- `Offset` requires `Limit` before building, for portability across all supported dialects.
- MySQL/MariaDB reject `Limit` directly inside an IN/NOT IN subquery. Use a limited
  FROM subquery inside the membership subquery instead.
- `Limit` and `Offset` can each be specified only once per query. Repeated calls
  throw `InvalidOperationException`; duplicates visible in a fluent chain also produce
  the `SQLAOT010` compile-time error when the analyzer is enabled.
- Use `OrderBy` for predictable pages. Create a new builder for each page.
- Pagination in a subquery applies to that subquery; pagination after a typed projection
  applies to the outer query.

</details>

## Projections and expressions

Select calculated values or project rows into an anonymous object or result model.
Supported expressions are translated to SQL, not executed as C# code.

<details>
<summary>Supported expressions and typed projection examples</summary>

```csharp
var nextIds = queryBuilder.CreateSelect<User>()
    .Select(user => user.Id + 1, alias: "NextId")
    .Build();
// SELECT ("Id" + @p0) AS "NextId" FROM "Users"
// @p0 = 1
```

- **Arithmetic:** numeric properties, literal constants, and captured numeric
  fields support:
  - `+`
  - `-`
  - `*`
  - `/`
- Arithmetic follows database division and overflow rules.

Also supported with restricted operands:

- **Modulo:** an `int` or `long` property or literal with a positive literal divisor.
- **Casts:** widening integer casts to `int` or `long`; narrowing and
  floating-point casts are rejected.
- **Negation and `Math.Abs`:** operands proven not to overflow, such as a widening
  cast or supported modulo expression.
- **Numeric functions:** decimal/double `Math.Floor`, `Math.Ceiling`,
  `Math.Truncate`, `Math.Round(value[, digits][, mode])`, `Math.Min`, and
  `Math.Max`.
  Rounding emulates .NET's default `MidpointRounding.ToEven`, or explicit
  `AwayFromZero`, rather than using the database's native midpoint rule.
  Digits must be 0..28 for decimal or 0..15 for double; other rounding modes
  are rejected. Digits and modes may be constants or captured fields.
  Scaling and intermediate arithmetic remain subject to database precision,
  range, and overflow limits: SQLite uses binary floating point, so decimal
  results can have small representation errors, and large values or many
  fractional digits are not guaranteed to match .NET exactly.
- **Bitwise operators:** `&`, `|`, `^`, and `~` on signed `int`/`long`,
  including nullable operands. Results preserve signed widths across dialects;
  nullable operands propagate SQL nulls. Unsigned operands, enum flags, and
  shifts are not supported.
- **Nullable helpers:** `.HasValue`, `.Value`, and `GetValueOrDefault([fallback])`
  for supported scalar values. Defaults support numeric, boolean, `DateTime`,
  and `DateTimeOffset` values. Like other SQL expressions, `.Value` propagates
  null rather than throwing a CLR nullable-value exception.
- **Coalescing:**
  - Strings
  - Numeric and boolean values
  - Dates
- **Conditional expressions:**
  - Supported scalar results, including numeric and boolean values
  - Boolean properties/fields, `!`, `&&`, `||`, and supported numeric/date
    comparisons, including nullable comparisons
  - Lifted equality and relational tests preserve C# null behavior inside the
    conditional; SQL execution does not guarantee CLR exception or evaluation order
- **String expressions:**
  - Concatenation with `+` or `string.Concat` (two to four string operands,
    or an inline string array)
  - `ToUpper()`
  - `ToLower()`
  - `Trim()`
  - `Length`
  - `string.IsNullOrEmpty` and `string.IsNullOrWhiteSpace`
  - `Substring(start[, length])`
  - `Contains`
  - `StartsWith`
  - `EndsWith`
  - `Contains`, `StartsWith`, and `EndsWith` overloads with
    `StringComparison.Ordinal` or `StringComparison.OrdinalIgnoreCase`.
    Culture-aware comparison modes are unsupported. Ignore-case matching uses
    dialect SQL casing functions, so non-ASCII behavior can vary by database
    (SQLite's built-in `UPPER` is ASCII-only).
  - Two-argument `Replace(string, string)` and `Replace(char, char)`, with
    constant or captured search/replacement fields. Matching is case-sensitive
    and literal, not a collation-sensitive comparison or a wildcard pattern.
    A null replacement removes matches; a null/empty search value is rejected.
- **Date expressions:**
  - `DateTime`/`DateOnly` parts:
    - `Year`
    - `Month`
    - `Day`
  - `DateTime` parts:
    - `Hour`
    - `Minute`
    - `Second`
  - Date addition:
    - `AddDays`
    - `AddMonths`
    - `AddYears`
    - `AddHours`, `AddMinutes`, `AddSeconds` on `DateTime`

  Month and year addition clamp to the final day of the target month,
  matching .NET behavior.
- **DateTimeOffset:**
  - Scalar projections
  - Coalescing
  - Date parts
  - `AddDays`
  - `AddMonths`
  - `AddYears`
  - `AddHours`, `AddMinutes`, `AddSeconds`

  Date parts and date addition use **UTC**, not the original offset,
  on SQLite and PostgreSQL; addition returns a UTC value. MySQL/MariaDB reject
  these operations because they lack a timezone-aware timestamp type.
- Date expressions can be nested. Date precision and range follow the database;
  SQLite date arithmetic currently returns whole seconds.
- Concatenation treats null strings as empty, supports captured string fields,
  and rejects object/numeric formatting overloads rather than silently applying
  database-specific formatting.
- Configuration arguments (date offsets, rounding digits/modes, string search
  values) must be constants or captured fields. Numeric functions and nullable
  fallbacks also accept supported scalar expressions. Captured numeric and
  boolean fields are parameterized when constructing the query, without invoking
  property getters or arbitrary methods; reconstruct the query to read changed
  captured values. Captured date fields can also be used as date values.
  Existing boolean-predicate capture behavior is unchanged.

Captured string concatenation and nested arithmetic can be combined in a projection:

```csharp
var suffix = " (user)";
var labels = queryBuilder.CreateSelect<User>()
    .Select(user => new
    {
        Label = string.Concat(user.Name, suffix),
        NextDepartment = (user.DepartmentId + 1) ?? 0,
    })
    .Build();
// PostgreSQL:
// SELECT "projection"."Label", "projection"."NextDepartment" FROM (SELECT (COALESCE("Name", '') ||
// COALESCE(@p0, '')) AS "Label", COALESCE(("DepartmentId" + @p1), @p2) AS "NextDepartment" FROM "Users") AS
// "projection"
//
// SQLite:
// SELECT "projection"."Label", "projection"."NextDepartment" FROM (SELECT (COALESCE("Name", '') ||
// COALESCE(@p0, '')) AS "Label", COALESCE(("DepartmentId" + @p1), @p2) AS "NextDepartment" FROM "Users") AS
// "projection"
//
// MariaDB:
// SELECT `projection`.`Label`, `projection`.`NextDepartment` FROM (SELECT CONCAT(COALESCE(`Name`, ''),
// COALESCE(@p0, '')) AS `Label`, COALESCE((`DepartmentId` + @p1), @p2) AS `NextDepartment` FROM `Users`) AS
// `projection`
// @p0 = " (user)", @p1 = 1, @p2 = 0
```

Supported expressions also work as typed filter and ordering selectors:

```csharp
var query = queryBuilder.CreateSelect<User>()
    .Where(user => user.Name.StartsWith("Ada"), WhereOperator.Equal, true)
    .OrderBy(user => user.Name.ToUpper())
    .Select(user => new
    {
        Name = user.Name.Trim(),
        Length = user.Name.Length,
        NextMonth = user.CreatedAt.AddMonths(1),
    })
    .Build();
// PostgreSQL:
// SELECT "projection"."Name", "projection"."Length", "projection"."NextMonth" FROM (SELECT TRIM("Name") AS
// "Name", (SELECT length(utf16_value) + length(regexp_replace(utf16_value, '[^𐀀-􏿿]', '', 'g')) FROM
// (SELECT "Name" AS utf16_value) AS utf16) AS "Length", ("CreatedAt" + (@p0 * INTERVAL '1 month')) AS
// "NextMonth" FROM "Users" WHERE left("Name", char_length(@p1)) = @p2 ORDER BY UPPER("Name") ASC) AS
// "projection"
// @p0 = 1, @p1 = "Ada", @p2 = "Ada"
//
// SQLite:
// SELECT "projection"."Name", "projection"."Length", "projection"."NextMonth" FROM (SELECT TRIM("Name") AS
// "Name", (WITH RECURSIVE chars(source, position, units) AS (SELECT "Name", 1, 0 UNION ALL SELECT source,
// position + 1, units + CASE WHEN unicode(substr(source, position, 1)) > 65535 THEN 2 ELSE 1 END FROM chars
// WHERE position <= length(source)) SELECT units FROM chars WHERE position > length(source)) AS "Length",
// (date("CreatedAt", 'start of month', printf('%+d months', @p0), printf('%+d days',
// min(CAST(strftime('%d', "CreatedAt") AS INTEGER) - 1, CAST(strftime('%d', date("CreatedAt",
// 'start of month', printf('%+d months', @p1), '+1 month', '-1 day')) AS INTEGER) - 1))) || ' ' ||
// time("CreatedAt")) AS "NextMonth" FROM "Users" WHERE substr("Name", 1, length(@p2)) = @p3 ORDER BY
// UPPER("Name") ASC) AS "projection"
// @p0 = 1, @p1 = 1, @p2 = "Ada", @p3 = "Ada"
//
// MariaDB:
// SELECT `projection`.`Name`, `projection`.`Length`, `projection`.`NextMonth` FROM (SELECT TRIM(`Name`) AS
// `Name`, (LENGTH(CONVERT(`Name` USING utf16le)) / 2) AS `Length`, (DATE_ADD(`CreatedAt`, INTERVAL @p0
// MONTH)) AS `NextMonth` FROM `Users` WHERE BINARY left(`Name`, char_length(@p1)) = BINARY @p2 ORDER BY
// UPPER(`Name`) ASC) AS `projection`
// @p0 = 1, @p1 = "Ada", @p2 = "Ada"
```

Use an anonymous type or a result model to reference projected properties:

```csharp
var projected = queryBuilder.CreateSelect<User>()
    .Select(user => new { Taha = user.Name, NextId = user.Id + 1 })
    .Where(x => x.NextId, WhereOperator.GreaterThan, 1)
    .Select(x => x.Taha)
    .Build();
// SELECT "projection"."Taha" FROM (SELECT "Name" AS "Taha", ("Id" + @p0) AS "NextId" FROM "Users") AS
// "projection" WHERE "projection"."NextId" > @p1
// @p0 = 1, @p1 = 1
```

- Configure source joins, filters, and grouping before projecting.
- Omit the second `Select` to return all projected properties.
- Result-model properties must match the initializer.
- For a single source property without a typed projection, use
  `.Select([user => user.Name])` to disambiguate the overload.
- `.Select(user => user.Property)` selects the typed-projection overload, even when
  the property is a class. The bundled analyzer rejects this with compile-time error
  `SQLAOT003`: construct an anonymous object/result model, or use the column syntax above.
- For multiple source properties, use `.Select(user => user.Id, user => user.Name)`.
- Object-projection lambdas can produce IL2026 warnings; verify them when publishing AOT.
- Decimal `+`, `-`, `*`, and `/` expressions are supported under Native AOT;
  the query builder preserves the operator metadata needed to construct their expression trees.

</details>

## Factory and caching

Reuse the factory and caches, but create a new mutable builder for each query.

<details>
<summary>Default caches and factory configuration</summary>

Both cache arguments are optional. Omitted or `null` arguments create a
`DictionaryQueryCache` and `DictionaryMetadataCache`, respectively, for that factory.
These dictionary caches have no expiration or size limits. Pass either cache
independently when customization is needed:

```csharp
var defaults = new SqlQueryBuilder(new PostgreSqlDialect());
var customQueries = new SqlQueryBuilder(new PostgreSqlDialect(), queryCache: new MemoryQueryCache());
var customMetadata = new SqlQueryBuilder(new PostgreSqlDialect(), metadataCache: new NoCacheMetadataCache());
// No SQL generated: these statements configure factories only.
```

</details>

<details>
<summary>Reusing query and metadata caches</summary>

```csharp
var queryCache = new MemoryQueryCache();
var metadataCache = new DictionaryMetadataCache();
var queryBuilder = new SqlQueryBuilder(new PostgreSqlDialect(), queryCache, metadataCache);

var ada = queryBuilder.CreateSelect<User>()
    .Select([user => user.Id])
    .Where(user => user.Name, WhereOperator.Equal, "Ada")
    .Build();
// SELECT "Id" FROM "Users" WHERE "Name" = @p0
// @p0 = "Ada"

var grace = queryBuilder.CreateSelect<User>()
    .Select([user => user.Id])
    .Where(user => user.Name, WhereOperator.Equal, "Grace")
    .Build();
// SELECT "Id" FROM "Users" WHERE "Name" = @p0
// @p0 = "Grace"

// ada:
// SELECT "Id" FROM "Users" WHERE "Name" = @p0
// @p0 = "Ada"
// grace:
// SELECT "Id" FROM "Users" WHERE "Name" = @p0
// @p0 = "Grace"
```

- Same SQL shape, separate parameter values. `NULL` can change the shape.
- DDL defaults and CHECK values are literals, so changing them changes cached SQL.

</details>

<details>
<summary>Choosing cached or uncached query plans</summary>

Use in-memory SQL-plan caching or disable caching:

```csharp
var queryCache = new DictionaryQueryCache();
var noCache = new NoCacheQueryCache();
var metadataCache = new DictionaryMetadataCache();
var queryBuilder = new SqlQueryBuilder(new PostgreSqlDialect(), queryCache, metadataCache);
var uncached = new SqlQueryBuilder(new PostgreSqlDialect(), noCache, new NoCacheMetadataCache());
// No SQL generated: these statements configure factories and caches only.
```

- `DictionaryQueryCache` retains plans without expiration or size limits.
- `MemoryQueryCache` uses `IMemoryCache`, allowing size and expiration policies.
- SQL caching is bypassed unless the dialect implements `IDialectCapabilities`
  and provides a stable `CacheKey`.

</details>

<details>
<summary>Dependency-injection application setup</summary>

This example also requires the `Microsoft.Extensions.DependencyInjection` package.

```csharp
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddMemoryCache();
services.AddSingleton<SqlQueryBuilder>(provider =>
    new SqlQueryBuilder(
        new PostgreSqlDialect(),
        new MemoryQueryCache(provider.GetRequiredService<IMemoryCache>()),
        new DictionaryMetadataCache()));

await using var provider = services.BuildServiceProvider();
var queryBuilder = provider.GetRequiredService<SqlQueryBuilder>();
// No SQL generated: this registers and resolves the query-builder factory.
```

`SqlQueryBuilder` is a reusable singleton that holds the dialect and shared caches. Each
`Create...` call returns a fresh mutable statement builder, so do not reuse statement builders
across unrelated operations.

</details>

<details>
<summary>Metadata and custom caching</summary>

Model metadata uses a separate cache, even with `NoCacheQueryCache`. Share it
between factories when needed:

```csharp
var metadata = new DictionaryMetadataCache();
var firstFactory = new SqlQueryBuilder(new PostgreSqlDialect(), new MemoryQueryCache(), metadata);
var secondFactory = new SqlQueryBuilder(new PostgreSqlDialect(), new MemoryQueryCache(), metadata);
// No SQL generated: these factories share a metadata cache.
```

The metadata cache is required and can be shared across query builders. See
[IMetadataCache](Core/Interfaces/Caching/IMetadataCache.cs) for custom implementations.

- For a fully custom SQL cache, implement [IQueryCache](Core/Interfaces/Caching/IQueryCache.cs)
  with thread-safe, ordinal string keys and `CachedQueryPlan` values containing SQL,
  parameter names, and SQL offsets.

</details>

## Benchmarks

<details>
<summary>Benchmark results and charts</summary>

<!-- benchmark-results:start -->
Results for [commit `09f77711ad13`](https://github.com/amir734jj/sql-query-builder-aot/commit/09f77711ad13a857304a6d85c6b36d96fe11c0d5):
INTEL XEON PLATINUM 8573C, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon), .NET 11.0.1 (11.0.1, 11.0.126.57004),
SDK 11.0.101, BenchmarkDotNet 0.16.0-preview.2.
One launch, 5 warmups, 30 measurements; mean time and managed allocation per operation.

| Library | Simple SELECT | Correlated EXISTS |
| --- | --: | --: |
| This library, no SQL cache | 2.84 us / 5.32 KB | 7.06 us / 11.93 KB |
| This library, memory cache hit | 3.31 us / 6.05 KB | 7.16 us / 11.82 KB |
| SqlKata | 6.56 us / 13.72 KB | 31.29 us / 58.06 KB |
| Dapper.SqlBuilder | 0.33 us / 1.04 KB | 0.47 us / 1.87 KB |
| EF Core SQLite | 12.36 us / 7.95 KB | 27.95 us / 16.73 KB |

```mermaid
%%{init: {'xyChart': {'height': 300}}}%%
xychart-beta vertical
    title "Simple SELECT - time"
    x-axis ["AOT uncached", "AOT cached", "SqlKata", "Dapper", "EF Core"]
    y-axis "Mean time (us)" 0 --> 13
    bar [2.83800283109225, 3.30738742052276, 6.5569305267334, 0.329114294926325, 12.3553716217041]
```

```mermaid
%%{init: {'xyChart': {'height': 300}}}%%
xychart-beta vertical
    title "Simple SELECT - allocation"
    x-axis ["AOT uncached", "AOT cached", "SqlKata", "Dapper", "EF Core"]
    y-axis "Managed allocation (KB/op)" 0 --> 14
    bar [5.3203125, 6.046875, 13.71875, 1.0390625, 7.9453125]
```

```mermaid
%%{init: {'xyChart': {'height': 300}}}%%
xychart-beta vertical
    title "Correlated EXISTS - time"
    x-axis ["AOT uncached", "AOT cached", "SqlKata", "Dapper", "EF Core"]
    y-axis "Mean time (us)" 0 --> 32
    bar [7.05884057406721, 7.16225115797255, 31.2891959312702, 0.467298658551841, 27.9463409762912]
```

```mermaid
%%{init: {'xyChart': {'height': 300}}}%%
xychart-beta vertical
    title "Correlated EXISTS - allocation"
    x-axis ["AOT uncached", "AOT cached", "SqlKata", "Dapper", "EF Core"]
    y-axis "Managed allocation (KB/op)" 0 --> 59
    bar [11.9296875, 11.8203125, 58.0556640625, 1.8671875, 16.7265625]
```
<!-- benchmark-results:end -->

- The table shows mean query-generation time and managed allocation per operation
  (1 KB = 1024 bytes), not total RAM usage.
- Queries are warm, parameterized SQLite queries; no database execution is timed.
- Dapper.SqlBuilder uses handwritten SQL fragments and defers provider parameter creation.
- EF Core creates and disposes a `DbCommand`.
- These APIs do different work, so the numbers are not a complete library comparison.
- This is a snapshot, not an AOT benchmark; results vary by machine and workload.

</details>

## Filtering and SELECT features

Build filters, combine result sets, and work with related data using the examples
below. The same builder validation rules apply across statement types.

### Shared builder rules

<details>
<summary>Single-use settings, repeatable calls, and validation</summary>

Settings that define a source, target, or column default can be specified only once:

- A query's explicit source (`From` or `FromSubquery`) and a statement's target
  table can each be specified only once. A typed SELECT may replace its implicit
  mapped source with `FromSubquery` once, before adding joins. For typed index
  drops, pass table/schema overrides to `CreateDropIndex<T>` rather than `Table`.
- A CREATE TABLE definition accepts one `PrimaryKey` and one `AutoIncrement`
  call; supply composite primary-key columns together.
- `Default` can be specified once per column. For immutable ALTER TABLE builders,
  separate defaults may branch from an undefaulted column builder, but cannot
  replace a default on an already-defaulted definition.
- Violations throw `InvalidOperationException`. The bundled analyzer also reports
  provable fluent-chain duplicates as compile-time errors.
- Accumulating calls (`Select`, `Where`, `OrderBy`, `Join`, and assignments to
  different columns) and idempotent flags (`Distinct`, `IfExists`, `IfNotExists`)
  remain repeatable. Each nested query has independent settings.

</details>

### SELECT examples

Expand an example to see the builder calls and generated SQL:

- WHERE comparisons and grouped AND/OR conditions
- IN collections
- JOINs and EXISTS
- IN and scalar subqueries
- FROM and JOIN subqueries
- UNION and UNION ALL
- JSON text extraction with `SelectJsonText`
- GROUP BY, aggregates, and HAVING
- ORDER BY and DISTINCT

<details>
<summary>UNION and UNION ALL examples</summary>

Combine the results of SELECT branches that return the same number of compatible
columns. `UNION` removes duplicates; `UNION ALL` keeps them. Ordering and
pagination on the outer builder apply to the combined result:

```csharp
var allNames = queryBuilder.CreateSelect()
    .Select("Name").From("Customers")
    .UnionAll(suppliers => suppliers.Select("Name").From("Suppliers"))
    .OrderBy("Name")
    .Build();
// SELECT "Name" FROM "Customers" UNION ALL SELECT "Name" FROM "Suppliers" ORDER BY "Name" ASC

var uniqueNames = queryBuilder.CreateSelect()
    .Select("Name").From("Customers")
    .Union(suppliers => suppliers.Select("Name").From("Suppliers"))
    .Build();
// SELECT "Name" FROM "Customers" UNION SELECT "Name" FROM "Suppliers"
```

</details>

<details>
<summary>Regular SELECT and WHERE examples</summary>

- **Expression predicates**

  ```csharp
  var minimum = 10;
  var filtered = queryBuilder.CreateSelect<User>()
      .Select(user => user.Id, user => user.Name)
      .Where(user => user.Id > minimum && (user.Name == "Ada" || user.Name == null))
      .Build();
  // SELECT "Id", "Name" FROM "Users" WHERE ("Id" > @p0 AND ("Name" = @p1 OR "Name" IS NULL))
  // @p0 = 10, @p1 = "Ada"
  ```

  Typed SELECT, UPDATE, DELETE, projected queries, and typed condition groups
  support property comparisons (`==`, `!=`, `>`, `>=`, `<`, `<=`), including
  column-to-column comparisons, combined with `&&`, `||`, and `!`. The same
  expression visitor handles mapped, joined, and projected columns, including:

  ```csharp
  // Independent WHERE fragments; parameter numbering starts at zero in each example.
  .Where(user => user.IsActive)
  // WHERE "IsActive" = @p0
  // @p0 = true
  .Where(user => !user.IsActive)
  // WHERE NOT ("IsActive" = @p0)
  // @p0 = true
  .Where(user => !sampleIds.Contains(user.Id))
  // WHERE "Id" NOT IN (@p0, @p1, @p2)
  // For sampleIds = [1, 2, 3]: @p0 = 1, @p1 = 2, @p2 = 3
  .Where(user => user.Name.StartsWith(prefix))
  // PostgreSQL: WHERE left("Name", char_length(@p0)) = @p1
  //
  // SQLite: WHERE substr("Name", 1, length(@p0)) = @p1
  //
  // MariaDB: WHERE BINARY left(`Name`, char_length(@p0)) = BINARY @p1
  // @p0 = prefix, @p1 = prefix
  .Where(user => user.DepartmentId.HasValue && user.DepartmentId.Value > 0)
  // WHERE ("DepartmentId" IS NOT NULL AND "DepartmentId" > @p0)
  // @p0 = 0
  .Where(user => user.Score + 10 > minimum)
  // WHERE ("Score" + @p0) > @p1
  // @p0 = 10, @p1 = minimum
  .Where(user => (user.Name ?? "") == name)
  // WHERE COALESCE("Name", @p0) = @p1
  // @p0 = "", @p1 = name
  .Where(user => user.Id == options.UserId)
  // WHERE "Id" = @p0
  // @p0 = options.UserId
  ```

  Numeric `+`, `-`, `*`, and `/` and scalar `??` expressions can appear on
  either side of comparisons. Integer division uses the dialect's integer
  division rendering. Nullable `.Value` refers to its underlying SQL column;
  it does not throw on a NULL row. Boolean properties compare to a parameterized
  boolean value. Null equality and `HasValue` checks use `IS NULL`/`IS NOT NULL`.
  Predicates retain SQL three-valued logic: negating a comparison or membership
  test does **not** make NULL rows match. Use an explicit null check or `??`
  when NULL rows should be included.

  Null-forgiving selectors such as `x => x.Name!` are supported wherever the
  corresponding selector without `!` is supported, including
  `.Select([x => x.Name!])`, `.Where(x => x.Name!, WhereOperator.Equal, name)`,
  projections, and string predicates such as `.Where(x => x.Name!.Contains(text))`.
  The postfix `!` only suppresses C# nullable warnings: it adds no SQL null check
  or default value and does not change `bool?` into `bool`. Use `== true` for a
  nullable boolean predicate; use explicit null checks or `??` to handle NULL.

  String `Contains`, `StartsWith`, and `EndsWith` accept non-null constant or
  captured string arguments and use the existing dialect string functions,
  not `LIKE`: `%` and `_` remain literal characters. Matching follows the
  dialect's existing string-function semantics, not .NET culture rules. The
  `StringComparison.Ordinal` and `OrdinalIgnoreCase` overloads are supported;
  culture-aware comparison modes and custom comparers are unsupported.
  `string.IsNullOrEmpty` and `string.IsNullOrWhiteSpace` are also supported.
  `string.Length` can be used as a scalar expression, including in predicates.
  Predicate expressions additionally support `EF.Functions.Like` with an
  optional one-character escape value, instance/static `string.Equals` with
  ordinal or ordinal-ignore-case comparison, and scalar `ToLower`, `ToUpper`,
  `Trim`, and `Substring(start[, length])` calls. LIKE patterns use native SQL
  wildcard and collation behavior; case-insensitive functions follow each
  database's casing rules.

  Use `SelectRaw`, `WhereRaw`, `AndWhereRaw`, or `OrWhereRaw` when a SQL
  fragment is needed beyond the translated expression forms. Write values as
  zero-based placeholders (`{0}`, `{1}`, ...); placeholder values are still
  bound as parameters and participate in query caching. Raw SQL syntax,
  identifiers, and dialect compatibility remain the caller's responsibility.
  `SelectRaw` accepts an optional output alias; typed projections should alias
  the expression to the mapped result name.

  Numeric predicate functions include `Math.Abs`, `Math.Sqrt`, `Math.Pow`,
  `Math.Sign`, `Math.Exp`, `Math.Log`, `Math.Log10`, `Math.Sin`, `Math.Cos`,
  `Math.Tan`, `Math.Asin`, `Math.Acos`, `Math.Atan`, and `Math.Atan2`, in
  addition to `Floor`, `Ceiling`, `Truncate`, `Round`, `Min`, and `Max`. Date
  parts (`Year`, `Month`, `Day`, and supported time parts) and top-level boolean
  conditional expressions are also supported. These functions use native SQL
  operations, so database precision, collation, and range behavior apply.

  Supported widening numeric conversions include integer conversions to `int`,
  `long`, `float`, `double`, or `decimal`, plus `float`-to-`double`; narrowing conversions,
  arbitrary method calls, indexers, and static member evaluation (except
  `string.Empty`) remain unsupported. Checked arithmetic remains unsupported.

  Captured instance fields and public non-indexed properties can form chains
  rooted in captured objects. Their values are snapshotted when the filter is
  added and parameterized; property getters execute at that time, and failures
  propagate without adding a partial filter. No expression is compiled.
  Unsupported expressions throw `ArgumentException`; use the existing enum
  overloads for `LIKE` and `BETWEEN`.

  Collection membership can also be written as a predicate:

  ```csharp
  var sampleIds = new[] { 1, 2, 3 };
  var selected = queryBuilder.CreateSelect<User>()
      .Select(user => user.Id, user => user.Name)
      .Where(user => sampleIds.Contains(user.Id))
      .Build();
  // SELECT "Id", "Name" FROM "Users" WHERE "Id" IN (@p0, @p1, @p2)
  // @p0 = 1, @p1 = 2, @p2 = 3
  ```

  Arrays, lists, sets, and `Enumerable.Contains` translate to parameterized
  SQL `IN` over a direct mapped property (including joined and projected
  properties). Collections must be constants, captured fields/properties, or inline arrays;
  their values are snapshotted when the filter is added. As with
  `WhereOperator.In`, null or empty collections and null elements are rejected.
  Comparisons follow the database's SQL semantics, not collection comparers;
  explicit comparer overloads are not supported. Negated `Contains` translates
  to `NOT IN`, with the same collection validation and snapshot behavior.

- **WHERE comparison**

  ```csharp
  var filtered = queryBuilder.CreateSelect<User>()
      .Select(user => user.Id, user => user.Name)
      .Where(user => user.Id, WhereOperator.GreaterThan, 10)
      .AndWhere(user => user.Name, WhereOperator.Like, "Ada%")
      .Build();
  // SELECT "Id", "Name" FROM "Users" WHERE "Id" > @p0 AND "Name" LIKE @p1
  // @p0 = 10, @p1 = "Ada%"
  ```

- **IN collection**

  ```csharp
  var selectedIds = queryBuilder.CreateSelect<User>()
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
- `Between` requires two non-null bounds; `Like` requires a string.
- Repeated `OrderBy` calls append keys; ascending is the default.
- `Distinct()` applies to the complete projection.

</details>

<details>
<summary>SELECT and WHERE JSON properties</summary>

- **PostgreSQL JSON/JSONB columns**

```csharp
var postgres = new SqlQueryBuilder(new PostgreSqlDialect(), new MemoryQueryCache(), new DictionaryMetadataCache());
var names = postgres.CreateSelect()
    .SelectJsonText("Payload", "$.customer.name", alias: "CustomerName")
    .From("Events")
    .Build();
// PostgreSQL:
// SELECT "Payload" #>> '{customer,name}' AS "CustomerName" FROM "Events"
//
// SQLite:
// SELECT CASE json_type("Payload", '$.customer.name') WHEN 'true' THEN 'true' WHEN 'false' THEN 'false'
// ELSE CAST(json_extract("Payload", '$.customer.name') AS TEXT) END AS "CustomerName" FROM "Events"
//
// MariaDB:
// SELECT CASE JSON_TYPE(JSON_EXTRACT(`Payload`, '$.customer.name')) WHEN 'NULL' THEN NULL ELSE
// JSON_UNQUOTE(JSON_EXTRACT(`Payload`, '$.customer.name')) END AS `CustomerName` FROM `Events`
```

- **Typed selection and array indexes**

```csharp
var names = postgres.CreateSelect<EventRow>()
    .SelectJsonText(row => row.Payload, "$.items[0].name", alias: "ItemName")
    .Build();
// PostgreSQL:
// SELECT "Payload" #>> '{items,0,name}' AS "ItemName" FROM "Events"
//
// SQLite:
// SELECT CASE json_type("Payload", '$.items[0].name') WHEN 'true' THEN 'true' WHEN 'false' THEN 'false'
// ELSE CAST(json_extract("Payload", '$.items[0].name') AS TEXT) END AS "ItemName" FROM "Events"
//
// MariaDB:
// SELECT CASE JSON_TYPE(JSON_EXTRACT(`Payload`, '$.items[0].name')) WHEN 'NULL' THEN NULL ELSE
// JSON_UNQUOTE(JSON_EXTRACT(`Payload`, '$.items[0].name')) END AS `ItemName` FROM `Events`

[Table("Events")]
public sealed class EventRow
{
    public string Payload { get; set; } = string.Empty;
}
```

- **MariaDB and MySQL**

```csharp
var maria = new SqlQueryBuilder(new MariaDbDialect(), new MemoryQueryCache(), new DictionaryMetadataCache());
var names = maria.CreateSelect()
    .SelectJsonText("Payload", "$.customer.name", alias: "CustomerName")
    .From("Events")
    .Build();
// PostgreSQL:
// SELECT "Payload" #>> '{customer,name}' AS "CustomerName" FROM "Events"
//
// SQLite:
// SELECT CASE json_type("Payload", '$.customer.name') WHEN 'true' THEN 'true' WHEN 'false' THEN 'false'
// ELSE CAST(json_extract("Payload", '$.customer.name') AS TEXT) END AS "CustomerName" FROM "Events"
//
// MariaDB:
// SELECT CASE JSON_TYPE(JSON_EXTRACT(`Payload`, '$.customer.name')) WHEN 'NULL' THEN NULL ELSE
// JSON_UNQUOTE(JSON_EXTRACT(`Payload`, '$.customer.name')) END AS `CustomerName` FROM `Events`
```

- **SQLite JSON text**

```csharp
var sqlite = new SqlQueryBuilder(new SqliteDialect(), new MemoryQueryCache(), new DictionaryMetadataCache());
var names = sqlite.CreateSelect()
    .SelectJsonText("Payload", "$.customer.name", alias: "CustomerName")
    .From("Events")
    .Build();
// PostgreSQL:
// SELECT "Payload" #>> '{customer,name}' AS "CustomerName" FROM "Events"
//
// SQLite:
// SELECT CASE json_type("Payload", '$.customer.name') WHEN 'true' THEN 'true' WHEN 'false' THEN 'false'
// ELSE CAST(json_extract("Payload", '$.customer.name') AS TEXT) END AS "CustomerName" FROM "Events"
//
// MariaDB:
// SELECT CASE JSON_TYPE(JSON_EXTRACT(`Payload`, '$.customer.name')) WHEN 'NULL' THEN NULL ELSE
// JSON_UNQUOTE(JSON_EXTRACT(`Payload`, '$.customer.name')) END AS `CustomerName` FROM `Events`
```

- **WHERE on a JSON property**

```csharp
var filtered = postgres.CreateSelect().Select("Id")
    .From("Events")
    .WhereJsonText("Payload", "$.customer.name", WhereOperator.In, new[] { "Ada", "Grace" })
    .Build();
// PostgreSQL:
// SELECT "Id" FROM "Events" WHERE "Payload" #>> '{customer,name}' IN (@p0, @p1)
//
// SQLite:
// SELECT "Id" FROM "Events" WHERE CASE json_type("Payload", '$.customer.name') WHEN 'true' THEN 'true' WHEN
// 'false' THEN 'false' ELSE CAST(json_extract("Payload", '$.customer.name') AS TEXT) END IN (@p0, @p1)
//
// MariaDB:
// SELECT `Id` FROM `Events` WHERE CASE JSON_TYPE(JSON_EXTRACT(`Payload`, '$.customer.name')) WHEN 'NULL'
// THEN NULL ELSE JSON_UNQUOTE(JSON_EXTRACT(`Payload`, '$.customer.name')) END IN (@p0, @p1)
// @p0 = "Ada", @p1 = "Grace"
```

- Values are returned as text; missing values and JSON null return SQL NULL.
- `WhereJsonText` supports the existing comparison, IN, BETWEEN, LIKE, and null-check operators. Comparison values must be strings; numbers and booleans can be compared as text, not numerically.
- Use `or: true` for OR, or put JSON predicates inside the existing `Where(group => ...)` groups. SELECT, UPDATE, and DELETE all support JSON filters.
- Paths support `$`, `.property`, and `[index]`. Property names use ASCII letters/digits/underscores, with no leading digit; indexes are non-negative Int32 values without leading zeros.
- Wildcards, quoted keys, and negative indexes are rejected.
- Use `sourceAlias:` for name-based joined columns, or `SelectJsonText<TJoined>(...)` for typed joins.
- SQLite requires its JSON functions. PostgreSQL requires an existing JSON/JSONB column; this API does not add JSON schema types or automatic serialization.

</details>

### Compile-time diagnostics

The package includes a Roslyn analyzer that catches invalid queries before they
run. Expand the reference below for diagnostic IDs, examples, and configuration.

<details>
<summary>Diagnostic reference and examples</summary>

The bundled analyzer reports provably invalid queries as compiler errors and
potentially confusing query patterns as warnings:

| ID | Checks |
| --- | --- |
| `SQLAOT001` | Properties marked `[NotMapped]` in model selectors. |
| `SQLAOT002` | Invalid operators and known condition values, including empty `IN` lists, null/`DBNull.Value` elements, and missing or database-null `BETWEEN` bounds. |
| `SQLAOT003` | Unsupported projection expressions and duplicate projection aliases. |
| `SQLAOT004` | Inline scalar and `IN` subqueries with an incorrect number of selected columns. |
| `SQLAOT005` | Ungrouped selected columns in statically identifiable grouped queries. |
| `SQLAOT006` | Invalid joins, correlations, and inline MySQL/MariaDB `FULL JOIN` calls. |
| `SQLAOT007` | A `Returning` call has no columns, invalid column names or selectors, duplicate returned columns, or uses a known MySQL dialect. |
| `SQLAOT008` | Invalid constant sort directions. |
| `SQLAOT009` | Invalid identifiers, direct-property selectors, null/empty column lists and callbacks, negative pagination, enum values, and unsupported JSON paths. |
| `SQLAOT010` | Duplicate write/index/constraint columns, INSERT row arity, incoming upsert columns, references to models not joined (including typed and derived-table joins), incomplete queries, OFFSET without LIMIT, and invalid DISTINCT ordering. |
| `SQLAOT011` | Known dialect mismatches for upserts, schema operations, partial indexes, and LIMIT inside MySQL/MariaDB membership subqueries. |
| `SQLAOT012` | Invalid column type options, defaults, local constraint references, foreign-key arity, and auto-increment definitions. |
| `SQLAOT013` | Unsupported inline boolean predicate operations, including external/delegate calls, custom operators and conversions, unsupported method overloads, and nested model properties. |
| `SQLAOT014` | Warning when an inline SELECT chain starts with `AndWhere`/`OrWhere` (including raw variants), or uses `Where`/`WhereRaw` after an existing filter. These add AND conditions. |
| `SQLAOT015` | Warning when an AND filter follows a top-level OR filter, including raw filters: SQL evaluates AND before OR. Use an explicit condition group when needed. |
| `SQLAOT016` | Warning when an inline string predicate uses a constant `*` or `%` in a wildcard-like position. String methods match these characters literally. |
| `SQLAOT017` | Warning for a nonzero LIMIT without ORDER BY when building a statically identifiable SELECT or creating a typed projection. |
| `SQLAOT018` | Warning for inline nested model-member access; joins must be explicit. Other diagnostics may also reject unsupported selectors or predicates. |

To change a diagnostic's severity, add a setting to your `.editorconfig`:

```ini
dotnet_diagnostic.SQLAOT003.severity = warning
```

Staged APIs also make incomplete INSERT/upsert and unfiltered UPDATE/DELETE chains
uncompilable without an explicit cast. Compiler diagnostics inspect constant arguments
and inline fluent chains; dialect checks also recognize locally initialized factories
that are never reassigned. Unknown values, mutable retained builders, custom dialect
capabilities, database versions, and live table/unique-key definitions remain runtime
checks. Runtime guards are preserved even when compiler validation succeeds.
`SQLAOT010` also validates inline SELECT builders passed to `SqlQueryPipeline.Build`,
including expression-bodied callbacks; mutable builders remain runtime-validated.
`SQLAOT014` does not inspect retained mutable builders or nested condition-group
callbacks, and does not change the generated SQL.
`SQLAOT015`–`SQLAOT017` also leave SQL unchanged. They inspect visible fluent
chains or inline expressions only; intentional uses can suppress the warnings.

Inline expression predicates on SELECT, UPDATE, DELETE, condition groups, joined
queries, and projected queries are checked against the runtime predicate grammar.
`SQLAOT013` points at the unsupported subexpression rather than the whole query:

```csharp
query.Where(x => CustomCheck(x.Name));       // SQLAOT013: external method call
// No SQL generated: custom method calls are unsupported.
query.Where(x => x.Name.Length > 3);         // Supported scalar predicate
query.Where(x => x.Name!.Contains(text));    // Supported string predicate
// PostgreSQL: WHERE strpos("Name", @p0) > 0
//
// SQLite: WHERE instr("Name", @p0) > 0
//
// MariaDB: WHERE LOCATE(BINARY @p0, BINARY `Name`) > 0
// @p0 = text

var minimum = CalculateMinimum();
query.Where(x => x.Score > minimum);         // Supported captured value
// AND "Score" > @p1
// @p1 = minimum
```

Method recognition uses the bound declaring type and overload, so a custom
`Contains` method is not mistaken for supported collection membership. Captured
public instance properties remain supported; their getters are evaluated when
adding the filter, not translated into SQL. Expression trees supplied through
variables, parameters, or factories are not inspected by this inline check and
remain subject to runtime validation. Captured values can still fail runtime
validation, for example if a collection is null, empty, or contains nulls.

<details>
<summary>SQLAOT001: unmapped properties</summary>

Good:

```csharp
queryBuilder.CreateSelect<User>().Select([user => user.Name]).Build();
// SELECT "Name" FROM "Users"
```

Bad:

```csharp
queryBuilder.CreateSelect<User>().Select([user => user.Hidden]);
// No SQL generated: Hidden is marked NotMapped (SQLAOT001).
```

`Hidden` must not have `[NotMapped]` when used in a typed selector. The diagnostic also
applies to WHERE, joins, grouping, ordering, writes, and RETURNING.

</details>

<details>
<summary>SQLAOT002: invalid operators and condition values</summary>

Good:

```csharp
queryBuilder.CreateSelect<User>()
    .Select([user => user.Id])
    .Where(user => user.Id, WhereOperator.In, new[] { 1, 2, 3 })
    .Where(user => user.Id, WhereOperator.Between, 1, 10)
    .Build();
// SELECT "Id" FROM "Users" WHERE "Id" IN (@p0, @p1, @p2) AND "Id" BETWEEN @p3 AND @p4
// @p0 = 1, @p1 = 2, @p2 = 3, @p3 = 1, @p4 = 10
```

Bad:

```csharp
// No SQL generated: these conditions fail validation (SQLAOT002).
queryBuilder.CreateSelect<User>()
    .Where(user => user.Id, WhereOperator.In, Array.Empty<int>())
    .Where(user => user.Id, WhereOperator.Between, 1);
queryBuilder.CreateSelect<User>()
    .Where(user => user.Id, WhereOperator.In, new object[] { 1, DBNull.Value });
```

Checks include unknown operators, invalid operator/value counts, empty or non-collection
`IN` values, null `IN` elements, missing or null `BETWEEN` bounds, invalid `LIKE` values,
and values supplied to `IS NULL`/`IS NOT NULL`.

</details>

<details>
<summary>SQLAOT003: unsupported projections</summary>

Good:

```csharp
queryBuilder.CreateSelect<User>()
    .Select(user => new
    {
        NextId = user.Id + 1,
        Name = user.Name,
    })
    .Build();
// SELECT "projection"."NextId", "projection"."Name" FROM (SELECT ("Id" + @p0) AS "NextId", "Name" AS "Name"
// FROM "Users") AS "projection"
// @p0 = 1
```

Bad:

```csharp
// No SQL generated: these projections fail validation (SQLAOT003).
queryBuilder.CreateSelect<User>()
    .Select(user => new { Value = user.Name.Replace("a", "b", StringComparison.Ordinal) });
queryBuilder.CreateSelect<User>()
    .Select(user => new { Name = user.Name, name = user.Name });
queryBuilder.CreateSelect<User>()
    .Select(user => user.Name);
```

Use supported arithmetic/projection expressions, at least one projected member, and unique
aliases (case-insensitive). `Math.Abs(user.Id)` may overflow; use `Math.Abs((long)user.Id)`.
Direct property accesses are not typed projections, regardless of whether the property
is a value type, string, or another class. Use `.Select([user => user.Property])` for a
single source column. This is an analyzer error by default; disabling or suppressing
the analyzer leaves runtime validation in place.

</details>

<details>
<summary>SQLAOT004: invalid subquery projection count</summary>

Good:

```csharp
queryBuilder.CreateSelect<User>()
    .Select([user => user.Name])
    .WhereInSubquery<Department>(
        user => user.DepartmentId,
        subquery => subquery.Select([department => department.Id]))
    .Build();
// SELECT "Name" FROM "Users" WHERE "DepartmentId" IN (SELECT "Id" FROM "Departments")
```

Bad:

```csharp
// No SQL generated: an IN subquery must select exactly one column (SQLAOT004).
queryBuilder.CreateSelect<User>()
    .WhereInSubquery<Department>(
        user => user.DepartmentId,
        subquery => subquery.Select(
            department => department.Id,
            department => department.Name));
```

Inline scalar and `IN` subqueries must visibly select exactly one column.
Dynamic or opaque subquery configuration is still validated at runtime.

</details>

<details>
<summary>SQLAOT005: invalid grouped query columns</summary>

Good:

```csharp
queryBuilder.CreateSelect<User>()
    .Select([user => user.DepartmentId])
    .Select(AggregateFunction.Count)
    .GroupBy(user => user.DepartmentId)
    .Build();
// SELECT "DepartmentId", COUNT(*) FROM "Users" GROUP BY "DepartmentId"
```

Bad:

```csharp
// No SQL generated: Name is neither grouped nor aggregated (SQLAOT005).
queryBuilder.CreateSelect<User>()
    .Select(user => user.DepartmentId, user => user.Name)
    .Select(AggregateFunction.Count)
    .GroupBy(user => user.DepartmentId);
```

Selected, ordered, and HAVING columns must be grouped or aggregated in queries the analyzer
can identify as grouped.

</details>

<details>
<summary>SQLAOT006: invalid joins and correlations</summary>

Good:

```csharp
queryBuilder.CreateSelect<User>()
    .Select([user => user.Id])
    .Join<Department>(
        JoinType.Left,
        (user, department) => user.DepartmentId == department.Id)
    .Build();
// SELECT "t0"."Id" FROM "Users" AS "t0" LEFT JOIN "Departments" AS "t1" ON "t0"."DepartmentId" = "t1"."Id"
```

Bad:

```csharp
// No SQL generated: these JOIN conditions fail validation (SQLAOT006).
queryBuilder.CreateSelect<User>()
    .Join<Department>(
        JoinType.Left,
        (user, department) => user.DepartmentId > department.Id);

queryBuilder.CreateSelect<User>()
    .Join<Department>(
        JoinType.Cross,
        (user, department) => user.DepartmentId == department.Id);
```

`Join<TJoined>` conditions must compare a direct property from each model with `==`.
Inclusive joins, including typed `JoinSubquery`, support composite keys by combining
these equalities with `&&`. This works with SQLite, PostgreSQL, and MariaDB.
Exclusive joins still require a single equality.
Use `JoinAs<TSource, TJoined>` for repeated model types or supported non-equality typed
predicates. Correlated subquery conditions can also combine direct-property
equalities with `&&`. `CROSS JOIN` cannot have ON columns/expression, non-cross joins require
them, and exclusive joins require `LEFT`, `RIGHT`, or `FULL`.

Also bad when MySQL/MariaDB is visible inline:

```csharp
// No SQL generated: MySQL does not support FULL JOIN (SQLAOT006).
new SqlQueryBuilder(
    new MySqlDialect(),
    new DictionaryQueryCache(),
    new DictionaryMetadataCache())
    .CreateSelect<User>()
    .Join<Department>(
        JoinType.Full,
        (user, department) => user.DepartmentId == department.Id);
```

MySQL and MariaDB do not support `FULL JOIN`.

</details>

<details>
<summary>SQLAOT007: invalid Returning calls</summary>

`Returning` asks the database to return selected columns from rows affected by
an INSERT, UPDATE, or DELETE. It is optional; omit it if you do not need returned
rows. `SQLAOT007` means the analyzer can prove that a `Returning` call is invalid,
not that the database returned an unexpected value.

**Valid: select different columns**

```csharp
var insert = queryBuilder.CreateInsert<User>()
    .Value(user => user.Name, "Ada")
    .Returning(user => user.Id)
    .Returning(user => user.Name)
    .Build();
// INSERT INTO "Users" ("Name") VALUES (@p0) RETURNING "Id", "Name"
// @p0 = "Ada"
```

Each call appends columns to the same `RETURNING` clause. Execute the statement
as a query and read its result rows; `Build()` only generates SQL and parameters.
For INSERT the database returns inserted rows, for UPDATE updated rows, and for
DELETE deleted rows. An upsert with `DoNothing()` returns no row for a skipped
conflict.

**Invalid: no columns or an invalid name**

```csharp
// No SQL generated: each RETURNING call below is invalid (SQLAOT007).
queryBuilder.CreateInsert().Into("Users")
    .Value("Name", "Ada")
    .Returning();                     // SQLAOT007: at least one column is required

queryBuilder.CreateInsert().Into("Users")
    .Value("Name", "Ada")
    .Returning("Id", " ");            // SQLAOT007: names cannot be null, empty, or whitespace
```

Pass one or more column names, for example `.Returning("Id", "Name")`.
The string-based builder treats each name as an identifier, not a SQL expression.

**Invalid: the same column is returned more than once**

```csharp
// No SQL generated: duplicate returned columns are rejected (SQLAOT007).
queryBuilder.CreateInsert<User>()
    .Value(user => user.Name, "Ada")
    .Returning(user => user.Id)
    .Returning(user => user.Id);      // SQLAOT007: Id is already in RETURNING

queryBuilder.CreateDelete().From("Users")
    .AllowAllRows()
    .Returning("Id", "Id");           // SQLAOT007: duplicate in the same call
```

Remove the repeated column. Duplicate detection compares the resulting column
names using exact, case-sensitive equality, including names supplied by `[Column]`.
Two different properties mapped to the same column are therefore duplicates.

**Invalid: a typed selector is not a direct mapped property**

```csharp
// No SQL generated: RETURNING requires direct mapped properties (SQLAOT007).
queryBuilder.CreateDelete<User>()
    .AllowAllRows()
    .Returning(user => user.Name.Length); // SQLAOT007: nested property, not a User column

queryBuilder.CreateDelete<User>()
    .AllowAllRows()
    .Returning(user => user.Id + 1);     // SQLAOT007: expression, not a property
```

Use `.Returning(user => user.Name)` or `.Returning(user => user.Id)` instead.
A property marked `[NotMapped]` is rejected separately as `SQLAOT001`.

**Invalid: MySQL does not support RETURNING**

```csharp
// No SQL generated: this dialect rejects RETURNING (SQLAOT007).
var mysql = new SqlQueryBuilder(
    new MySqlDialect(),
    new NoCacheQueryCache(),
    new NoCacheMetadataCache());
mysql.CreateInsert<User>()
    .Value(user => user.Name, "Ada")
    .Returning(user => user.Id);         // SQLAOT007: MySQL has no RETURNING support
```

Remove `Returning` for MySQL. PostgreSQL, SQLite 3.35.0+, and MariaDB 13.0+
support it for the INSERT, UPDATE, and DELETE operations provided here. The
analyzer reports known MySQL factories; unknown dialects and dynamically
supplied columns are checked at runtime. Database version and actual column
existence are checked by the database when the statement executes.

</details>

<details>
<summary>SQLAOT008: invalid index sort direction</summary>

Good:

```csharp
queryBuilder.CreateIndex<User>("ix_users_name")
    .Column(user => user.Name, SortDirection.Ascending)
    .Build();
// CREATE INDEX "ix_users_name" ON "Users" ("Name" ASC)
```

Bad:

```csharp
queryBuilder.CreateIndex<User>("ix_users_name")
    .Column(user => user.Name, (SortDirection)999);
// No SQL generated: the sort direction is invalid (SQLAOT008).
```

Use `SortDirection.Ascending` or `SortDirection.Descending` for index columns.

</details>

Only directly visible expressions and fluent chains are checked; runtime validation still applies.

</details>

### Grouping, CTEs, joins, and subqueries

<details>
<summary>Grouped conditions</summary>

Group conditions to control AND/OR precedence:

```csharp
var filtered = queryBuilder.CreateSelect<User>().Select([user => user.Id])
    .Where(group => group
        .Where(user => user.Name, WhereOperator.Like, "Ada%")
        .OrWhere(user => user.Name, WhereOperator.Like, "Grace%"))
    .Build();
// SELECT "Id" FROM "Users" WHERE ("Name" LIKE @p0 OR "Name" LIKE @p1)
// @p0 = "Ada%", @p1 = "Grace%"
```

</details>

<details>
<summary>CTEs and recursive queries</summary>

Use `With` for an ordinary common table expression and `WithRecursive` for a recursive
one. Configure the CTE body with the name-based SELECT builder. A recursive body can
combine its anchor and recursive member with `Union` or `UnionAll`; refer to the CTE by
name in the recursive member:

```csharp
var employeeTree = queryBuilder.CreateSelect()
    .WithRecursive("EmployeeTree", cte => cte
        .Select("employee_id", "name", "manager_id")
        .From("Employees")
        .Where("manager_id", WhereOperator.IsNull)
        .UnionAll(step => step
            .SelectColumn("employee_id", "employee")
            .SelectColumn("name", "employee")
            .SelectColumn("manager_id", "employee")
            .From("Employees", "employee")
            .Join(
                JoinType.Inner,
                "EmployeeTree",
                "parent",
                "manager_id",
                "employee_id",
                "employee")))
    .SelectColumn("employee_id", "tree")
    .SelectColumn("name", "tree")
    .From("EmployeeTree", "tree")
    .Build();
// WITH RECURSIVE "EmployeeTree" AS (
//     SELECT "employee_id", "name", "manager_id" FROM "Employees" WHERE "manager_id" IS NULL
//     UNION ALL SELECT "employee"."employee_id", "employee"."name", "employee"."manager_id"
//     FROM "Employees" AS "employee" INNER JOIN "EmployeeTree" AS "parent"
//     ON "employee"."manager_id" = "parent"."employee_id"
// )
// SELECT "tree"."employee_id", "tree"."name" FROM "EmployeeTree" AS "tree"
```

Typed SELECT builders support the same CTE definitions and can use a CTE as their
mapped source with `FromCte("EmployeeTree")`; the CTE output names must match the
mapped columns selected by the typed query. Recursive branches must return the same
number of columns as the anchor. The recursive member must eventually produce no rows;
add a domain or depth guard if the data can contain cycles. SQLite, PostgreSQL, and
MariaDB render `WITH RECURSIVE`; recursion depth and limits remain database-specific.

</details>

<details>
<summary>JOINs and EXISTS</summary>

Supported JOIN types:

- `Inner`
- `Left`
- `Right`
- `Full`
- `Cross`

- Non-cross `Join` calls compare direct properties with `==`. Inclusive typed
  joins can combine multiple equalities with `&&` for composite keys.
- `JoinAs` accepts supported typed predicates, including non-equality comparisons
  and date expressions.
- Join a model before filtering or grouping its columns.

The following examples use these models:

```csharp
// No SQL generated: these are model definitions used by the queries below.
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

[Table("Employees")]
public class Employee
{
    [Column("employee_id")]
    public int Id { get; set; }

    [Column("manager_id")]
    public int? ManagerId { get; set; }

    public string Name { get; set; } = "";
}

[Table("DailySales")]
public class DailySale
{
    [Column("event_date")]
    public DateTime EventDate { get; set; }

    public int Sales { get; set; }
}
```

```csharp
var joined = queryBuilder.CreateSelect<User>().Select([user => user.Id])
    .Select<Department>(department => department.Name)
    .Join<Department>(JoinType.Left, (user, department) => user.DepartmentId == department.Id)
    .Build();
// SELECT "t0"."Id", "t1"."Name" FROM "Users" AS "t0" LEFT JOIN "Departments" AS "t1" ON "t0"."DepartmentId"
// = "t1"."Id"
```

- Use `JoinAs<TSource, TJoined>` with explicit source and joined aliases to join
  the same model type multiple times. `SelectAs<TSource>` selects columns from a
  particular alias, and joined filters expose the two sides as `Left` and `Right`:

  ```csharp
  var hierarchy = queryBuilder.CreateSelect<Employee>()
      .SelectAs<Employee>("t0", employee => employee.Name)
      .JoinAs<Employee, Employee>(JoinType.Left, "t0", "manager",
          (employee, manager) => employee.ManagerId == manager.Id)
      .SelectAs<Employee>("manager", manager => manager.Name)
      .JoinAs<Employee, Employee>(JoinType.Left, "manager", "director",
          (manager, director) => manager.ManagerId == director.Id)
      .SelectAs<Employee>("director", director => director.Name)
      .Build();
  // SELECT "t0"."Name", "manager"."Name", "director"."Name"
  // FROM "Employees" AS "t0"
  // LEFT JOIN "Employees" AS "manager" ON "t0"."manager_id" = "manager"."employee_id"
  // LEFT JOIN "Employees" AS "director" ON "manager"."manager_id" = "director"."employee_id"
  ```

- Explicit aliases also support pair matching without mirrored duplicates:

  ```csharp
  var coworkers = queryBuilder.CreateSelect<Employee>()
      .JoinAs<Employee, Employee>(JoinType.Inner, "t0", "coworker",
          (first, second) => first.ManagerId == second.ManagerId)
      .Where(pair => pair.Left.Id < pair.Right.Id)
      .SelectAs<Employee>("t0", employee => employee.Name)
      .SelectAs<Employee>("coworker", employee => employee.Name)
      .Build();
  ```

- The typed `JoinAs` predicate can compare a date with a supported date expression,
  such as matching each day's sales with the previous day's row:

  ```csharp
  var consecutiveDays = queryBuilder.CreateSelect<DailySale>()
      .JoinAs<DailySale, DailySale>(JoinType.Inner, "t0", "yesterday",
          (today, yesterday) => today.EventDate == yesterday.EventDate.AddDays(1))
      .SelectAs<DailySale>("t0", sale => sale.Sales)
      .SelectAs<DailySale>("yesterday", sale => sale.Sales)
      .Build();
  ```

- Name-based queries can join the same table using distinct aliases and output
  names:

  ```csharp
  var namedSelfJoin = queryBuilder.CreateSelect()
      .SelectColumn("name", "e", "employee")
      .SelectColumn("name", "m", "manager")
      .From("Employees", "e")
      .Join(JoinType.Left, "Employees", "m", "manager_id", "employee_id", "e")
      .Build();
  ```

- Typed `Join` uses equality between mapped properties; name-based `Join` compares
  a pair of named columns.
  `JoinAs` accepts the supported typed predicate expressions. Join aliases must be
  unique, and the source alias must already belong to the query.
- `JoinInclusivity.Inclusive` is the default.
- Name the join sides with an anonymous shape when you prefer model-oriented names:

  ```csharp
  var namedJoin = queryBuilder.CreateSelect<User>().Select([user => user.Id])
      .Join<Department>(JoinType.Left, (user, department) => user.DepartmentId == department.Id)
      .As((user, department) => new { User = user, Department = department })
      .Where(x => x.Department.Name == "Engineering" && x.User.Id > 10)
      .AndWhere(x => x.Department.Name, WhereOperator.Like, "Eng%")
      .Build();
  // SELECT "t0"."Id" FROM "Users" AS "t0" LEFT JOIN "Departments" AS "t1" ON "t0"."DepartmentId" = "t1"."Id"
  // WHERE ("t1"."Name" = @p0 AND "t0"."Id" > @p1) AND "t1"."Name" LIKE @p2
  // @p0 = "Engineering", @p1 = 10, @p2 = "Eng%"
  ```

  `As` names each join parameter exactly once and only affects filter syntax;
  it does not change the SELECT list or materialize an object. Names are chosen
  explicitly, not inferred from model types. Other builder methods retain their
  existing root-model return types.
- After `Join`, filters can refer to both sides without specifying model types:

  ```csharp
  var filteredJoin = queryBuilder.CreateSelect<User>().Select([user => user.Id])
      .Join<Department>(JoinType.Left, (user, department) => user.DepartmentId == department.Id)
      .Where(x => x.Right.Name == "Engineering" && x.Left.Id > 10)
      .AndWhere(x => x.Right.Name, WhereOperator.Like, "Eng%")
      .Build();
  // SELECT "t0"."Id" FROM "Users" AS "t0" LEFT JOIN "Departments" AS "t1" ON "t0"."DepartmentId" = "t1"."Id"
  // WHERE ("t1"."Name" = @p0 AND "t0"."Id" > @p1) AND "t1"."Name" LIKE @p2
  // @p0 = "Engineering", @p1 = 10, @p2 = "Eng%"
  ```

  `Left` is the source model of that join; `Right` is the newly joined model.
  Boolean filters support `==`, `!=`, `<`, `<=`, `>`, `>=`, `&&`, and `||`,
  comparing direct properties with constants, captured fields, other columns, and
  supported arithmetic/date expressions. Collection `Contains` predicates also
  support SQL `IN` over either join side. Unsupported expressions (including
  arbitrary method calls) throw `ArgumentException`; use the property/
  `WhereOperator` overload for operators such as `Like` and `Between`.
  Null equality uses `IS NULL` / `IS NOT NULL`. These are SQL WHERE predicates,
  so filtering an unmatched outer-join column can remove its row.
  The joined shape is retained through these filters; other existing methods
  return the root-model builder, where explicit-type selectors remain available.
- Pass `Exclusive` to keep only unmatched rows for Left/Right/Full joins,
  evaluated on the final joined result.
- SQLite RIGHT/FULL JOIN requires 3.39+.
- MySQL does not support FULL JOIN.

EXISTS filters:

- `WhereExists`
- `WhereNotExists`
- Their `OrWhere...` variants

```csharp
var exists = queryBuilder.CreateSelect<User>().Select([user => user.Id])
    .WhereExists<Department>(
        subquery => subquery.Where(department => department.Name, WhereOperator.Equal, "Engineering"),
        (user, department) => user.DepartmentId == department.Id)
    .Build();
// SELECT "t0"."Id" FROM "Users" AS "t0" WHERE EXISTS (SELECT 1 FROM "Departments" AS "t0e0" WHERE
// "t0"."DepartmentId" = "t0e0"."Id" AND ("t0e0"."Name" = @p0))
// @p0 = "Engineering"
```

Omit the equality callback for an uncorrelated subquery.
For composite correlations, combine direct-property equalities with `&&`.
This also applies to scalar and IN subqueries; OR filters configured inside the
subquery remain grouped separately from the correlation.

</details>

<details>
<summary>IN, scalar, FROM, and JOIN subqueries</summary>

- **IN subquery:** filter by values returned by another query.

```csharp
var usersInDepartments = queryBuilder.CreateSelect<User>()
    .Select([user => user.Name])
    .WhereInSubquery<Department>(user => user.DepartmentId,
        sub => sub.Select([department => department.Id])
            .Where(department => department.Name, WhereOperator.Equal, "Engineering"))
    .Build();
// SELECT "Name" FROM "Users" WHERE "DepartmentId" IN (SELECT "Id" FROM "Departments" WHERE "Name" = @p0)
// @p0 = "Engineering"
```

- **Scalar subquery:** select a correlated aggregate.

```csharp
var departmentCounts = queryBuilder.CreateSelect<User>()
    .Select([user => user.Name])
    .SelectSubquery<Department>(
        sub => sub.Select(AggregateFunction.Count), "DepartmentCount",
        (user, department) => user.DepartmentId == department.Id)
    .Build();
// SELECT "t0"."Name", (SELECT COUNT(*) FROM "Departments" AS "t0e0" WHERE "t0"."DepartmentId" =
// "t0e0"."Id") AS "DepartmentCount" FROM "Users" AS "t0"
```

- **Nested subqueries:** correlate each subquery with its immediate parent.

```csharp
var departmentCompany = queryBuilder.CreateSelect<User>()
    .Select([user => user.Name])
    .SelectSubquery<Department>(departments => departments
        .SelectSubquery<Company>(companies => companies.Select([company => company.Name]),
            "CompanyName", (department, company) => department.CompanyId == company.Id),
        "Company", (user, department) => user.DepartmentId == department.Id)
    .Build();
// SELECT "t0"."Name", (SELECT (SELECT "t0e0e0"."Name" FROM "Companies" AS "t0e0e0" WHERE "t0e0"."CompanyId"
// = "t0e0e0"."Id") AS "CompanyName" FROM "Departments" AS "t0e0" WHERE "t0"."DepartmentId" = "t0e0"."Id")
// AS "Company" FROM "Users" AS "t0"
```

- **FROM subquery:** use a filtered query as the source.

```csharp
var filteredSource = queryBuilder.CreateSelect<User>()
    .FromSubquery<User>(sub => sub.Select(user => user.Id, user => user.Name)
        .Where(user => user.Id, WhereOperator.GreaterThan, 0))
    .Select([user => user.Name])
    .Build();
// SELECT "t0"."Name" FROM (SELECT "Id", "Name" FROM "Users" WHERE "Id" > @p0) AS "t0"
// @p0 = 0
```

- **JOIN subquery:** join against a derived table.

```csharp
var joined = queryBuilder.CreateSelect<User>()
    .Select([user => user.Name])
    .Select<Department>(department => department.Name)
    .JoinSubquery<Department, Department>(JoinType.Left,
        sub => sub.Select(department => department.Id, department => department.Name),
        (user, department) => user.DepartmentId == department.Id)
    .Build();
// SELECT "t0"."Name", "t1"."Name" FROM "Users" AS "t0" LEFT JOIN (SELECT "Id", "Name" FROM "Departments")
// AS "t1" ON "t0"."DepartmentId" = "t1"."Id"
```

- Scalar and IN subqueries must select exactly one column.
- Scalar subqueries must return at most one row; use an aggregate when appropriate.
- `negated: true` generates NOT IN; a NULL in its results can prevent matches.
- `or: true` adds an OR filter. Group OR conditions to preserve correlation.
- Typed correlations connect to the immediate parent query.
- FROM/JOIN subqueries cannot reference the outer query.
  Their output names must be unique and include every column used outside.
- Configure subqueries before creating a typed projection.

</details>

<details>
<summary>GROUP BY and aggregates</summary>

Supported aggregate functions:

- `Count`
- `CountDistinct`
- `Sum`
- `Average`
- `Min`
- `Max`

```csharp
var totals = queryBuilder.CreateSelect<User>()
    .Select([user => user.Name]).Select(AggregateFunction.Count, alias: "Total")
    .GroupBy(user => user.Name)
    .Having(AggregateFunction.Count, WhereOperator.GreaterThan, 1)
    .OrderBy(user => user.Name)
    .Build();
// SELECT "Name", COUNT(*) AS "Total" FROM "Users" GROUP BY "Name" HAVING COUNT(*) > @p0 ORDER BY "Name" ASC
// @p0 = 1
```

- Omit the column selector for `COUNT(*)`.
- Counting a column excludes nulls. `CountDistinct` counts unique non-null values
  and requires a column selector.
- Non-aggregate selected/ordered columns must appear in GROUP BY.
- String-based `OrderBy` can reference selected output aliases, including aggregate
  aliases such as `Total`; output aliases are not qualified with the source table.
- PostgreSQL/MySQL `Distinct` queries must select every ordering expression.
  Selecting a JSON or aggregate output alias also permits ordering by that alias.
- Outer columns used to correlate a scalar selection must also appear in GROUP BY.
- Repeated HAVING conditions use AND.

</details>

## INSERT, UPDATE, and DELETE

**UPDATE and DELETE require a filter.** To allow an unfiltered write, explicitly
call `AllowAllRows()`. UPDATE also requires at least one `Set` before the filter.

<details>
<summary>INSERT, UPDATE, and DELETE examples</summary>

- **Single-row INSERT with RETURNING**

```csharp
var insert = queryBuilder.CreateInsert<User>()
    .Value(user => user.Name, "Ada")
    .Returning(user => user.Id)
    .Build();
// INSERT INTO "Users" ("Name") VALUES (@p0) RETURNING "Id"
// @p0 = "Ada"
```

- **Multi-row INSERT**

```csharp
var multiRowInsert = queryBuilder.CreateInsert<User>()
    .Columns(user => user.Id, user => user.Name)
    .Values([new User { Id = 1, Name = "Ada" }, new User { Id = 2, Name = "Grace" }])
    .Build();
// INSERT INTO "Users" ("Id", "Name") VALUES (@p0, @p1), (@p2, @p3)
// @p0 = 1, @p1 = "Ada", @p2 = 2, @p3 = "Grace"
```

- **UPDATE with WHERE and RETURNING**

```csharp
var update = queryBuilder.CreateUpdate<User>()
    .Set(user => user.Name, "Ada Lovelace")
    .Where(user => user.Id, WhereOperator.Equal, 1)
    .Returning(user => user.Id, user => user.Name)
    .Build();
// UPDATE "Users" SET "Name" = @p0 WHERE "Id" = @p1 RETURNING "Id", "Name"
// @p0 = "Ada Lovelace", @p1 = 1
```

- **DELETE with WHERE and RETURNING**

```csharp
var delete = queryBuilder.CreateDelete<User>()
    .Where(user => user.Id, WhereOperator.Equal, 2)
    .Returning(user => user.Id, user => user.Name)
    .Build();
// DELETE FROM "Users" WHERE "Id" = @p0 RETURNING "Id", "Name"
// @p0 = 2
```

- String targets use `Into` for INSERT, `Table` for UPDATE, and `From` for DELETE.
- Multi-row inserts write only selected columns; every row must match them.
- Duplicate INSERT/SET columns are rejected case-insensitively for SQLite
  (ASCII letters only), MySQL, and MariaDB. PostgreSQL distinguishes quoted names
  such as `Name` and `name`.
- RETURNING requires SQLite 3.35.0+, PostgreSQL, or MariaDB 13.0+; MySQL throws.
- Execute RETURNING statements as queries: UPDATE returns updated rows; DELETE returns deleted rows.
- Repeated `Returning` calls append to one clause; duplicates are rejected.
- `AllowAllRows()` permits unfiltered UPDATE/DELETE; it does not remove existing filters.
- Grouped filters and EXISTS also work with UPDATE/DELETE.

</details>

<details>
<summary>Upserts: insert new rows or update conflicting rows</summary>

The following examples use PostgreSQL unless another dialect is specified.
`OnConflict` also works with SQLite and generates the same conflict syntax.

<details>
<summary>Typed upsert: copy an incoming value, set an explicit value, and return the row</summary>

```csharp
var upsert = queryBuilder.CreateInsert<User>()
    .Value(user => user.Id, 1)
    .Value(user => user.Name, "Ada")
    .OnConflict(user => user.Id).DoUpdate()
    .SetFromInserted(user => user.Name)
    .Set(user => user.DepartmentId, (int?)42)
    .Returning(user => user.Id, user => user.Name, user => user.DepartmentId)
    .Build();
// PostgreSQL:
// INSERT INTO "Users" ("Id", "Name") VALUES (@p0, @p1) ON CONFLICT ("Id") DO UPDATE SET "Name" =
// excluded."Name", "DepartmentId" = @p2 RETURNING "Id", "Name", "DepartmentId"
//
// SQLite:
// INSERT INTO "Users" ("Id", "Name") VALUES (@p0, @p1) ON CONFLICT ("Id") DO UPDATE SET "Name" =
// excluded."Name", "DepartmentId" = @p2 RETURNING "Id", "Name", "DepartmentId"
//
// MariaDB:
// No SQL generated: The SQL dialect does not support ON CONFLICT.
// @p0 = 1, @p1 = "Ada", @p2 = 42
```

If `Id = 1` already exists, its name becomes `"Ada"` and its department becomes
`42`. Otherwise, a new row is inserted with the table's default department value.
`Returning` reports the inserted or updated row, not the original row.

</details>

<details>
<summary>Update only explicit values on conflict</summary>

`SetFromInserted` is optional. The inserted name and the conflict-update name can
be different:

```csharp
var explicitUpdate = queryBuilder.CreateInsert().Into("Users")
    .Value("Id", 1).Value("Name", "Ada")
    .OnConflict("Id").DoUpdate()
    .Set("Name", "Ada Lovelace")
    .Returning("Id", "Name")
    .Build();
// PostgreSQL:
// INSERT INTO "Users" ("Id", "Name") VALUES (@p0, @p1) ON CONFLICT ("Id") DO UPDATE SET "Name" = @p2
// RETURNING "Id", "Name"
//
// SQLite:
// INSERT INTO "Users" ("Id", "Name") VALUES (@p0, @p1) ON CONFLICT ("Id") DO UPDATE SET "Name" = @p2
// RETURNING "Id", "Name"
//
// MariaDB:
// No SQL generated: The SQL dialect does not support ON CONFLICT.
// @p0 = 1, @p1 = "Ada", @p2 = "Ada Lovelace"
```

</details>

<details>
<summary>Clear a nullable column only when a row conflicts</summary>

```csharp
var clearDepartment = queryBuilder.CreateInsert<User>()
    .Value(user => user.Id, 1).Value(user => user.Name, "Ada")
    .Value(user => user.DepartmentId, (int?)10)
    .OnConflict(user => user.Id).DoUpdate()
    .SetFromInserted(user => user.Name)
    .Set(user => user.DepartmentId, (int?)null)
    .Returning(user => user.Id, user => user.DepartmentId)
    .Build();
// PostgreSQL:
// INSERT INTO "Users" ("Id", "Name", "DepartmentId") VALUES (@p0, @p1, @p2) ON CONFLICT ("Id") DO UPDATE
// SET "Name" = excluded."Name", "DepartmentId" = @p3 RETURNING "Id", "DepartmentId"
//
// SQLite:
// INSERT INTO "Users" ("Id", "Name", "DepartmentId") VALUES (@p0, @p1, @p2) ON CONFLICT ("Id") DO UPDATE
// SET "Name" = excluded."Name", "DepartmentId" = @p3 RETURNING "Id", "DepartmentId"
//
// MariaDB:
// No SQL generated: The SQL dialect does not support ON CONFLICT.
// @p0 = 1, @p1 = "Ada", @p2 = 10, @p3 = DBNull.Value
```

A new row receives department `10`; an existing row's department is cleared.
SQL NULL values are exposed as `DBNull.Value` in the built parameter collection.

</details>

<details>
<summary>Append incoming assignments and returned columns in separate calls</summary>

```csharp
var chainedUpsert = queryBuilder.CreateInsert<User>()
    .Value(user => user.Id, 1).Value(user => user.Name, "Ada")
    .Value(user => user.DepartmentId, (int?)10)
    .OnConflict(user => user.Id).DoUpdate()
    .SetFromInserted(user => user.Name)
    .SetFromInserted(user => user.DepartmentId)
    .Returning(user => user.Id)
    .Returning(user => user.Name, user => user.DepartmentId)
    .Build();
// PostgreSQL:
// INSERT INTO "Users" ("Id", "Name", "DepartmentId") VALUES (@p0, @p1, @p2) ON CONFLICT ("Id") DO UPDATE
// SET "Name" = excluded."Name", "DepartmentId" = excluded."DepartmentId" RETURNING "Id", "Name",
// "DepartmentId"
//
// SQLite:
// INSERT INTO "Users" ("Id", "Name", "DepartmentId") VALUES (@p0, @p1, @p2) ON CONFLICT ("Id") DO UPDATE
// SET "Name" = excluded."Name", "DepartmentId" = excluded."DepartmentId" RETURNING "Id", "Name",
// "DepartmentId"
//
// MariaDB:
// No SQL generated: The SQL dialect does not support ON CONFLICT.
// @p0 = 1, @p1 = "Ada", @p2 = 10
```

Repeated calls append to the same update or RETURNING clause. Each destination
and returned column must be unique.

</details>

<details>
<summary>String-based multi-row upsert: copy multiple columns from each incoming row</summary>

```csharp
var batchUpsert = queryBuilder.CreateInsert().Into("Users")
    .Columns("Id", "Name", "DepartmentId")
    .Values(1, "Ada", 10)
    .Values(2, "Grace", 20)
    .OnConflict("Id").DoUpdate()
    .SetFromInserted("Name", "DepartmentId")
    .Returning("Id", "Name", "DepartmentId")
    .Build();
// PostgreSQL:
// INSERT INTO "Users" ("Id", "Name", "DepartmentId") VALUES (@p0, @p1, @p2), (@p3, @p4, @p5) ON CONFLICT
// ("Id") DO UPDATE SET "Name" = excluded."Name", "DepartmentId" = excluded."DepartmentId" RETURNING "Id",
// "Name", "DepartmentId"
//
// SQLite:
// INSERT INTO "Users" ("Id", "Name", "DepartmentId") VALUES (@p0, @p1, @p2), (@p3, @p4, @p5) ON CONFLICT
// ("Id") DO UPDATE SET "Name" = excluded."Name", "DepartmentId" = excluded."DepartmentId" RETURNING "Id",
// "Name", "DepartmentId"
//
// MariaDB:
// No SQL generated: The SQL dialect does not support ON CONFLICT.
// @p0 = 1, @p1 = "Ada", @p2 = 10, @p3 = 2, @p4 = "Grace", @p5 = 20
```

Each conflicting row receives its own incoming values. `SetFromInserted` adds
no parameters; it references values already supplied by the INSERT.

</details>

<details>
<summary>PostgreSQL: typed batch upsert</summary>

```csharp
var postgresUpserts = new SqlQueryBuilder(new PostgreSqlDialect(), new MemoryQueryCache(), new DictionaryMetadataCache());
var typedBatch = postgresUpserts.CreateInsert<User>()
    .Columns(user => user.Id, user => user.Name, user => user.DepartmentId)
    .Values([
        new User { Id = 1, Name = "Ada", DepartmentId = 10 },
        new User { Id = 2, Name = "Grace", DepartmentId = 20 }
    ])
    .OnConflict(user => user.Id).DoUpdate()
    .SetFromInserted(user => user.Name, user => user.DepartmentId)
    .Returning(user => user.Id, user => user.Name, user => user.DepartmentId)
    .Build();
// PostgreSQL:
// INSERT INTO "Users" ("Id", "Name", "DepartmentId") VALUES (@p0, @p1, @p2), (@p3, @p4, @p5) ON CONFLICT
// ("Id") DO UPDATE SET "Name" = excluded."Name", "DepartmentId" = excluded."DepartmentId" RETURNING "Id",
// "Name", "DepartmentId"
//
// SQLite:
// INSERT INTO "Users" ("Id", "Name", "DepartmentId") VALUES (@p0, @p1, @p2), (@p3, @p4, @p5) ON CONFLICT
// ("Id") DO UPDATE SET "Name" = excluded."Name", "DepartmentId" = excluded."DepartmentId" RETURNING "Id",
// "Name", "DepartmentId"
//
// MariaDB:
// No SQL generated: The SQL dialect does not support ON CONFLICT.
// @p0 = 1, @p1 = "Ada", @p2 = 10, @p3 = 2, @p4 = "Grace", @p5 = 20
```

</details>

<details>
<summary>Composite conflict target</summary>

This example requires a unique constraint on `(UserId, OrganizationId)`:

```csharp
var membership = queryBuilder.CreateInsert().Into("Memberships")
    .Value("UserId", 1).Value("OrganizationId", 7).Value("Role", "Editor")
    .OnConflict("UserId", "OrganizationId").DoUpdate()
    .SetFromInserted("Role")
    .Returning("UserId", "OrganizationId", "Role")
    .Build();
// PostgreSQL:
// INSERT INTO "Memberships" ("UserId", "OrganizationId", "Role") VALUES (@p0, @p1, @p2) ON CONFLICT
// ("UserId", "OrganizationId") DO UPDATE SET "Role" = excluded."Role" RETURNING "UserId", "OrganizationId",
// "Role"
//
// SQLite:
// INSERT INTO "Memberships" ("UserId", "OrganizationId", "Role") VALUES (@p0, @p1, @p2) ON CONFLICT
// ("UserId", "OrganizationId") DO UPDATE SET "Role" = excluded."Role" RETURNING "UserId", "OrganizationId",
// "Role"
//
// MariaDB:
// No SQL generated: The SQL dialect does not support ON CONFLICT.
// @p0 = 1, @p1 = 7, @p2 = "Editor"
```

</details>

<details>
<summary>DO NOTHING for a specific unique key, with RETURNING</summary>

```csharp
var insertIfMissing = queryBuilder.CreateInsert<User>()
    .Value(user => user.Id, 1).Value(user => user.Name, "Ada")
    .OnConflict(user => user.Id).DoNothing()
    .Returning(user => user.Id, user => user.Name)
    .Build();
// PostgreSQL:
// INSERT INTO "Users" ("Id", "Name") VALUES (@p0, @p1) ON CONFLICT ("Id") DO NOTHING RETURNING "Id", "Name"
//
// SQLite:
// INSERT INTO "Users" ("Id", "Name") VALUES (@p0, @p1) ON CONFLICT ("Id") DO NOTHING RETURNING "Id", "Name"
//
// MariaDB:
// No SQL generated: The SQL dialect does not support ON CONFLICT.
// @p0 = 1, @p1 = "Ada"
```

If the ID already exists, nothing is changed and no row is returned.
Otherwise, the inserted row is returned.

</details>

<details>
<summary>Insert a batch while skipping existing IDs</summary>

```csharp
var insertMissingUsers = queryBuilder.CreateInsert().Into("Users")
    .Columns("Id", "Name")
    .Values(1, "Ada").Values(2, "Grace")
    .OnConflict("Id").DoNothing()
    .Returning("Id", "Name")
    .Build();
// PostgreSQL:
// INSERT INTO "Users" ("Id", "Name") VALUES (@p0, @p1), (@p2, @p3) ON CONFLICT ("Id") DO NOTHING RETURNING
// "Id", "Name"
//
// SQLite:
// INSERT INTO "Users" ("Id", "Name") VALUES (@p0, @p1), (@p2, @p3) ON CONFLICT ("Id") DO NOTHING RETURNING
// "Id", "Name"
//
// MariaDB:
// No SQL generated: The SQL dialect does not support ON CONFLICT.
// @p0 = 1, @p1 = "Ada", @p2 = 2, @p3 = "Grace"
```

Only newly inserted rows are returned. Do not assume returned rows follow the
input order; use their IDs to identify them.

</details>

<details>
<summary>DO NOTHING for any primary/unique-key conflict</summary>

```csharp
var skipAnyConflict = queryBuilder.CreateInsert().Into("Users")
    .Value("Id", 1).Value("Name", "Ada")
    .OnConflict().DoNothing()
    .Build();
// PostgreSQL:
// INSERT INTO "Users" ("Id", "Name") VALUES (@p0, @p1) ON CONFLICT DO NOTHING
//
// SQLite:
// INSERT INTO "Users" ("Id", "Name") VALUES (@p0, @p1) ON CONFLICT DO NOTHING
//
// MariaDB:
// No SQL generated: The SQL dialect does not support ON CONFLICT.
// @p0 = 1, @p1 = "Ada"
```

An empty conflict target is allowed for `DoNothing`, but not for `DoUpdate`.

</details>

<details>
<summary>MySQL: ON DUPLICATE KEY UPDATE with incoming and explicit values</summary>

MySQL and MariaDB react to any duplicate primary/unique key rather than a
chosen conflict target. MySQL does not support `Returning`.

```csharp
var mysql = new SqlQueryBuilder(new MySqlDialect(), new MemoryQueryCache(), new DictionaryMetadataCache());
var mysqlUpsert = mysql.CreateInsert().Into("Users")
    .Value("Id", 1).Value("Name", "Ada")
    .OnDuplicateKeyUpdate()
    .SetFromInserted("Name")
    .Set("DepartmentId", 42)
    .Build();
// PostgreSQL:
// No SQL generated: The SQL dialect does not support ON DUPLICATE KEY UPDATE.
//
// SQLite:
// No SQL generated: The SQL dialect does not support ON DUPLICATE KEY UPDATE.
//
// MariaDB:
// INSERT INTO `Users` (`Id`, `Name`) VALUES (@p0, @p1) ON DUPLICATE KEY UPDATE `Name` = VALUES(`Name`),
// `DepartmentId` = @p2
// MySQL:
// INSERT INTO `Users` (`Id`, `Name`) VALUES (@p0, @p1) ON DUPLICATE KEY UPDATE `Name` = VALUES(`Name`),
// `DepartmentId` = @p2
// @p0 = 1, @p1 = "Ada", @p2 = 42
```

</details>

<details>
<summary>MySQL: typed multi-row upsert without RETURNING</summary>

This example reuses the `mysql` factory above:

```csharp
var mysqlBatch = mysql.CreateInsert<User>()
    .Columns(user => user.Id, user => user.Name, user => user.DepartmentId)
    .Values([
        new User { Id = 1, Name = "Ada", DepartmentId = 10 },
        new User { Id = 2, Name = "Grace", DepartmentId = 20 }
    ])
    .OnDuplicateKeyUpdate()
    .SetFromInserted(user => user.Name)
    .Set(user => user.DepartmentId, (int?)42)
    .Build();
// PostgreSQL:
// No SQL generated: The SQL dialect does not support ON DUPLICATE KEY UPDATE.
//
// SQLite:
// No SQL generated: The SQL dialect does not support ON DUPLICATE KEY UPDATE.
//
// MariaDB:
// INSERT INTO `Users` (`Id`, `Name`, `DepartmentId`) VALUES (@p0, @p1, @p2), (@p3, @p4, @p5) ON DUPLICATE
// KEY UPDATE `Name` = VALUES(`Name`), `DepartmentId` = @p6
// MySQL:
// INSERT INTO `Users` (`Id`, `Name`, `DepartmentId`) VALUES (@p0, @p1, @p2), (@p3, @p4, @p5) ON DUPLICATE
// KEY UPDATE `Name` = VALUES(`Name`), `DepartmentId` = @p6
// @p0 = 1, @p1 = "Ada", @p2 = 10, @p3 = 2, @p4 = "Grace", @p5 = 20, @p6 = 42
```

Existing rows receive department `42`; newly inserted rows retain their
individual department values.

</details>

<details>
<summary>MariaDB: ON DUPLICATE KEY UPDATE with RETURNING</summary>

```csharp
var mariaDb = new SqlQueryBuilder(new MariaDbDialect(), new MemoryQueryCache(), new DictionaryMetadataCache());
var mariaDbUpsert = mariaDb.CreateInsert().Into("Users")
    .Value("Id", 1).Value("Name", "Ada").Value("DepartmentId", 10)
    .OnDuplicateKeyUpdate()
    .SetFromInserted("Name", "DepartmentId")
    .Returning("Id", "Name", "DepartmentId")
    .Build();
// PostgreSQL:
// No SQL generated: The SQL dialect does not support ON DUPLICATE KEY UPDATE.
//
// SQLite:
// No SQL generated: The SQL dialect does not support ON DUPLICATE KEY UPDATE.
//
// MariaDB:
// INSERT INTO `Users` (`Id`, `Name`, `DepartmentId`) VALUES (@p0, @p1, @p2) ON DUPLICATE KEY UPDATE `Name`
// = VALUES(`Name`), `DepartmentId` = VALUES(`DepartmentId`) RETURNING `Id`, `Name`, `DepartmentId`
// @p0 = 1, @p1 = "Ada", @p2 = 10
```

</details>

<details>
<summary>PostgreSQL: replace a JSON document on conflict</summary>

This example reuses `postgresUpserts` and assumes `Events` has an `Id` primary
key and a JSONB `Payload` column:

```csharp
var jsonUpsert = postgresUpserts.CreateInsert().Into("Events")
    .Value("Id", 1)
    .ValueJson("Payload", """{"active":true,"name":"Ada"}""")
    .OnConflict("Id").DoUpdate()
    .SetFromInserted("Payload")
    .Returning("Id", "Payload")
    .Build();
// PostgreSQL:
// INSERT INTO "Events" ("Id", "Payload") VALUES (@p0, CAST(@p1 AS JSONB)) ON CONFLICT ("Id") DO UPDATE SET
// "Payload" = excluded."Payload" RETURNING "Id", "Payload"
//
// SQLite:
// INSERT INTO "Events" ("Id", "Payload") VALUES (@p0, json(@p1)) ON CONFLICT ("Id") DO UPDATE SET "Payload"
// = excluded."Payload" RETURNING "Id", "Payload"
//
// MariaDB:
// No SQL generated: The SQL dialect does not support ON CONFLICT.
// @p0 = 1, @p1 = "{\"active\":true,\"name\":\"Ada\"}"
```

`SetFromInserted("Payload")` copies the complete converted incoming document;
it does not merge individual JSON properties.

</details>

<details>
<summary>PostgreSQL: upsert into a table named excluded</summary>

Assume `excluded` has an `Id` primary key and a `Name` column:

```csharp
var excludedTableUpsert = queryBuilder.CreateInsert().Into("excluded")
    .Value("Id", 1).Value("Name", "Ada")
    .OnConflict("Id").DoUpdate()
    .SetFromInserted("Name")
    .Returning("Name")
    .Build();
// PostgreSQL:
// INSERT INTO "excluded" AS "upsert_target" ("Id", "Name") VALUES (@p0, @p1) ON CONFLICT ("Id") DO UPDATE
// SET "Name" = excluded."Name" RETURNING "Name"
//
// SQLite:
// INSERT INTO "excluded" AS "upsert_target" ("Id", "Name") VALUES (@p0, @p1) ON CONFLICT ("Id") DO UPDATE
// SET "Name" = excluded."Name" RETURNING "Name"
//
// MariaDB:
// No SQL generated: The SQL dialect does not support ON CONFLICT.
// @p0 = 1, @p1 = "Ada"
```

The generated target alias prevents the table name from shadowing PostgreSQL's
incoming `excluded` row.

</details>

**Rules and compatibility**

- Both typed and string APIs work with single-row and multi-row inserts.
- `SetFromInserted` copies each conflicting row's incoming column values. These
  columns must appear in the INSERT list. `Set` supplies independent, parameterized
  update values; its destination need not appear in that list.
- Update values apply only to conflicting rows, not newly inserted rows.
- PostgreSQL and SQLite targets named `excluded` are automatically aliased when
  copying incoming values, so the target cannot shadow the incoming row.
- PostgreSQL/SQLite `OnConflict(...).DoNothing()` skips conflicts with that target.
  `OnConflict().DoNothing()` skips any primary/unique-key conflict. It does not
  suppress NOT NULL, CHECK, or foreign-key errors.
- `DoUpdate` requires a nonempty target backed by a primary/unique key. The database
  validates the live key; partial-index predicates, named constraints, update filters,
  and arbitrary update expressions are not supported.
- MySQL/MariaDB do not offer this targeted API or `DoNothing`; unsupported dialect
  combinations throw. Avoid duplicate-key upserts when multiple unique keys can
  identify different rows.
- Select one conflict action after supplying insert rows and before RETURNING.
  Update assignments must be nonempty and cannot repeat a destination column.
- RETURNING follows normal INSERT support: PostgreSQL, SQLite 3.35.0+, and MariaDB;
  MySQL rejects it. Skipped rows are not returned.
- SQLite upserts require 3.24.0+. MySQL incoming-column references use `VALUES(column)`
  for compatibility with the existing 8.0.13+ baseline; MySQL deprecated this syntax
  in 8.0.20. MariaDB continues to support it.
- Native database rules apply to triggers, affected-row counts, and multiple input
  rows conflicting with the same stored row. Custom dialects opt into an upsert
  syntax through `IDialectCapabilities.InsertConflictSyntax`.

</details>

<details>
<summary>JSON INSERT, UPDATE, and partial updates</summary>

- **INSERT a JSON document**

```csharp
var postgres = new SqlQueryBuilder(new PostgreSqlDialect(), new MemoryQueryCache(), new DictionaryMetadataCache());
const string json = """{"customer":{"name":"Ada"},"active":false}""";
var insert = postgres.CreateInsert().Into("Events")
    .Value("Id", 1).ValueJson("Payload", json)
    .Build();
// PostgreSQL:
// INSERT INTO "Events" ("Id", "Payload") VALUES (@p0, CAST(@p1 AS JSONB))
//
// SQLite:
// INSERT INTO "Events" ("Id", "Payload") VALUES (@p0, json(@p1))
//
// MariaDB:
// INSERT INTO `Events` (`Id`, `Payload`) VALUES (@p0, JSON_EXTRACT(@p1, '$'))
// @p0 = 1, @p1 = "{\"customer\":{\"name\":\"Ada\"},\"active\":false}"
```

- **Replace the whole document**

```csharp
var update = postgres.CreateUpdate().Table("Events")
    .SetJson("Payload", """{"customer":{"name":"Grace"}}""")
    .Where("Id", WhereOperator.Equal, 1)
    .Build();
// PostgreSQL:
// UPDATE "Events" SET "Payload" = CAST(@p0 AS JSONB) WHERE "Id" = @p1
//
// SQLite:
// UPDATE "Events" SET "Payload" = json(@p0) WHERE "Id" = @p1
//
// MariaDB:
// UPDATE `Events` SET `Payload` = JSON_EXTRACT(@p0, '$') WHERE `Id` = @p1
// @p0 = "{\"customer\":{\"name\":\"Grace\"}}", @p1 = 1
```

- **Update properties without replacing other data**

```csharp
var update = postgres.CreateUpdate().Table("Events")
    .SetJsonPath("Payload", "$.customer.name", "\"Grace\"")
    .SetJsonPath("Payload", "$.active", "true")
    .WhereJsonText("Payload", "$.customer.name", WhereOperator.Equal, "Ada")
    .Build();
// PostgreSQL:
// UPDATE "Events" SET "Payload" = jsonb_set(CAST(jsonb_set(CAST("Payload" AS JSONB), '{customer,name}',
// CAST(@p0 AS JSONB), true) AS JSONB), '{active}', CAST(@p1 AS JSONB), true) WHERE "Payload" #>>
// '{customer,name}' = @p2
//
// SQLite:
// UPDATE "Events" SET "Payload" = json_set(json_set("Payload", '$.customer.name', json(@p0)), '$.active',
// json(@p1)) WHERE CASE json_type("Payload", '$.customer.name') WHEN 'true' THEN 'true' WHEN 'false' THEN
// 'false' ELSE CAST(json_extract("Payload", '$.customer.name') AS TEXT) END = @p2
//
// MariaDB:
// UPDATE `Events` SET `Payload` = JSON_SET(JSON_SET(`Payload`, '$.customer.name', JSON_EXTRACT(@p0, '$')),
// '$.active', JSON_EXTRACT(@p1, '$')) WHERE CASE JSON_TYPE(JSON_EXTRACT(`Payload`, '$.customer.name')) WHEN
// 'NULL' THEN NULL ELSE JSON_UNQUOTE(JSON_EXTRACT(`Payload`, '$.customer.name')) END = @p2
// @p0 = "\"Grace\"", @p1 = "true", @p2 = "Ada"
```

- **Typed JSON writes**

```csharp
var insert = postgres.CreateInsert<EventRow>()
    .ValueJson(row => row.Payload, json)
    .Build();
// PostgreSQL:
// INSERT INTO "Events" ("Payload") VALUES (CAST(@p0 AS JSONB))
//
// SQLite:
// INSERT INTO "Events" ("Payload") VALUES (json(@p0))
//
// MariaDB:
// INSERT INTO `Events` (`Payload`) VALUES (JSON_EXTRACT(@p0, '$'))
// @p0 = "{\"customer\":{\"name\":\"Ada\"},\"active\":false}"

var update = postgres.CreateUpdate<EventRow>()
    .SetJsonPath(row => row.Payload, "$.active", "true")
    .WhereJsonText(row => row.Payload, "$.customer.name", WhereOperator.Equal, "Ada")
    .Build();
// PostgreSQL:
// UPDATE "Events" SET "Payload" = jsonb_set(CAST("Payload" AS JSONB), '{active}', CAST(@p0 AS JSONB), true)
// WHERE "Payload" #>> '{customer,name}' = @p1
//
// SQLite:
// UPDATE "Events" SET "Payload" = json_set("Payload", '$.active', json(@p0)) WHERE CASE
// json_type("Payload", '$.customer.name') WHEN 'true' THEN 'true' WHEN 'false' THEN 'false' ELSE
// CAST(json_extract("Payload", '$.customer.name') AS TEXT) END = @p1
//
// MariaDB:
// UPDATE `Events` SET `Payload` = JSON_SET(`Payload`, '$.active', JSON_EXTRACT(@p0, '$')) WHERE CASE
// JSON_TYPE(JSON_EXTRACT(`Payload`, '$.customer.name')) WHEN 'NULL' THEN NULL ELSE
// JSON_UNQUOTE(JSON_EXTRACT(`Payload`, '$.customer.name')) END = @p1
// @p0 = "true", @p1 = "Ada"
```

- **MariaDB**

```csharp
var maria = new SqlQueryBuilder(new MariaDbDialect(), new MemoryQueryCache(), new DictionaryMetadataCache());
var insert = maria.CreateInsert().Into("Events").ValueJson("Payload", json).Build();
// PostgreSQL:
// INSERT INTO "Events" ("Payload") VALUES (CAST(@p0 AS JSONB))
//
// SQLite:
// INSERT INTO "Events" ("Payload") VALUES (json(@p0))
//
// MariaDB:
// INSERT INTO `Events` (`Payload`) VALUES (JSON_EXTRACT(@p0, '$'))
// @p0 = "{\"customer\":{\"name\":\"Ada\"},\"active\":false}"

var update = maria.CreateUpdate().Table("Events")
    .SetJsonPath("Payload", "$.active", "true")
    .Where("Id", WhereOperator.Equal, 1).Build();
// PostgreSQL:
// UPDATE "Events" SET "Payload" = jsonb_set(CAST("Payload" AS JSONB), '{active}', CAST(@p0 AS JSONB), true)
// WHERE "Id" = @p1
//
// SQLite:
// UPDATE "Events" SET "Payload" = json_set("Payload", '$.active', json(@p0)) WHERE "Id" = @p1
//
// MariaDB:
// UPDATE `Events` SET `Payload` = JSON_SET(`Payload`, '$.active', JSON_EXTRACT(@p0, '$')) WHERE `Id` = @p1
// @p0 = "true", @p1 = 1
```

- SQLite uses `json(@p0)` and `json_set`; MySQL uses `CAST(@p0 AS JSON)` and `JSON_SET`.
- Pass serialized JSON text: `"\"Grace\""`, `"true"`, `"42"`, or `"null"`. Values remain parameters; the database validates JSON syntax when the query executes.
- `ValueJson`/`SetJson` with C# null store SQL NULL; `"null"` stores JSON null. `SetJsonPath` requires non-null JSON text.
- Repeated `SetJsonPath` calls compose in call order inside one column assignment. `$` replaces the whole document; array indexes such as `$.items[0].name` are supported.
- Partial updates use native database behavior. Create parent objects first: missing-parent behavior varies, and MariaDB can return SQL NULL. A SQL NULL source document stays NULL.
- UPDATE still requires WHERE or `AllowAllRows()`. JSON filters satisfy the same safeguard.
- JSON conversion is explicit: ordinary `Value`, `Set`, and `Values` do not infer JSON from strings. No automatic serialization or JSON schema types are added.

</details>

## CREATE TABLE

Define columns and constraints explicitly, using typed properties or names:

<details>
<summary>Typed and name-based table definitions</summary>

```csharp
var typed = queryBuilder.CreateTable<User>()
    .Column(user => user.Id, ColumnType.Integer)
    .Column(user => user.Name, ColumnType.Text, nullable: false)
    .Column(user => user.DepartmentId, ColumnType.Integer)
    .PrimaryKey(user => user.Id).AutoIncrement(user => user.Id)
    .Build();
// PostgreSQL:
// CREATE TABLE "Users" ("Id" INTEGER GENERATED BY DEFAULT AS IDENTITY NOT NULL, "Name" TEXT NOT NULL,
// "DepartmentId" INTEGER, PRIMARY KEY ("Id"))
//
// SQLite:
// CREATE TABLE "Users" ("Id" INTEGER PRIMARY KEY AUTOINCREMENT NOT NULL, "Name" TEXT NOT NULL,
// "DepartmentId" INTEGER)
//
// MariaDB:
// CREATE TABLE `Users` (`Id` INTEGER AUTO_INCREMENT NOT NULL, `Name` TEXT NOT NULL, `DepartmentId` INTEGER,
// PRIMARY KEY (`Id`))
```

```csharp
var schema = queryBuilder.CreateTable()
    .Table("Users").IfNotExists()
    .Column("Id", ColumnType.Integer)
    .Column("Name", ColumnType.Text, nullable: false, length: 100)
    .PrimaryKey("Id").AutoIncrement("Id").Unique("Name")
    .Build();
// PostgreSQL:
// CREATE TABLE IF NOT EXISTS "Users" ("Id" INTEGER GENERATED BY DEFAULT AS IDENTITY NOT NULL, "Name"
// VARCHAR(100) NOT NULL, PRIMARY KEY ("Id"), UNIQUE ("Name"))
//
// SQLite:
// CREATE TABLE IF NOT EXISTS "Users" ("Id" INTEGER PRIMARY KEY AUTOINCREMENT NOT NULL, "Name" TEXT NOT
// NULL, UNIQUE ("Name"))
//
// MariaDB:
// CREATE TABLE IF NOT EXISTS `Users` (`Id` INTEGER AUTO_INCREMENT NOT NULL, `Name` VARCHAR(100) NOT NULL,
// PRIMARY KEY (`Id`), UNIQUE (`Name`))
```

Both builders require at least one explicit column before `Build`. The typed builder
uses `[Table]` (including its schema) or the class name. Override either part
with literal names, for example `CreateTable<T>("OtherUsers", schema: "archive")`;
an omitted part keeps its mapped value. The string builder requires a table name.

</details>

<details>
<summary>Schema options</summary>

- Primary/unique keys can be composite. Primary keys force NOT NULL.
- Auto-increment requires a single-column integer primary key with no default.
```csharp
var defaults = queryBuilder.CreateTable().Table("Users")
    .Column("Id", ColumnType.Integer).PrimaryKey("Id")
    .Column("DepartmentId", ColumnType.Integer)
    .Column("Active", ColumnType.Boolean, nullable: false).Default("Active", true)
    .ForeignKey(["DepartmentId"], "Departments", "Id")
    .Build();
// PostgreSQL:
// CREATE TABLE "Users" ("Id" INTEGER NOT NULL, "DepartmentId" INTEGER, "Active" BOOLEAN NOT NULL DEFAULT
// (TRUE), PRIMARY KEY ("Id"), FOREIGN KEY ("DepartmentId") REFERENCES "Departments" ("Id"))
//
// SQLite:
// CREATE TABLE "Users" ("Id" INTEGER NOT NULL, "DepartmentId" INTEGER, "Active" INTEGER NOT NULL DEFAULT
// (1), PRIMARY KEY ("Id"), FOREIGN KEY ("DepartmentId") REFERENCES "Departments" ("Id"))
//
// MariaDB:
// CREATE TABLE `Users` (`Id` INTEGER NOT NULL, `DepartmentId` INTEGER, `Active` BOOLEAN NOT NULL DEFAULT
// (1), PRIMARY KEY (`Id`), FOREIGN KEY (`DepartmentId`) REFERENCES `Departments` (`Id`))
```

- Enable `PRAGMA foreign_keys = ON` in SQLite.
- Defaults are compatible CLR literals, not raw SQL.
- SQLite does not enforce text length or decimal precision/scale.
- `IfNotExists()` does not migrate existing tables.

Typed columns use `[Column]` mappings, and `[NotMapped]` properties cannot be
selected. Column types, nullability, defaults, and all keys are explicit; other
model attributes and property initializers do not define the table schema.
Columns are nullable by default unless they are primary keys.

</details>

## CREATE INDEX

Define columns explicitly, with optional uniqueness and sort directions:

<details>
<summary>Index examples, partial indexes, and dialect restrictions</summary>

```csharp
var index = queryBuilder.CreateIndex<User>("ix_users_name")
    .Column(user => user.Name, SortDirection.Descending)
    .Column(user => user.Id)
    .Unique()
    .IfNotExists()
    .Where(user => user.Name, WhereOperator.IsNotNull)
    .Build();
// PostgreSQL:
// CREATE UNIQUE INDEX IF NOT EXISTS "ix_users_name" ON "Users" ("Name" DESC, "Id" ASC) WHERE "Name" IS NOT
// NULL
//
// SQLite:
// CREATE UNIQUE INDEX IF NOT EXISTS "ix_users_name" ON "Users" ("Name" DESC, "Id" ASC) WHERE "Name" IS NOT
// NULL
//
// MariaDB:
// No SQL generated: The SQL dialect does not support partial indexes.
```

For literal names, use `CreateIndex("ix_users_name").Table("Users").Column("Name")`.
The typed builder uses `[Table]` and `[Column]` mappings; its optional `table` and
`schema` arguments override the mapped parts. SQLite creates the index in the
table's schema; PostgreSQL, MySQL and MariaDB use the table's schema.

Partial-index predicates use literal values, not SQL parameters. Repeated `Where`
and `OrWhere` calls use SQL's normal AND-before-OR precedence. Partial indexes
are supported for SQLite and PostgreSQL only. MySQL does not support `IfNotExists`;
unsupported combinations throw `NotSupportedException`. Custom dialects are not
supported for CREATE INDEX.

</details>

## DROP TABLE and DROP INDEX

<details>
<summary>Drop examples, existence guards, and dialect restrictions</summary>

```csharp
var dropIndex = queryBuilder.CreateDropIndex<User>("ix_users_name").IfExists().Build();
// PostgreSQL:
// DROP INDEX IF EXISTS "ix_users_name"
//
// SQLite:
// DROP INDEX IF EXISTS "ix_users_name"
//
// MariaDB:
// DROP INDEX IF EXISTS `ix_users_name` ON `Users`
var dropTable = queryBuilder.CreateDropTable<User>().IfExists().Build();
// DROP TABLE IF EXISTS "Users"

var namedIndex = queryBuilder.CreateDropIndex("ix_users_name", schema: "archive").Build();
// PostgreSQL:
// DROP INDEX "archive"."ix_users_name"
//
// SQLite:
// DROP INDEX "archive"."ix_users_name"
//
// MariaDB:
// No SQL generated: The SQL dialect requires the indexed table for DROP INDEX.
var namedTable = queryBuilder.CreateDropTable().Table("Users", schema: "archive").Build();
// DROP TABLE "archive"."Users"
```

Typed builders use the model's `[Table]` mapping or class name; `table` and
`schema` can override it. MySQL and MariaDB require the indexed table: use
`CreateDropIndex("ix_users_name").Table("Users")`, or the typed builder. MySQL does
not support `IfExists()` for indexes. SQLite and PostgreSQL use the supplied
table only to select its schema; they do not check index ownership. Indexes
backing constraints may need to be removed through `ALTER TABLE` instead.
The builders do not add `CASCADE`; dependency handling follows the database.

</details>

## ALTER TABLE

Build one operation per statement:

<details>
<summary>Basic operations: add, drop, and rename</summary>

```csharp
var add = queryBuilder.CreateAlterTable().Table("Users")
    .AddColumn("Active", ColumnType.Boolean, nullable: false)
    .Default(true)
    .Build();
// PostgreSQL:
// ALTER TABLE "Users" ADD COLUMN "Active" BOOLEAN NOT NULL DEFAULT (TRUE)
//
// SQLite:
// ALTER TABLE "Users" ADD COLUMN "Active" INTEGER NOT NULL DEFAULT 1
//
// MariaDB:
// ALTER TABLE `Users` ADD COLUMN `Active` BOOLEAN NOT NULL DEFAULT (1)

var rename = queryBuilder.CreateAlterTable<User>()
    .RenameColumn(user => user.Name, "DisplayName")
    .Build();
// ALTER TABLE "Users" RENAME COLUMN "Name" TO "DisplayName"

var drop = queryBuilder.CreateAlterTable().Table("Users")
    .DropColumn("LegacyCode")
    .Build();
// ALTER TABLE "Users" DROP COLUMN "LegacyCode"

var renameTable = queryBuilder.CreateAlterTable<User>()
    .RenameTable("People")
    .Build();
// ALTER TABLE "Users" RENAME TO "People"
```

</details>

<details>
<summary>Supported ALTER TABLE operations by dialect</summary>

- `AddColumn`
- `DropColumn` (SQLite 3.35.0+)
- `RenameColumn` (SQLite 3.25.0+)
- `RenameTable`
- `ChangeColumn`: type and nullability on PostgreSQL / MySQL / MariaDB.
- `ChangeColumnType`: type only on PostgreSQL.
- `SetNullable`: nullability only on PostgreSQL / SQLite 3.53.0+.
- Add / drop primary-key, unique, foreign-key, and CHECK constraints on PostgreSQL / MySQL / MariaDB.

`AddConstraint` adds a single-column CHECK constraint; use `AddPrimaryKey`,
`AddUnique`, or `AddForeignKey` for other constraint kinds.

</details>

<details>
<summary>Column changes, constraints, and dialect limitations</summary>

```csharp
var postgres = new SqlQueryBuilder(new PostgreSqlDialect(), new MemoryQueryCache(), new DictionaryMetadataCache());
var mysql = new SqlQueryBuilder(new MySqlDialect(), new MemoryQueryCache(), new DictionaryMetadataCache());

var change = postgres.CreateAlterTable().Table("Users")
    .ChangeColumn("Name", ColumnType.Text, nullable: false, length: 200)
    .Build();
// PostgreSQL:
// ALTER TABLE "Users" ALTER COLUMN "Name" TYPE VARCHAR(200), ALTER COLUMN "Name" SET NOT NULL
//
// SQLite:
// No SQL generated: The SQL dialect does not support this ALTER TABLE operation without rebuilding the table.
//
// MariaDB:
// ALTER TABLE `Users` MODIFY COLUMN `Name` VARCHAR(200) NOT NULL

var mysqlChange = mysql.CreateAlterTable().Table("Users")
    .ChangeColumn("Name", ColumnType.Text, nullable: false, length: 200)
    .Default("Unknown")
    .Build();
// PostgreSQL:
// ALTER TABLE "Users" ALTER COLUMN "Name" TYPE VARCHAR(200), ALTER COLUMN "Name" SET NOT NULL, ALTER COLUMN
// "Name" SET DEFAULT ('Unknown')
//
// SQLite:
// No SQL generated: The SQL dialect does not support this ALTER TABLE operation without rebuilding the table.
//
// MariaDB:
// ALTER TABLE `Users` MODIFY COLUMN `Name` VARCHAR(200) NOT NULL DEFAULT (CONVERT(X'556E6B6E6F776E' USING
// utf8mb4))
// MySQL:
// ALTER TABLE `Users` MODIFY COLUMN `Name` VARCHAR(200) NOT NULL DEFAULT (CONVERT(X'556E6B6E6F776E' USING
// utf8mb4))

var typeOnly = postgres.CreateAlterTable().Table("Users")
    .ChangeColumnType("Id", ColumnType.BigInt).Build();
// PostgreSQL:
// ALTER TABLE "Users" ALTER COLUMN "Id" TYPE BIGINT
//
// SQLite:
// No SQL generated: The SQL dialect does not support this ALTER TABLE operation without rebuilding the table.
//
// MariaDB:
// No SQL generated: MariaDB requires ChangeColumn with a complete type and nullability definition.

var nullable = postgres.CreateAlterTable<User>()
    .SetNullable(user => user.DepartmentId, true).Build();
// PostgreSQL:
// ALTER TABLE "Users" ALTER COLUMN "DepartmentId" DROP NOT NULL
//
// SQLite:
// ALTER TABLE "Users" ALTER COLUMN "DepartmentId" DROP NOT NULL
//
// MariaDB:
// No SQL generated: MariaDB requires ChangeColumn with a complete type and nullability definition.

var primaryKey = postgres.CreateAlterTable().Table("Users")
    .AddPrimaryKey("pk_users", "Id").Build();
// PostgreSQL:
// ALTER TABLE "Users" ADD CONSTRAINT "pk_users" PRIMARY KEY ("Id")
//
// SQLite:
// No SQL generated: The SQL dialect does not support this ALTER TABLE operation without rebuilding the table.
//
// MariaDB:
// ALTER TABLE `Users` ADD CONSTRAINT `pk_users` PRIMARY KEY (`Id`)

var compositePrimaryKey = postgres.CreateAlterTable().Table("OrderLines")
    .AddPrimaryKey("pk_order_lines", "OrderId", "LineId").Build();
// PostgreSQL:
// ALTER TABLE "OrderLines" ADD CONSTRAINT "pk_order_lines" PRIMARY KEY ("OrderId", "LineId")
//
// SQLite:
// No SQL generated: The SQL dialect does not support this ALTER TABLE operation without rebuilding the table.
//
// MariaDB:
// ALTER TABLE `OrderLines` ADD CONSTRAINT `pk_order_lines` PRIMARY KEY (`OrderId`, `LineId`)

var removePrimaryKey = postgres.CreateAlterTable().Table("Users")
    .DropConstraint("pk_users", TableConstraintType.PrimaryKey).Build();
// PostgreSQL:
// ALTER TABLE "Users" DROP CONSTRAINT "pk_users"
//
// SQLite:
// No SQL generated: The SQL dialect does not support this ALTER TABLE operation without rebuilding the table.
//
// MariaDB:
// ALTER TABLE `Users` DROP PRIMARY KEY

var mysqlRemovePrimaryKey = mysql.CreateAlterTable().Table("Users")
    .DropConstraint("pk_users", TableConstraintType.PrimaryKey).Build();
// PostgreSQL:
// ALTER TABLE "Users" DROP CONSTRAINT "pk_users"
//
// SQLite:
// No SQL generated: The SQL dialect does not support this ALTER TABLE operation without rebuilding the table.
//
// MariaDB:
// ALTER TABLE `Users` DROP PRIMARY KEY
// MySQL:
// ALTER TABLE `Users` DROP PRIMARY KEY

var unique = postgres.CreateAlterTable<User>()
    .AddUnique("uq_users_name", user => user.Name)
    .Build();
// PostgreSQL:
// ALTER TABLE "Users" ADD CONSTRAINT "uq_users_name" UNIQUE ("Name")
//
// SQLite:
// No SQL generated: The SQL dialect does not support this ALTER TABLE operation without rebuilding the table.
//
// MariaDB:
// ALTER TABLE `Users` ADD CONSTRAINT `uq_users_name` UNIQUE (`Name`)

var compositeUnique = postgres.CreateAlterTable().Table("Members")
    .AddUnique("uq_members_scope_name", "ScopeId", "Name").Build();
// PostgreSQL:
// ALTER TABLE "Members" ADD CONSTRAINT "uq_members_scope_name" UNIQUE ("ScopeId", "Name")
//
// SQLite:
// No SQL generated: The SQL dialect does not support this ALTER TABLE operation without rebuilding the table.
//
// MariaDB:
// ALTER TABLE `Members` ADD CONSTRAINT `uq_members_scope_name` UNIQUE (`ScopeId`, `Name`)

var foreignKey = postgres.CreateAlterTable().Table("Users")
    .AddForeignKey("fk_users_department", ["DepartmentId"], "Departments", "Id")
    .Build();
// PostgreSQL:
// ALTER TABLE "Users" ADD CONSTRAINT "fk_users_department" FOREIGN KEY ("DepartmentId") REFERENCES
// "Departments" ("Id")
//
// SQLite:
// No SQL generated: The SQL dialect does not support this ALTER TABLE operation without rebuilding the table.
//
// MariaDB:
// ALTER TABLE `Users` ADD CONSTRAINT `fk_users_department` FOREIGN KEY (`DepartmentId`) REFERENCES
// `Departments` (`Id`)

var check = postgres.CreateAlterTable().Table("Users")
    .AddConstraint("ck_users_age", "Age", WhereOperator.Between, 0, 150)
    .Build();
// PostgreSQL:
// ALTER TABLE "Users" ADD CONSTRAINT "ck_users_age" CHECK ("Age" BETWEEN 0 AND 150)
//
// SQLite:
// No SQL generated: The SQL dialect does not support this ALTER TABLE operation without rebuilding the table.
//
// MariaDB:
// ALTER TABLE `Users` ADD CONSTRAINT `ck_users_age` CHECK (`Age` BETWEEN 0 AND 150)

var remove = postgres.CreateAlterTable().Table("Users")
    .DropConstraint("uq_users_name", TableConstraintType.Unique)
    .Build();
// PostgreSQL:
// ALTER TABLE "Users" DROP CONSTRAINT "uq_users_name"
//
// SQLite:
// No SQL generated: The SQL dialect does not support this ALTER TABLE operation without rebuilding the table.
//
// MariaDB:
// ALTER TABLE `Users` DROP INDEX `uq_users_name`

var removeForeignKey = postgres.CreateAlterTable().Table("Users")
    .DropConstraint("fk_users_department", TableConstraintType.ForeignKey).Build();
// PostgreSQL:
// ALTER TABLE "Users" DROP CONSTRAINT "fk_users_department"
//
// SQLite:
// No SQL generated: The SQL dialect does not support this ALTER TABLE operation without rebuilding the table.
//
// MariaDB:
// ALTER TABLE `Users` DROP FOREIGN KEY `fk_users_department`

var removeCheck = postgres.CreateAlterTable().Table("Users")
    .DropConstraint("ck_users_age", TableConstraintType.Check).Build();
// PostgreSQL:
// ALTER TABLE "Users" DROP CONSTRAINT "ck_users_age"
//
// SQLite:
// No SQL generated: The SQL dialect does not support this ALTER TABLE operation without rebuilding the table.
//
// MariaDB:
// ALTER TABLE `Users` DROP CONSTRAINT `ck_users_age`

var mysqlRemove = mysql.CreateAlterTable().Table("Users")
    .DropConstraint("uq_users_name", TableConstraintType.Unique).Build();
// PostgreSQL:
// ALTER TABLE "Users" DROP CONSTRAINT "uq_users_name"
//
// SQLite:
// No SQL generated: The SQL dialect does not support this ALTER TABLE operation without rebuilding the table.
//
// MariaDB:
// ALTER TABLE `Users` DROP INDEX `uq_users_name`
// MySQL:
// ALTER TABLE `Users` DROP INDEX `uq_users_name`

var mysqlRemoveForeignKey = mysql.CreateAlterTable().Table("Users")
    .DropConstraint("fk_users_department", TableConstraintType.ForeignKey).Build();
// PostgreSQL:
// ALTER TABLE "Users" DROP CONSTRAINT "fk_users_department"
//
// SQLite:
// No SQL generated: The SQL dialect does not support this ALTER TABLE operation without rebuilding the table.
//
// MariaDB:
// ALTER TABLE `Users` DROP FOREIGN KEY `fk_users_department`
// MySQL:
// ALTER TABLE `Users` DROP FOREIGN KEY `fk_users_department`

var mysqlRemoveCheck = mysql.CreateAlterTable().Table("Users")
    .DropConstraint("ck_users_age", TableConstraintType.Check).Build();
// PostgreSQL:
// ALTER TABLE "Users" DROP CONSTRAINT "ck_users_age"
//
// SQLite:
// No SQL generated: The SQL dialect does not support this ALTER TABLE operation without rebuilding the table.
//
// MariaDB:
// ALTER TABLE `Users` DROP CONSTRAINT `ck_users_age`
// MySQL:
// ALTER TABLE `Users` DROP CHECK `ck_users_age`
```

- Update model mappings after renaming a table or column.
- `Default(value)` returns a new column builder; retain the result.
- SQLite NOT NULL additions require a non-null literal default.
- SQLite type changes and standalone constraint changes throw; no table rebuilding.
- SQLite `SetNullable` requires 3.53.0+.
- MySQL/MariaDB `ChangeColumn` replaces the full definition; omitted defaults and attributes are lost.
  Restate defaults. This API does not preserve auto-increment or collation.
- MySQL/MariaDB require `ChangeColumn` instead of partial type/nullability changes.
- PostgreSQL type changes require implicit conversion; custom `USING` is unsupported.
- CHECK supports one column and literal comparisons. MySQL requires 8.0.16+.
- MySQL/MariaDB primary keys use `DROP PRIMARY KEY`; the supplied name is ignored.
- Custom dialects throw explicitly for ALTER TABLE.

</details>

<details>
<summary>Validation and unsupported edge cases</summary>

Builders validate names, mappings, column definitions, constraint columns, and dialect
capabilities before generating SQL. Representative edge cases:

```csharp
// A table and exactly one operation are required by the interface.
var table = queryBuilder.CreateAlterTable().Table("Users");
// table.Build() and queryBuilder.CreateAlterTable().DropColumn("Id") are not available at compile time.
// No SQL generated: the operation or table is missing.

// Names and constraint column lists cannot be blank, duplicated, or empty.
postgres.CreateAlterTable().Table("Users")
    .AddUnique(" ", "Name"); // ArgumentException
postgres.CreateAlterTable().Table("Users")
    .AddUnique("uq_users_name", "Name", "Name"); // ArgumentException
postgres.CreateAlterTable().Table("Users")
    .AddForeignKey("fk", ["TenantId"], "Tenants", "Id", "OtherId"); // ArgumentException
// No SQL generated: the invalid names or constraint columns are rejected.

// A SQLite NOT NULL addition needs a non-null default.
var sqlite = new SqlQueryBuilder(new SqliteDialect());
sqlite.CreateAlterTable().Table("Users")
    .AddColumn("Status", ColumnType.Text, nullable: false)
    .Build(); // InvalidOperationException
// PostgreSQL: ALTER TABLE "Users" ADD COLUMN "Status" TEXT NOT NULL
//
// SQLite: No SQL generated: a non-null default is required.
//
// MariaDB: ALTER TABLE `Users` ADD COLUMN `Status` TEXT NOT NULL

// SQLite cannot add/drop constraints or change column types without rebuilding the table.
sqlite.CreateAlterTable().Table("Users")
    .AddPrimaryKey("pk_users", "Id").Build(); // NotSupportedException
// PostgreSQL: ALTER TABLE "Users" ADD CONSTRAINT "pk_users" PRIMARY KEY ("Id")
//
// SQLite: No SQL generated: this operation requires rebuilding the table.
//
// MariaDB: ALTER TABLE `Users` ADD CONSTRAINT `pk_users` PRIMARY KEY (`Id`)

// MySQL and MariaDB require a complete column definition for type/nullability changes.
mysql.CreateAlterTable().Table("Users")
    .SetNullable("Name", true).Build(); // NotSupportedException
// PostgreSQL: ALTER TABLE "Users" ALTER COLUMN "Name" DROP NOT NULL
// SQLite (3.53.0+): ALTER TABLE "Users" ALTER COLUMN "Name" DROP NOT NULL
//
// MariaDB: No SQL generated: use ChangeColumn with a complete column definition.
// MySQL: No SQL generated: use ChangeColumn with a complete column definition.

// CHECK accepts literal comparisons only; upper bounds require BETWEEN.
postgres.CreateAlterTable().Table("Users")
    .AddConstraint("ck_users_age", "Age", WhereOperator.Equal, 18, 65); // ArgumentException
postgres.CreateAlterTable().Table("Users")
    .AddConstraint("ck_users_age", "Age", WhereOperator.In, Array.Empty<int>()); // ArgumentException
// No SQL generated: the CHECK values fail validation.

// Default returns a new column builder. Retain and build that returned value.
var withoutDefault = postgres.CreateAlterTable().Table("Users")
    .AddColumn("Score", ColumnType.Integer);
var withDefault = withoutDefault.Default(0);
var addScore = withDefault.Build();
// PostgreSQL: ALTER TABLE "Users" ADD COLUMN "Score" INTEGER DEFAULT (0)
//
// SQLite: ALTER TABLE "Users" ADD COLUMN "Score" INTEGER DEFAULT 0
//
// MariaDB: ALTER TABLE `Users` ADD COLUMN `Score` INTEGER DEFAULT (0)

// Typed selectors must reference mapped properties.
postgres.CreateAlterTable<User>()
    .DropColumn(user => user.Hidden); // SQLAOT001; ArgumentException if the analyzer is disabled
// No SQL generated: the property is not mapped.
```

</details>

## Dialects

Use Npgsql for PostgreSQL or MySqlConnector for MySQL/MariaDB; both work directly or through Dapper.

<details>
<summary>SQL types, syntax differences, and dialect capability checks</summary>

| SQL detail | SQLite | PostgreSQL | MySQL 8.0.13+ | MariaDB 13.0+ |
| --- | --- | --- | --- | --- |
| Generated keys | INTEGER PRIMARY KEY AUTOINCREMENT | GENERATED BY DEFAULT AS IDENTITY | AUTO_INCREMENT | AUTO_INCREMENT |
| Boolean / binary | INTEGER / BLOB | BOOLEAN / BYTEA | BOOLEAN / BLOB | BOOLEAN / BLOB |
| GUID / date-time | TEXT | UUID / native date-time types | CHAR(36) / DATETIME(6) | UUID / DATETIME(6) |
| Text length | TEXT; not enforced | VARCHAR(n) | VARCHAR(n) | VARCHAR(n) |
| JSON text extraction | `json_type` / `json_extract` | `#>>` | `JSON_EXTRACT` / `JSON_UNQUOTE` | `JSON_EXTRACT` / `JSON_UNQUOTE` |
| JSON writes / path updates | `json` / `json_set` | JSONB cast / `jsonb_set` | JSON cast / `JSON_SET` | `JSON_EXTRACT` / `JSON_SET` |

Built-in dialects and analyzer feature checks share capability definitions in
[Core.Common](Core.Common/Dialects/BuiltInDialectCapabilities.cs). `RETURNING` diagnostics
inspect the dialect's implemented returning interfaces. Unknown or dynamically
selected dialects remain subject to runtime validation.

</details>

<details>
<summary>MySQL compatibility and limits</summary>

MySQL 8.0.13+:

```csharp
var mysql = new SqlQueryBuilder(new MySqlDialect(), new MemoryQueryCache(), new DictionaryMetadataCache());
var invoices = mysql.CreateTable().Table("Invoices")
    .Column("Id", ColumnType.Integer).PrimaryKey("Id").AutoIncrement("Id")
    .Column("Reference", ColumnType.Guid)
    .Column("Amount", ColumnType.Decimal, precision: 12, scale: 2)
    .Column("IssuedAt", ColumnType.Timestamp)
    .Column("Name", ColumnType.Text, length: 100).Unique("Name")
    .Build();
// PostgreSQL:
// CREATE TABLE "Invoices" ("Id" INTEGER GENERATED BY DEFAULT AS IDENTITY NOT NULL, "Reference" UUID,
// "Amount" NUMERIC(12, 2), "IssuedAt" TIMESTAMP, "Name" VARCHAR(100), PRIMARY KEY ("Id"), UNIQUE ("Name"))
//
// SQLite:
// CREATE TABLE "Invoices" ("Id" INTEGER PRIMARY KEY AUTOINCREMENT NOT NULL, "Reference" TEXT, "Amount"
// NUMERIC(12, 2), "IssuedAt" TEXT, "Name" TEXT, UNIQUE ("Name"))
//
// MariaDB:
// CREATE TABLE `Invoices` (`Id` INTEGER AUTO_INCREMENT NOT NULL, `Reference` UUID, `Amount` DECIMAL(12, 2),
// `IssuedAt` DATETIME(6), `Name` VARCHAR(100), PRIMARY KEY (`Id`), UNIQUE (`Name`))
// MySQL:
// CREATE TABLE `Invoices` (`Id` INTEGER AUTO_INCREMENT NOT NULL, `Reference` CHAR(36), `Amount` DECIMAL(12,
// 2), `IssuedAt` DATETIME(6), `Name` VARCHAR(100), PRIMARY KEY (`Id`), UNIQUE (`Name`))
```

- Unsupported:
  - `FULL JOIN`
  - INSERT/UPDATE/DELETE `RETURNING`
  - Timezone-aware timestamps
  - Intervals
  - Keys on unbounded `TEXT` or `BLOB` (index prefixes are not supported)
- Date and datetime defaults support years 1000–9999.
- Time and datetime defaults support microsecond precision.
- Decimal precision is limited to 65; scale is limited to 30.

</details>

<details>
<summary>MariaDB 13.0+ examples</summary>

```csharp
var maria = new SqlQueryBuilder(new MariaDbDialect(), new MemoryQueryCache(), new DictionaryMetadataCache());

var insert = maria.CreateInsert<User>()
    .Value(user => user.Name, "Ada").Returning(user => user.Id).Build();
// INSERT INTO "Users" ("Name") VALUES (@p0) RETURNING "Id"
// @p0 = "Ada"

var update = maria.CreateUpdate<User>()
    .Set(user => user.Name, "Changed").Where(user => user.Id, WhereOperator.Equal, 1)
    .Returning(user => user.Id, user => user.Name).Build();
// UPDATE "Users" SET "Name" = @p0 WHERE "Id" = @p1 RETURNING "Id", "Name"
// @p0 = "Changed", @p1 = 1

var delete = maria.CreateDelete<User>()
    .Where(user => user.Id, WhereOperator.Equal, 2).Returning(user => user.Id).Build();
// DELETE FROM "Users" WHERE "Id" = @p0 RETURNING "Id"
// @p0 = 2

var schema = maria.CreateTable().Table("Tokens")
    .Column("Id", ColumnType.Guid).PrimaryKey("Id")
    .Column("Amount", ColumnType.Decimal, precision: 65, scale: 38).Build();
// PostgreSQL:
// CREATE TABLE "Tokens" ("Id" UUID NOT NULL, "Amount" NUMERIC(65, 38), PRIMARY KEY ("Id"))
//
// SQLite:
// CREATE TABLE "Tokens" ("Id" TEXT NOT NULL, "Amount" NUMERIC(65, 38), PRIMARY KEY ("Id"))
//
// MariaDB:
// CREATE TABLE `Tokens` (`Id` UUID NOT NULL, `Amount` DECIMAL(65, 38), PRIMARY KEY (`Id`))

var removeCheck = maria.CreateAlterTable().Table("Users")
    .DropConstraint("ck_users_age", TableConstraintType.Check).Build();
// PostgreSQL:
// ALTER TABLE "Users" DROP CONSTRAINT "ck_users_age"
//
// SQLite:
// No SQL generated: The SQL dialect does not support this ALTER TABLE operation without rebuilding the table.
//
// MariaDB:
// ALTER TABLE `Users` DROP CONSTRAINT `ck_users_age`
```

- Targets **13.0+**: UPDATE RETURNING is not available on older MariaDB versions.
- `Guid` uses native `UUID`; decimal scale supports up to 38.
- Unique TEXT/BLOB keys are supported; primary/foreign TEXT/BLOB keys require unsupported index prefixes.
- FULL JOIN, timezone-aware timestamps, and intervals are unsupported.

</details>

<details>
<summary>Custom dialects</summary>

Implement [ISqlDialect](Core/Interfaces/Dialects/ISqlDialect.cs) to customize:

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
- Implement [IJsonTextDialect](Core/Interfaces/Dialects/Json/IJsonTextDialect.cs) to support `SelectJsonText`; other custom dialects reject it explicitly.
- Implement [IJsonWriteDialect](Core/Interfaces/Dialects/Json/IJsonWriteDialect.cs) for JSON writes. Its callbacks append parameters directly so cached layouts and debug offsets stay correct.
- Implement [IDialectCapabilities](Core/Interfaces/Dialects/IDialectCapabilities.cs)
  to declare cache identity, identifier comparison, upsert syntax, schema support,
  and other syntax capabilities. Common table expressions, recursive CTEs, and UNION
  must be explicitly enabled; otherwise query validation rejects them before SQL is
  returned.
- Implement `IArithmeticProjectionDialect` only for supported arithmetic operations;
  operators are checked against the dialect before rendering. The Roslyn analyzer also
  reports known built-in dialect mismatches, while runtime validation remains
  authoritative when a dialect is selected dynamically.

</details>

## Database integration tests

<details>
<summary>CI behavior and running integration tests</summary>

CI first publishes and runs the Native AOT unit tests with trimming warnings
treated as errors, then runs the analyzer unit tests. Database integration tests
and eligible benchmarks run only after all unit tests succeed. NuGet publishing
waits for the entire CI workflow to succeed.
Benchmarks and NuGet publishing also require changes under `Core`, `Core.Common`,
`Core.Analyzers`, or `Core.Optimizer`, or to the shared build settings
(`Directory.Build.props`, `global.json`, or `sql-query-builder-aot.slnx`).
Documentation-only and test-only changes still run unit tests, but do not run
benchmarks or publish packages.

The integration suite executes generated SQL against SQLite, PostgreSQL, and
MariaDB. It covers schema operations, parameterized CRUD, inner/left joins,
ordering, pagination boundaries, and null comparisons and assignments. Query
scenarios use isolated tables that are dropped after each test.

With Docker running:

```bash
docker compose -f docker-compose.integration.yml up -d --wait
dotnet test --project Core.IntegrationTests/Core.IntegrationTests.csproj
docker compose -f docker-compose.integration.yml down --volumes
```

To run only the SQLite scenarios without Docker:

```bash
dotnet test --project Core.IntegrationTests/Core.IntegrationTests.csproj --treenode-filter '/*/*/DatabaseIntegrationTests/*[Category=sqlite]'
```

</details>

## Debugging and limitations

- `query.ToString()` (or `query.ToString(formatted: false)`) produces **unformatted SQL** with parameter placeholders.
- `query.ToString(formatted: true)` produces **indented, multiline SQL**, keeping parameter placeholders.
- Pass `inlineParameters: true` alongside `formatted` to substitute values for a **debug-only** preview. Substitution is disabled by default.
- The preview does not change SQL/parameters. Substituted previews may expose sensitive data.
- Always execute `query.Sql` with `query.Parameters`, not a substituted preview.
- Unsupported preview values and non-finite numbers throw only when substitution is enabled.

<details>
<summary>Formatted debug preview scenario</summary>

```csharp
var query = queryBuilder.CreateSelect().Select("Id", "Name").From("Users")
    .Where("Id", WhereOperator.Equal, 42).Build();
// SELECT "Id", "Name" FROM "Users" WHERE "Id" = @p0
// @p0 = 42
Console.WriteLine(query);
// Prints the dialect-specific SQL shown above.
Console.WriteLine(query.ToString(formatted: false, inlineParameters: true));
// SELECT "Id", "Name" FROM "Users" WHERE "Id" = 42
Console.WriteLine(query.ToString(formatted: true, inlineParameters: true));
// SELECT
//     "Id",
//     "Name"
// FROM "Users"
// WHERE
//     "Id" = 42
```

</details>

### Limitations

- Expression trees support only the documented C# operators and methods, not
  arbitrary C# code. Use `SelectRaw` or the raw WHERE methods for SQL fragments
  that the typed expression APIs cannot express; you are responsible for their
  syntax and safety.
- SQL Server's `OUTPUT` clause is not supported.
