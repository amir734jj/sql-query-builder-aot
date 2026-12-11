// This file is part of SqlQueryBuilderAot.

namespace Core.Tests.Queries;

using System.ComponentModel.DataAnnotations.Schema;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using Core.Tests.Models;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SqlQueryBuilderAot;
using SqlQueryBuilderAot.Caching.Query;
using SqlQueryBuilderAot.Dialects;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Builders.Queries;
using SqlQueryBuilderAot.Interfaces.Caching;
using SqlQueryBuilderAot.Interfaces.Dialects;
using SqlQueryBuilderAot.Interfaces.Output;

public sealed partial class SqlQueryBuilderTests
{
    /// <summary>Executes raw SQL selection and predicates while keeping values parameterized and cacheable.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Compiler-generated projection accessors are statically referenced; the tree is only inspected.")]
    public async Task RawSqlSelectionAndPredicatesBindParametersAndReuseCache()
    {
        var factory = new SqlQueryBuilder(new SqliteDialect(), new MemoryQueryCache());
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE RawSqlValues (Id INTEGER, Name TEXT);
            INSERT INTO RawSqlValues VALUES (1, 'Ada'), (2, 'Bob'), (3, 'Eve');
            """;
        await command.ExecuteNonQueryAsync();

        string? cachedSql = null;
        foreach (var (suffix, minimum, excludedName, expected) in new[]
        {
            ("!", 2, "' OR 1=1 --", new[] { (2, "BOB!"), (3, "EVE!") }),
            ("?", 3, "' OR 1=1 --", new[] { (3, "EVE?") }),
        })
        {
            var query = factory.CreateSelect().From("RawSqlValues")
                .SelectRaw("UPPER(\"Name\") || {0}", "Label", suffix)
                .Select("Id")
                .WhereRaw("\"Id\" >= {0}", minimum)
                .AndWhereRaw("\"Name\" <> {0}", excludedName)
                .OrderBy("Id")
                .Build();
            if (cachedSql is not null)
            {
                await Assert.That(query.Sql).IsEqualTo(cachedSql);
            }

            cachedSql = query.Sql;
            SetQuery(command, query);
            var actual = new List<(int Id, string Label)>();
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                actual.Add((reader.GetInt32(1), reader.GetString(0)));
            }

            await Assert.That(actual.SequenceEqual(expected)).IsTrue();
        }

        var composed = factory.CreateSelect().From("RawSqlValues")
            .Select("Id")
            .WhereRaw("\"Id\" = {0} OR \"Id\" = {1}", 1, 2)
            .AndWhereRaw("\"Id\" = {0}", 2)
            .OrderBy("Id")
            .Build();
        SetQuery(command, composed);
        var composedIds = new List<int>();
        await using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                composedIds.Add(reader.GetInt32(0));
            }
        }

        await Assert.That(composedIds.SequenceEqual(new[] { 2 })).IsTrue();

        var typed = factory.CreateSelect<PredicateRow>()
            .SelectRaw("\"Id\" + {0}", "Id", 1)
            .WhereRaw("\"Id\" = {0}", 2)
            .OrWhereRaw("\"Id\" = {0}", 3)
            .Build();
        await Assert.That(typed.Sql).Contains(" OR ");

        var projected = factory.CreateSelect<PredicateRow>()
            .Select(row => new { row.Id })
            .SelectRaw("\"projection\".\"Id\" + {0}", "NextId", 1)
            .WhereRaw("\"projection\".\"Id\" > {0}", 0)
            .Build();
        await Assert.That(projected.Sql).Contains(" AS \"NextId\"");

        await Assert.That(() => factory.CreateSelect().From("RawSqlValues")
            .SelectRaw("{1}", "Invalid", "unused")).Throws<ArgumentException>();
        await Assert.That(() => factory.CreateSelect().From("RawSqlValues")
            .WhereRaw("1 = 1", "unused")).Throws<ArgumentException>();
    }

    /// <summary>Checks table and derived sources cannot overwrite one another or run duplicate callbacks.</summary>
    /// <param name="derived">Whether the first source is a subquery.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task SingleUseSelectSourceRejectsReplacement(bool derived)
    {
        var builder = Queries.CreateSelect().Select("Id");
        if (derived)
        {
            builder.FromSubquery(sub => sub.Select("Id").From("Users"), "page");
        }
        else
        {
            builder.From("Users");
        }

        var original = builder.Build().Sql;
        var callbacks = 0;
        Action<ISelectQueryBuilder> configure = sub =>
        {
            callbacks++;
            sub.Select("Id").From("Other");
        };
        await Assert.That(() => builder.From("Other")).Throws<InvalidOperationException>();
        await Assert.That(() => builder.FromSubquery(configure, "other")).Throws<InvalidOperationException>();
        await Assert.That(callbacks).IsEqualTo(0);
        await Assert.That(builder.Build().Sql).IsEqualTo(original);
    }

    /// <summary>Checks the mapped source may become a derived source once, but not after joins.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task SingleUseTypedSelectSourcePreservesMappedInitialization()
    {
        var builder = Queries.CreateSelect<UserRow>()
            .FromSubquery<UserRow>(sub => sub.Select([row => row.Id]))
            .Select([row => row.Id]);
        var original = builder.Build().Sql;
        await Assert.That(() => builder.FromSubquery<UserRow>(sub => sub.Select([row => row.Id])))
            .Throws<InvalidOperationException>();
        await Assert.That(builder.Build().Sql).IsEqualTo(original);
        var joined = Queries.CreateSelect<UserRow>();
        joined.Join<DepartmentRow>(JoinType.Left, (user, department) => user.DepartmentId == department.Id);
        await Assert.That(() => joined.FromSubquery<UserRow>(sub => sub.Select([row => row.Id])))
            .Throws<InvalidOperationException>();
    }

    /// <summary>Executes expanded predicates, including SQL null and literal string semantics.</summary>
    /// <param name="cached">Whether query templates are cached.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ExpandedPredicatesExecuteWithCachedParameters(bool cached)
    {
        IQueryCache cache = cached ? new MemoryQueryCache() : new NoCacheQueryCache();
        var factory = new SqlQueryBuilder(new SqliteDialect(), cache);
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE PredicateValues (Id INTEGER, IsActive INTEGER, Optional INTEGER, Name TEXT);
            INSERT INTO PredicateValues VALUES
                (1, 1, 10, 'A%_tail'), (2, 0, NULL, 'Ada'), (3, 1, 20, 'B%_tail'),
                (4, 1, NULL, NULL), (5, 0, 10, 'plain'), (6, 1, 30, 'Axx_tail');
            """;
        await command.ExecuteNonQueryAsync();
        foreach (var minimum in new[] { 2, 4 })
        {
            var first = minimum == 2;
            var ids = first ? new[] { 1, 3 } : new[] { 2, 5 };
            var nullableIds = new int?[] { 10, 20 };
            var options = new { User = new UserRow { Id = minimum, Name = first ? "A%_tail" : "B%_tail" } };
            var offset = 1;
            var prefix = first ? "A%_" : "B%_";
            var suffix = first ? "%_tail" : "xx_tail";
            var fragment = first ? "%_" : "xx";
            var cases = new (Expression<Func<PredicateRow, bool>> Predicate, int[] Expected)[]
            {
                (row => row.IsActive, [1, 3, 4, 6]),
                (row => !row.IsActive, [2, 5]),
                (row => !!row.IsActive, [1, 3, 4, 6]),
                (row => !(row.IsActive && row.Id < 4), [2, 4, 5, 6]),
                (row => !ids.Contains(row.Id), first ? [2, 4, 5, 6] : [1, 3, 4, 6]),
                (row => !nullableIds.Contains(row.Optional), [6]),
                (row => row.Optional.HasValue, [1, 3, 5, 6]),
                (row => !row.Optional.HasValue, [2, 4]),
                (row => row.Optional.HasValue == false, [2, 4]),
                (row => row.Optional.HasValue && row.Optional.Value >= 20, [3, 6]),
                (row => row.Optional! > 10, [3, 6]),
                (row => row.Name! == null, [4]),
                (row => row.Id + offset > options.User.Id, first ? [2, 3, 4, 5, 6] : [4, 5, 6]),
                (row => (row.Name ?? "none") == options.User.Name, first ? [1] : [3]),
                (row => (row.Name ?? "none") == "none", [4]),
                (row => row.Name!.StartsWith(prefix), first ? [1] : [3]),
                (row => row.Name!.EndsWith(suffix), first ? [1, 3] : [6]),
                (row => row.Name!.Contains(fragment), first ? [1, 3] : [6]),
                (row => !row.Name!.Contains(fragment), first ? [2, 5, 6] : [1, 2, 3, 5]),
                (row => row.Name!.Contains(fragment) == false, first ? [2, 5, 6] : [1, 2, 3, 5]),
                #pragma warning disable SA1131 // Constant-first comparison tests the reverse operand order.
                (row => false == row.Name!.Contains(fragment), first ? [2, 5, 6] : [1, 2, 3, 5]),
                (row => false == row.Optional.HasValue, [2, 4]),
                #pragma warning restore SA1131
                (row => (row.Name ?? string.Empty).StartsWith(prefix), first ? [1] : [3]),
                (row => row.Id + offset > (row.Optional ?? options.User.Id), first ? [2, 4] : [4]),
                (row => (row.Id * 2) - offset <= 3, [1, 2]),
                (row => row.Id / 2 == 1, [2, 3]),
                (row => !row.Name!.EndsWith(string.Empty), []),
                (row => row.Name!.Contains(fragment) == row.IsActive, first ? [1, 2, 3, 5] : [2, 5, 6]),
            };
            foreach (var (predicate, expected) in cases)
            {
                var query = factory.CreateSelect<PredicateRow>().Select([row => row.Id])
                    .Where(predicate).OrderBy(row => row.Id).Build();
                SetQuery(command, query);
                await using var reader = await command.ExecuteReaderAsync();
                var actual = new List<int>();
                while (await reader.ReadAsync())
                {
                    actual.Add(reader.GetInt32(0));
                }

                await Assert.That($"{predicate}: {string.Join(", ", actual)}")
                    .IsEqualTo($"{predicate}: {string.Join(", ", expected)}");
            }
        }
    }

    /// <summary>Checks null-forgiving selectors preserve SQL NULL values and nullable comparisons.</summary>
    /// <param name="cached">Whether query templates are cached.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task NullForgivingSelectorsPreserveSqlNulls(bool cached)
    {
        IQueryCache cache = cached ? new MemoryQueryCache() : new NoCacheQueryCache();
        var factory = new SqlQueryBuilder(new SqliteDialect(), cache);
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE PredicateValues (Id INTEGER, Name TEXT);
            INSERT INTO PredicateValues VALUES (1, 'Ada'), (2, NULL), (3, 'Grace');
            """;
        await command.ExecuteNonQueryAsync();
        foreach (var name in new string?[] { null, "Ada" })
        {
            var query = factory.CreateSelect<PredicateRow>().Select([row => row.Id, row => row.Name!])
                .Where(row => row.Name!, WhereOperator.Equal, name).OrderBy(row => row.Id).Build();
            var predicate = factory.CreateSelect<PredicateRow>().Select([row => row.Id, row => row.Name!])
                .Where(row => row.Name! == name).OrderBy(row => row.Id).Build();
            await Assert.That(query.Sql).IsEqualTo(predicate.Sql);
            await Assert.That(query.Parameters.Select(parameter => parameter.Value)
                .SequenceEqual(predicate.Parameters.Select(parameter => parameter.Value))).IsTrue();
            SetQuery(command, query);
            await using var reader = await command.ExecuteReaderAsync();
            await Assert.That(await reader.ReadAsync()).IsTrue();
            await Assert.That(reader.GetInt32(0)).IsEqualTo(name is null ? 2 : 1);
            await Assert.That(reader.IsDBNull(1)).IsEqualTo(name is null);
            if (name is not null)
            {
                await Assert.That(reader.GetString(1)).IsEqualTo(name);
            }

            await Assert.That(await reader.ReadAsync()).IsFalse();
        }
    }

    /// <summary>Checks expanded predicates share mapped column resolution across builder shapes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Compiler-generated projection accessors are statically referenced; the tree is only inspected.")]
    public async Task ExpandedPredicatesSupportGroupsWritesProjectionsAndJoins()
    {
        var factory = new SqlQueryBuilder(new SqliteDialect());
        var grouped = factory.CreateSelect<PredicateRow>().Select([row => row.Id])
            .Where(group => group.Where(row => !(row.IsActive || row.Optional.HasValue))).Build();
        await Assert.That(grouped.Sql).IsEqualTo(
            "SELECT \"Id\" FROM \"PredicateValues\" WHERE (NOT ((\"IsActive\" = @p0 OR \"Optional\" IS NOT NULL)))");
        var update = factory.CreateUpdate<PredicateRow>().Set(row => row.Name, "New")
            .Where(row => !row.IsActive && row.Id + 1 > 2).Build();
        await Assert.That(update.Sql).IsEqualTo(
            "UPDATE \"PredicateValues\" SET \"Name\" = @p0 WHERE (NOT (\"IsActive\" = @p1) AND (\"Id\" + @p2) > @p3)");
        var delete = factory.CreateDelete<PredicateRow>().Where(row => !row.Optional.HasValue).Build();
        await Assert.That(delete.Sql).IsEqualTo("DELETE FROM \"PredicateValues\" WHERE \"Optional\" IS NULL");
        var projected = factory.CreateSelect<PredicateRow>().Select(row => new { row.Id, row.IsActive })
            .Where(row => !row.IsActive && row.Id + 1 > 2).Build();
        await Assert.That(projected.Sql.EndsWith(
            "WHERE (NOT (\"projection\".\"IsActive\" = @p0) AND (\"projection\".\"Id\" + @p1) > @p2)", StringComparison.Ordinal)).IsTrue();
        var joined = factory.CreateSelect<UserRow>().Select([row => row.Id])
            .Join<DepartmentRow>(JoinType.Left, (user, department) => user.DepartmentId == department.Id)
            .Where(row => !(row.Left.Id + 1 > row.Right.Id + 2) || row.Right.Name.StartsWith("A")).Build();
        await Assert.That(joined.Sql.EndsWith(
            "WHERE (NOT (((\"t0\".\"Id\" + @p0) > (\"t1\".\"department_key\" + @p1))) OR substr(\"t1\".\"label\", 1, length(@p2)) = @p3)",
            StringComparison.Ordinal)).IsTrue();
        var named = factory.CreateSelect<UserRow>().Select([row => row.Id])
            .Join<DepartmentRow>(JoinType.Left, (user, department) => user.DepartmentId == department.Id)
            .As((user, department) => new { User = user, Department = department })
            .Where(row => row.User.Id + 1 > row.Department.Id + 2 && !row.Department.Name.Contains("x")).Build();
        await Assert.That(named.Sql.EndsWith(
            "WHERE (((\"t0\".\"Id\" + @p0) > (\"t1\".\"department_key\" + @p1)) AND NOT (instr(\"t1\".\"label\", @p2) > 0))",
            StringComparison.Ordinal)).IsTrue();
    }

    /// <summary>Executes EF-style LIKE, string equality, and string scalar predicates.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ExpressionPredicatesTranslateLikeStringEqualsAndStringMethods()
    {
        var factory = new SqlQueryBuilder(new SqliteDialect());
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE PredicateValues (Id INTEGER, IsActive INTEGER, Optional INTEGER, Name TEXT);
            INSERT INTO PredicateValues VALUES
                (1, 1, 10, 'Alpha'), (2, 0, NULL, 'ALPHA'), (3, 1, 20, 'A%_tail'),
                (4, 1, NULL, ' beta '), (5, 0, 10, 'plain'), (6, 1, 30, 'Axx_tail'),
                (7, 0, NULL, NULL);
            """;
        await command.ExecuteNonQueryAsync();

        var cases = new (Expression<Func<PredicateRow, bool>> Predicate, int[] Expected)[]
        {
            (row => EF.Functions.Like(row.Name!, "AL%"), [1, 2]),
            (row => EF.Functions.Like(row.Name!, "A!%!_tail", "!"), [3]),
            (row => row.Name!.Equals("Alpha"), [1]),
            (row => string.Equals(row.Name, "Alpha"), [1]),
            (row => string.Equals(row.Name, "alpha", StringComparison.OrdinalIgnoreCase), [1, 2]),
            (row => string.Equals(row.Name, (string?)null), [7]),
            (row => row.Name!.ToLower() == "alpha", [1, 2]),
            (row => row.Name!.ToUpperInvariant() == "ALPHA", [1, 2]),
            (row => row.Name!.Trim() == "beta", [4]),
            (row => row.Name!.Substring(1, 2) == "lp", [1]),
        };
        foreach (var (predicate, expected) in cases)
        {
            var query = factory.CreateSelect<PredicateRow>().Select([row => row.Id])
                .Where(predicate).OrderBy(row => row.Id).Build();
            SetQuery(command, query);
            var actual = new List<int>();
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                actual.Add(reader.GetInt32(0));
            }

            await Assert.That(actual.SequenceEqual(expected)).IsTrue();
        }

        foreach (var dialect in new ISqlDialect[]
        {
            new SqliteDialect(), new PostgreSqlDialect(), new MySqlDialect(), new MariaDbDialect(),
        })
        {
            foreach (var (predicate, _) in cases)
            {
                var query = new SqlQueryBuilder(dialect).CreateSelect<PredicateRow>()
                    .Select([row => row.Id]).Where(predicate).Build();
                await Assert.That(query.Sql).Contains(" WHERE ");
            }
        }

        var cachedFactory = new SqlQueryBuilder(new SqliteDialect(), new MemoryQueryCache());
        var pattern = "AL%";
        Expression<Func<PredicateRow, bool>> cachedPredicate = row => EF.Functions.Like(row.Name!, pattern);
        foreach (var (value, expected) in new[] { ("AL%", new[] { 1, 2 }), ("Axx%", new[] { 6 }) })
        {
            pattern = value;
            var query = cachedFactory.CreateSelect<PredicateRow>().Select([row => row.Id])
                .Where(cachedPredicate).OrderBy(row => row.Id).Build();
            SetQuery(command, query);
            var actual = new List<int>();
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                actual.Add(reader.GetInt32(0));
            }

            await Assert.That(actual.SequenceEqual(expected)).IsTrue();
        }
    }

    /// <summary>Executes scalar math/date predicates and translates top-level boolean conditionals.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Compiler-generated projection accessors are statically referenced; the tree is only inspected.")]
    public async Task ExpressionPredicatesTranslateMathDatePartsConditionalsAndConversions()
    {
        var factory = new SqlQueryBuilder(new SqliteDialect());
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE PredicateValues (Id INTEGER, IsActive INTEGER, Optional INTEGER, Name TEXT);
            INSERT INTO PredicateValues VALUES
                (1, 1, 10, 'Alpha'), (2, 0, NULL, 'ALPHA'), (3, 1, 20, 'A%_tail'),
                (4, 1, NULL, ' beta '), (5, 0, 10, 'plain'), (6, 1, 30, 'Axx_tail'),
                (7, 0, NULL, NULL);
            CREATE TABLE DateFunctionValues (CreatedAt TEXT NOT NULL);
            INSERT INTO DateFunctionValues VALUES ('2024-01-02'), ('2025-03-04');
            """;
        await command.ExecuteNonQueryAsync();

        var cases = new (Expression<Func<PredicateRow, bool>> Predicate, int[] Expected)[]
        {
            (row => Math.Abs(row.Id - 3) == 1, [2, 4]),
            (row => Math.Sqrt(row.Id) >= 2, [4, 5, 6, 7]),
            (row => Math.Pow(row.Id, 2) >= 25, [5, 6, 7]),
            (row => Math.Log(row.Id) > 0, [2, 3, 4, 5, 6, 7]),
            (row => Math.Log(row.Id, 2) >= 2, [4, 5, 6, 7]),
            (row => Math.Log10(row.Id) >= 0.6, [4, 5, 6, 7]),
            (row => Math.Sign(row.Id) > 0, [1, 2, 3, 4, 5, 6, 7]),
            (row => Math.Exp(row.Id) > 0
                && Math.Sin(row.Id) > -1
                && Math.Cos(row.Id) < 1
                && Math.Tan(row.Id) < 100
                && Math.Asin(row.Id / 10.0) > 0
                && Math.Acos(row.Id / 10.0) > 0
                && Math.Atan(row.Id) > 0
                && Math.Atan2(row.Id, 1) > 0, [1, 2, 3, 4, 5, 6, 7]),
        };
        foreach (var (predicate, expected) in cases)
        {
            var query = factory.CreateSelect<PredicateRow>().Select([row => row.Id])
                .Where(predicate).OrderBy(row => row.Id).Build();
            SetQuery(command, query);
            var actual = new List<int>();
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                actual.Add(reader.GetInt32(0));
            }

            await Assert.That(actual.SequenceEqual(expected)).IsTrue();
        }

        foreach (var dialect in new ISqlDialect[]
        {
            new SqliteDialect(), new PostgreSqlDialect(), new MySqlDialect(), new MariaDbDialect(),
        })
        {
            foreach (var (predicate, _) in cases)
            {
                var query = new SqlQueryBuilder(dialect).CreateSelect<PredicateRow>()
                    .Select([row => row.Id]).Where(predicate).Build();
                await Assert.That(query.Sql).Contains(" WHERE ");
            }
        }

        var conditional = factory.CreateSelect<PredicateRow>().Select([row => row.Id])
            .Where(row => row.Id == 1 ? row.IsActive : !row.IsActive).OrderBy(row => row.Id).Build();
        SetQuery(command, conditional);
        var conditionalIds = new List<int>();
        await using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                conditionalIds.Add(reader.GetInt32(0));
            }
        }

        await Assert.That(conditionalIds.SequenceEqual([1, 2, 5, 7])).IsTrue();

        var converted = factory.CreateSelect<PredicateRow>().Select([row => row.Id])
            .Where(row => (long)row.Id == 2L).Build();
        SetQuery(command, converted);
        await using (var reader = await command.ExecuteReaderAsync())
        {
            await Assert.That(await reader.ReadAsync()).IsTrue();
            await Assert.That(reader.GetInt32(0)).IsEqualTo(2);
            await Assert.That(await reader.ReadAsync()).IsFalse();
        }

        var datePart = factory.CreateSelect<DateFunctionRow>()
            .Where(row => row.CreatedAt.Year == 2024)
            .Select(row => new { Year = row.CreatedAt.Year }).Build();
        SetQuery(command, datePart);
        await using var dateReader = await command.ExecuteReaderAsync();
        await Assert.That(await dateReader.ReadAsync()).IsTrue();
        await Assert.That(dateReader.GetInt32(0)).IsEqualTo(2024);
        await Assert.That(await dateReader.ReadAsync()).IsFalse();
    }

    /// <summary>Checks repeated function arguments and comparisons bind cached parameters in SQL order.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ExpandedPredicatesCacheDialectParametersInRenderingOrder()
    {
        foreach (var dialect in new ISqlDialect[] { new SqliteDialect(), new PostgreSqlDialect(), new MySqlDialect(), new MariaDbDialect() })
        {
            var cached = new SqlQueryBuilder(dialect, new MemoryQueryCache());
            foreach (var value in new[] { "A", "B" })
            {
                var fallback = value + "fallback";
                var needle = value + "needle";
                var prefix = value + "prefix";
                var suffix = value + "suffix";
                Expression<Func<PredicateRow, bool>> predicate = row =>
                    !((row.Name ?? fallback).Contains(needle)
                        || row.Name!.StartsWith(prefix)
                        || row.Name!.EndsWith(suffix))
                    && row.Id + 1 > (row.Optional ?? 2);
                var query = cached.CreateSelect<PredicateRow>().Select([row => row.Id]).Where(predicate).Build();
                var uncached = new SqlQueryBuilder(dialect, new NoCacheQueryCache())
                    .CreateSelect<PredicateRow>().Select([row => row.Id]).Where(predicate).Build();
                object[] functionValues = dialect is MySqlDialect or MariaDbDialect
                    ? [needle, fallback, prefix, prefix, suffix, suffix]
                    : dialect is SqliteDialect
                        ? [fallback, needle, prefix, prefix, suffix, suffix, suffix]
                        : [fallback, needle, prefix, prefix, suffix, suffix];
                await Assert.That(query.Sql).IsEqualTo(uncached.Sql);
                await Assert.That(query.Parameters.Select(parameter => parameter.Value).SequenceEqual(functionValues.Concat([1, 2]))).IsTrue();
                await Assert.That(query.Parameters.Select(parameter => parameter.Value)
                    .SequenceEqual(uncached.Parameters.Select(parameter => parameter.Value))).IsTrue();
            }

            var comparison = cached.CreateSelect<PredicateRow>().Select([row => row.Id])
                .Where(row => row.Name!.Contains("x") == row.IsActive).Build();
            await Assert.That(comparison.Sql).Contains(") = ");
        }
    }

    /// <summary>Checks public captured properties and collections are evaluated when adding the filter.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ExpandedPredicatesSnapshotCapturedProperties()
    {
        var factory = new SqlQueryBuilder(new SqliteDialect());
        var options = new { User = new UserRow { Id = 2, Name = "A" }, Ids = new List<int> { 2, 3 } };
        var query = factory.CreateSelect<UserRow>().Select([row => row.Id])
            .Where(row => row.Id > options.User.Id && row.Name.StartsWith(options.User.Name) && !options.Ids.Contains(row.Id));
        options.User.Id = 99;
        options.User.Name = "changed";
        options.Ids.Clear();
        var built = query.Build();
        await Assert.That(built.Parameters.Select(parameter => parameter.Value).SequenceEqual(new object[] { 2, "A", "A", 2, 3 })).IsTrue();
        await Assert.That(built.Sql.EndsWith("\"Id\" NOT IN (@p3, @p4))", StringComparison.Ordinal)).IsTrue();
    }

    /// <summary>Checks unsupported overloads, null arguments, and getter failures do not mutate a query.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ExpandedPredicatesRejectUnsupportedShapesWithoutMutation()
    {
        var factory = new SqlQueryBuilder(new SqliteDialect());
        var query = factory.CreateSelect<PredicateRow>().Select([row => row.Id]).Where(row => row.Id == 1);
        var throwing = new ThrowingPredicateValue();
        var cultureComparison = StringComparison.CurrentCulture;
        await Assert.That(() => query.Where(row => row.IsActive && row.Name!.Contains(null!))).Throws<ArgumentException>();
        await Assert.That(() => query.Where(row => row.Name!.StartsWith("a", cultureComparison))).Throws<NotSupportedException>();
        await Assert.That(() => query.Where(row => row.Id == DateTime.Now.Day)).Throws<ArgumentException>();
        await Assert.That(() => query.Where(row => row.Id == throwing.Value)).Throws<System.Reflection.TargetInvocationException>();
        await Assert.That(() => query.Where(row => checked(row.Id + 1) > 2)).Throws<ArgumentException>();
        var built = query.Build();
        await Assert.That(built.Sql).IsEqualTo("SELECT \"Id\" FROM \"PredicateValues\" WHERE \"Id\" = @p0");
        await Assert.That(built.Parameters.Count).IsEqualTo(1);
    }

    /// <summary>Checks expression filters preserve mappings, grouping, and cached parameter values.</summary>
    /// <param name="cached">Whether to cache queries.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task TypedExpressionFiltersCombineWithEnumConditions(bool cached)
    {
        IQueryCache cache = cached ? new MemoryQueryCache() : new NoCacheQueryCache();
        var factory = new SqlQueryBuilder(new SqliteDialect(), cache);
        foreach (var minimum in new[] { 1, 2 })
        {
            var name = "Ada";
            var query = factory.CreateSelect<UserRow>().Select([user => user.Id])
                .Where(user => user.DepartmentId > minimum && (user.Name == name || user.Name == null))
                .AndWhere(user => user.Id != user.DepartmentId)
                .OrWhere(user => user.Id, WhereOperator.Equal, 9)
                .Build();
            await Assert.That(query.Sql).IsEqualTo(
                "SELECT \"Id\" FROM \"Users\" WHERE (\"department_id\" > @p0 AND (\"Name\" = @p1 OR \"Name\" IS NULL)) AND \"Id\" <> \"department_id\" OR \"Id\" = @p2");
            await Assert.That(query.Parameters[0].Value).IsEqualTo(minimum);
            await Assert.That(query.Parameters[1].Value).IsEqualTo(name);
            await Assert.That(query.Parameters[2].Value).IsEqualTo(9);
        }
    }

    /// <summary>Checks collection membership executes with snapshotted values and cached parameter rebinding.</summary>
    /// <param name="cached">Whether to cache queries.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CollectionContainsPredicatesExecuteWithCachedParameters(bool cached)
    {
        IQueryCache cache = cached ? new MemoryQueryCache() : new NoCacheQueryCache();
        var factory = new SqlQueryBuilder(new SqliteDialect(), cache);
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE Users (Id INTEGER, department_id INTEGER, Name TEXT);
            INSERT INTO Users VALUES (1, 10, 'Ada'), (2, 20, 'Grace'), (3, 10, 'Linus');
            """;
        await command.ExecuteNonQueryAsync();
        foreach (var values in new[] { new[] { 1, 3 }, new[] { 2, 3 }, new[] { 1 } })
        {
            var ids = values.ToArray();
            var query = factory.CreateSelect<UserRow>().Select([row => row.Id])
                .Where(row => ids.Contains(row.Id) && row.Id > 0).OrderBy(row => row.Id).Build();
            await Assert.That(query.Sql).IsEqualTo(
                $"SELECT \"Id\" FROM \"Users\" WHERE (\"Id\" IN ({string.Join(", ", Enumerable.Range(0, values.Length).Select(index => $"@p{index}"))}) AND \"Id\" > @p{values.Length}) ORDER BY \"Id\" ASC");
            await Assert.That(query.Parameters.Take(values.Length).Select(parameter => parameter.Value).SequenceEqual(values.Cast<object>())).IsTrue();
            ids[0] = 99;
            SetQuery(command, query);
            await using var reader = await command.ExecuteReaderAsync();
            var actual = new List<int>();
            while (await reader.ReadAsync())
            {
                actual.Add(reader.GetInt32(0));
            }

            await Assert.That(actual.SequenceEqual(values)).IsTrue();
        }
    }

    /// <summary>Checks collection membership uses mapped columns in groups, writes, projections, and joins.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Compiler-generated projection accessors are statically referenced; the tree is only inspected.")]
    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "The int array initializer is inspected for SQL IN values; the expression tree is never compiled.")]
    public async Task CollectionContainsPredicatesSupportCollectionAndBuilderShapes()
    {
        var factory = new SqlQueryBuilder(new SqliteDialect());
        var ids = new List<int> { 1, 2 };
        ICollection<int> collection = ids;
        ISet<int> set = new HashSet<int>(ids);
        var hashSet = new HashSet<int>(ids);
        var predicates = new Expression<Func<MappedRow, bool>>[]
        {
            row => ids.Contains(row.Id),
            row => collection.Contains(row.Id),
            row => set.Contains(row.Id),
            row => hashSet.Contains(row.Id),
            row => Enumerable.Contains(ids, row.Id),
            row => new[] { 1, 2 }.Contains(row.Id),
        };
        foreach (var predicate in predicates)
        {
            var mapped = factory.CreateSelect<MappedRow>().Select([row => row.Id]).Where(predicate).Build();
            await Assert.That(mapped.Sql).IsEqualTo("SELECT \"row_id\" FROM \"mapped\"\"rows\" WHERE \"row_id\" IN (@p0, @p1)");
        }

        var grouped = factory.CreateSelect<UserRow>().Select([row => row.Id])
            .Where(group => group.Where(row => ids.Contains(row.Id))).Build();
        await Assert.That(grouped.Sql).IsEqualTo("SELECT \"Id\" FROM \"Users\" WHERE (\"Id\" IN (@p0, @p1))");
        var update = factory.CreateUpdate<UserRow>().Set(row => row.Name, "New")
            .Where(row => ids.Contains(row.Id)).Build();
        await Assert.That(update.Sql).IsEqualTo("UPDATE \"Users\" SET \"Name\" = @p0 WHERE \"Id\" IN (@p1, @p2)");
        var delete = factory.CreateDelete<UserRow>().Where(row => ids.Contains(row.Id)).Build();
        await Assert.That(delete.Sql).IsEqualTo("DELETE FROM \"Users\" WHERE \"Id\" IN (@p0, @p1)");
        var projected = factory.CreateSelect<UserRow>().Select(row => new { row.Id })
            .Where(row => ids.Contains(row.Id)).Build();
        await Assert.That(projected.Sql).IsEqualTo(
            "SELECT \"projection\".\"Id\" FROM (SELECT \"Id\" AS \"Id\" FROM \"Users\") AS \"projection\" WHERE \"projection\".\"Id\" IN (@p0, @p1)");
        var joined = factory.CreateSelect<UserRow>().Select([row => row.Id])
            .Join<DepartmentRow>(JoinType.Left, (user, department) => user.DepartmentId == department.Id)
            .Where(row => ids.Contains(row.Right.Id)).Build();
        await Assert.That(joined.Sql.EndsWith("WHERE \"t1\".\"department_key\" IN (@p0, @p1)", StringComparison.Ordinal)).IsTrue();
    }

    /// <summary>Checks invalid membership calls preserve the previous query and existing IN validation.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CollectionContainsPredicatesRejectInvalidCollectionsWithoutMutation()
    {
        var factory = new SqlQueryBuilder(new SqliteDialect());
        var query = factory.CreateSelect<UserRow>().Select([row => row.Id]).Where(row => row.Id == 1);
        int[] empty = [];
        int[] missing = null!;
        string?[] names = ["Ada", null];
        var ids = new[] { 1, 2 };
        await Assert.That(() => query.Where(row => empty.Contains(row.Id))).Throws<ArgumentException>();
        await Assert.That(() => query.Where(row => missing.Contains(row.Id))).Throws<ArgumentException>();
        await Assert.That(() => query.Where(row => names.Contains(row.Name))).Throws<ArgumentException>();
        await Assert.That(() => query.Where(row => ids.Contains(row.Id, EqualityComparer<int>.Default))).Throws<ArgumentException>();
        await Assert.That(() => query.Where(row => ids.Contains(row.Id + 1))).Throws<ArgumentException>();
        await Assert.That(() => query.Where(row => "Ada".Contains(row.Name))).Throws<ArgumentException>();
        var built = query.Build();
        await Assert.That(built.Sql).IsEqualTo("SELECT \"Id\" FROM \"Users\" WHERE \"Id\" = @p0");
        await Assert.That(built.Parameters.Count).IsEqualTo(1);
    }

    #pragma warning disable SA1131 // Constant-first comparisons are intentional test cases.
    /// <summary>Checks grouped and write predicates and rejects unsupported expressions without changing state.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TypedExpressionFiltersWorkInGroupsAndWrites()
    {
        var factory = new SqlQueryBuilder(new SqliteDialect());
        var select = factory.CreateSelect<UserRow>().Select([user => user.Id]);
        var query = select.Where(group => group.Where(user => user.Id > 2).OrWhere(user => user.Name == "Ada")).Build();
        await Assert.That(query.Sql).IsEqualTo("SELECT \"Id\" FROM \"Users\" WHERE (\"Id\" > @p0 OR \"Name\" = @p1)");
        var update = factory.CreateUpdate<UserRow>().Set(user => user.Name, "New")
            .Where(user => user.Id > 2).OrWhere(user => user.Name == "Ada").Build();
        await Assert.That(update.Sql).IsEqualTo("UPDATE \"Users\" SET \"Name\" = @p0 WHERE \"Id\" > @p1 OR \"Name\" = @p2");
        var delete = factory.CreateDelete<UserRow>().Where(user => 2 < user.Id && user.Name != null).Build();
        await Assert.That(delete.Sql).IsEqualTo("DELETE FROM \"Users\" WHERE (\"Id\" > @p0 AND \"Name\" IS NOT NULL)");
    }

    /// <summary>Checks every comparison, including constant-first operands and reversed inequalities.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TypedExpressionComparisonOperatorsWorkOnEitherSide()
    {
        var factory = new SqlQueryBuilder(new SqliteDialect());
        var cases = new (Expression<Func<UserRow, bool>> Predicate, string Operator)[]
        {
            (row => row.Id == 1, "="),
            (row => 1 == row.Id, "="),
            (row => row.Id != 1, "<>"),
            (row => 1 != row.Id, "<>"),
            (row => row.Id > 1, ">"),
            (row => 1 > row.Id, "<"),
            (row => row.Id >= 1, ">="),
            (row => 1 >= row.Id, "<="),
            (row => row.Id < 1, "<"),
            (row => 1 < row.Id, ">"),
            (row => row.Id <= 1, "<="),
            (row => 1 <= row.Id, ">="),
        };
        foreach (var (predicate, op) in cases)
        {
            var query = factory.CreateSelect<UserRow>().Select([row => row.Id]).Where(predicate).Build();
            await Assert.That(query.Sql).IsEqualTo($"SELECT \"Id\" FROM \"Users\" WHERE \"Id\" {op} @p0");
            await Assert.That(query.Parameters.Count).IsEqualTo(1);
            await Assert.That(query.Parameters[0].Value).IsEqualTo(1);
        }
    }

    /// <summary>Checks nullable, mapped, projected and joined expression filters.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Compiler-generated projection accessors are statically referenced; the tree is only inspected.")]
    public async Task TypedExpressionFiltersResolveNullableMappedProjectedAndJoinedColumns()
    {
        var factory = new SqlQueryBuilder(new SqliteDialect());
        int? missing = null;
        var nullable = factory.CreateSelect<NullableUserRow>().Select([row => row.Id])
            .Where(row => missing == row.DepartmentId).OrWhere(row => row.DepartmentId != null).Build();
        await Assert.That(nullable.Sql).IsEqualTo(
            "SELECT \"Id\" FROM \"Users\" WHERE \"department_id\" IS NULL OR \"department_id\" IS NOT NULL");
        await Assert.That(nullable.Parameters.Count).IsEqualTo(0);

        var mapped = factory.CreateSelect<MappedRow>().Select([row => row.Id]).Where(row => 1 == row.Id).Build();
        await Assert.That(mapped.Sql).IsEqualTo("SELECT \"row_id\" FROM \"mapped\"\"rows\" WHERE \"row_id\" = @p0");

        var projected = factory.CreateSelect<UserRow>().Select(row => new { row.Id, row.Name })
            .Where(row => row.Id >= 2 && row.Name == "Ada").OrWhere(row => row.Id == 3).Build();
        await Assert.That(projected.Sql).IsEqualTo(
            "SELECT \"projection\".\"Id\", \"projection\".\"Name\" FROM (SELECT \"Id\" AS \"Id\", \"Name\" AS \"Name\" FROM \"Users\") AS \"projection\" WHERE (\"projection\".\"Id\" >= @p0 AND \"projection\".\"Name\" = @p1) OR \"projection\".\"Id\" = @p2");

        var joined = factory.CreateSelect<UserRow>().Select([row => row.Id])
            .Where(row => row.DepartmentId == 10)
            .Join<DepartmentRow>(JoinType.Left, (user, department) => user.DepartmentId == department.Id)
            .Where(row => row.Right.Name == "Engineering").Build();
        await Assert.That(joined.Sql.Contains("\"t0\".\"department_id\" = @p0 AND \"t1\".\"label\" = @p1")).IsTrue();
    }

    #pragma warning restore SA1131
    /// <summary>Checks unsupported expressions and unmapped properties are rejected atomically.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TypedExpressionFiltersRejectUnsupportedShapesWithoutMutation()
    {
        var factory = new SqlQueryBuilder(new SqliteDialect());
        var query = factory.CreateSelect<MappedRow>().Select([row => row.Id]).Where(row => row.Id == 1);
        var cultureComparison = StringComparison.CurrentCulture;
        await Assert.That(() => query.Where(row => checked(row.Id + 1) == 2)).Throws<ArgumentException>();
        await Assert.That(() => query.Where(row => row.Ignored == "value")).Throws<ArgumentException>();
        await Assert.That(() => query.Where(row => row.Name.StartsWith("x", cultureComparison))).Throws<NotSupportedException>();
        var built = query.Build();
        await Assert.That(built.Sql).IsEqualTo("SELECT \"row_id\" FROM \"mapped\"\"rows\" WHERE \"row_id\" = @p0");
        await Assert.That(built.Parameters.Count).IsEqualTo(1);
    }

    /// <summary>Executes expression predicates against SQLite with changing cached values.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TypedExpressionFiltersExecuteWithCachedParameters()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE Users (Id INTEGER, department_id INTEGER, Name TEXT);
            INSERT INTO Users VALUES (1, 10, 'Ada'), (2, 20, NULL), (3, 10, 'Grace'), (4, 20, 'Ada');
            """;
        await command.ExecuteNonQueryAsync();
        var factory = new SqlQueryBuilder(new SqliteDialect());
        foreach (var (minimum, expected) in new[] { (1, new[] { 1, 2, 4 }), (3, new[] { 4 }) })
        {
            var name = "Ada";
            var query = factory.CreateSelect<UserRow>().Select([row => row.Id])
                .Where(row => minimum <= row.Id && (row.Name == name || row.Name == null))
                .OrderBy(row => row.Id).Build();
            SetQuery(command, query);
            await using var reader = await command.ExecuteReaderAsync();
            var ids = new List<int>();
            while (await reader.ReadAsync())
            {
                ids.Add(reader.GetInt32(0));
            }

            await Assert.That(ids.SequenceEqual(expected)).IsTrue();
        }

        var update = factory.CreateUpdate<UserRow>().Set(row => row.Name, "Updated")
            .Where(row => row.Id >= 3 && row.Name == "Ada").Build();
        SetQuery(command, update);
        await Assert.That(await command.ExecuteNonQueryAsync()).IsEqualTo(1);
        var delete = factory.CreateDelete<UserRow>().Where(row => row.Name == null || row.Name == "Updated").Build();
        SetQuery(command, delete);
        await Assert.That(await command.ExecuteNonQueryAsync()).IsEqualTo(2);
    }

    /// <summary>Checks named sides resolve columns, grouping, and parameter values independently of member order.</summary>
    /// <param name="cached">Whether to cache SQL.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Compiler-generated shape accessors are statically referenced; the tree is only inspected.")]
    public async Task NamedJoinFiltersResolveBothSides(bool cached)
    {
        IQueryCache cache = cached ? new MemoryQueryCache() : new NoCacheQueryCache();
        var factory = new SqlQueryBuilder(new SqliteDialect(), cache);
        foreach (var minimum in new[] { 1, 2 })
        {
            var label = "Engineering";
            var query = factory.CreateSelect<UserRow>().Select([row => row.Id])
                .Select<DepartmentRow>(row => row.Name)
                .Join<DepartmentRow>(JoinType.Left, (user, department) => user.DepartmentId == department.Id)
                .As((user, department) => new { Department = department, User = user })
                .Where(x => x.Department.Name == label && (x.User.Id > minimum || x.Department.Name == null))
                .AndWhere(x => x.User.DepartmentId == x.Department.Id)
                .OrWhere(x => x.Department.Id, WhereOperator.In, new[] { 10, 20 })
                .OrderBy(x => x.User.Id)
                .OrderByDescending(x => x.Department.Name)
                .Build();
            await Assert.That(query.Sql).IsEqualTo(
                "SELECT \"t0\".\"Id\", \"t1\".\"label\" FROM \"Users\" AS \"t0\" LEFT JOIN \"Departments\" AS \"t1\" ON \"t0\".\"department_id\" = \"t1\".\"department_key\" WHERE (\"t1\".\"label\" = @p0 AND (\"t0\".\"Id\" > @p1 OR \"t1\".\"label\" IS NULL)) AND \"t0\".\"department_id\" = \"t1\".\"department_key\" OR \"t1\".\"department_key\" IN (@p2, @p3) ORDER BY \"t0\".\"Id\" ASC, \"t1\".\"label\" DESC");
            await Assert.That(query.Parameters[0].Value).IsEqualTo(label);
            await Assert.That(query.Parameters[1].Value).IsEqualTo(minimum);
            await Assert.That(query.Parameters[2].Value).IsEqualTo(10);
            await Assert.That(query.Parameters[3].Value).IsEqualTo(20);
        }
    }

    /// <summary>Checks invalid shapes and filters do not mutate the existing query.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Compiler-generated shape accessors are statically referenced; the tree is only inspected.")]
    public async Task NamedJoinRejectsInvalidShapesAndFilters()
    {
        var factory = new SqlQueryBuilder(new SqliteDialect());
        var joined = factory.CreateSelect<UserRow>().Select([row => row.Id])
            .Join<DepartmentRow>(JoinType.Left, (user, department) => user.DepartmentId == department.Id);
        await Assert.That(() => joined.As((user, department) => new { User = user, Again = user })).Throws<ArgumentException>();
        await Assert.That(() => joined.As((user, department) => new { User = user, Department = department.Id })).Throws<ArgumentException>();
        var named = joined.As((user, department) => new { User = user, Department = department });
        await Assert.That(() => named.Where(x => x.User.Id + 1, WhereOperator.Equal, 2)).Throws<ArgumentException>();
        await Assert.That(joined.Build().Parameters.Count).IsEqualTo(0);
        var chained = joined.Join<DepartmentRow, CompanyRow>(
                JoinType.Inner, (department, company) => department.CompanyId == company.Id)
            .As((department, company) => new { Department = department, Company = company })
            .Where(x => x.Department.CompanyId == x.Company.Id)
            .Build();
        await Assert.That(chained.Sql.Contains("\"t1\".\"CompanyId\" = \"t2\".\"Id\"")).IsTrue();
    }

    /// <summary>Checks consecutive named joins preserve filters and outer-join rows, including cached values.</summary>
    /// <param name="cached">Whether to cache SQL.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Compiler-generated shape accessors are statically referenced; the tree is only inspected.")]
    public async Task NamedJoinsCanBeChainedAndExecuted(bool cached)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE Users (Id INTEGER, department_id INTEGER);
            CREATE TABLE Departments (department_key INTEGER, CompanyId INTEGER);
            CREATE TABLE Companies (Id INTEGER, Name TEXT);
            INSERT INTO Users VALUES (1, 10), (2, 20), (3, 30), (4, 10);
            INSERT INTO Departments VALUES (10, 100), (20, 200);
            INSERT INTO Companies VALUES (100, 'Alpha'), (200, 'Beta');
            """;
        await command.ExecuteNonQueryAsync();
        IQueryCache cache = cached ? new MemoryQueryCache() : new NoCacheQueryCache();
        var factory = new SqlQueryBuilder(new SqliteDialect(), cache);

        foreach (var (company, expectedId) in new[] { ("Alpha", 1), ("Beta", 2) })
        {
            var query = factory.CreateSelect<UserRow>()
                .Select([user => user.Id])
                .Select<CompanyRow>(companyRow => companyRow.Name)
                .Join<DepartmentRow>(JoinType.Left, (user, department) => user.DepartmentId == department.Id)
                .As((user, department) => new { Person = user, Division = department })
                .Where(x => x.Person.Id, WhereOperator.LessThan, 4)
                .Join<DepartmentRow, CompanyRow>(JoinType.Left, (department, companyRow) => department.CompanyId == companyRow.Id)
                .As((department, companyRow) => new { Organization = companyRow, Division = department })
                .AndWhere(x => x.Organization.Name == company || x.Organization.Name == null)
                .OrderBy(user => user.Id)
                .Build();

            await Assert.That(query.Sql).IsEqualTo(
                "SELECT \"t0\".\"Id\", \"t2\".\"Name\" FROM \"Users\" AS \"t0\" LEFT JOIN \"Departments\" AS \"t1\" ON \"t0\".\"department_id\" = \"t1\".\"department_key\" LEFT JOIN \"Companies\" AS \"t2\" ON \"t1\".\"CompanyId\" = \"t2\".\"Id\" WHERE \"t0\".\"Id\" < @p0 AND (\"t2\".\"Name\" = @p1 OR \"t2\".\"Name\" IS NULL) ORDER BY \"t0\".\"Id\" ASC");
            await Assert.That(query.Parameters[0].Value).IsEqualTo(4);
            await Assert.That(query.Parameters[1].Value).IsEqualTo(company);
            SetQuery(command, query);
            await using var reader = await command.ExecuteReaderAsync();
            var ids = new List<int>();
            while (await reader.ReadAsync())
            {
                ids.Add(reader.GetInt32(0));
            }

            await Assert.That(ids.SequenceEqual(new[] { expectedId, 3 })).IsTrue();
        }
    }

    /// <summary>Checks named selector and predicate overloads combine filters on the intended sides.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Compiler-generated shape accessors are statically referenced; the tree is only inspected.")]
    public async Task NamedJoinFilterOverloadsPreserveOperatorsAndParameters()
    {
        var factory = new SqlQueryBuilder(new SqliteDialect());
        var query = factory.CreateSelect<UserRow>()
            .Select([user => user.Id])
            .Join<DepartmentRow>(JoinType.Left, (user, department) => user.DepartmentId == department.Id)
            .As((user, department) => new { Person = user, Division = department })
            .Where(x => x.Person.Id, WhereOperator.Between, 1, 5)
            .AndWhere(x => x.Division.Name, WhereOperator.Like, "Eng%")
            .OrWhere(x => x.Division.Id, WhereOperator.IsNull)
            .AndWhere(x => x.Person.DepartmentId == x.Division.Id)
            .OrWhere(x => x.Person.Id == 9)
            .Build();

        await Assert.That(query.Sql).IsEqualTo(
            "SELECT \"t0\".\"Id\" FROM \"Users\" AS \"t0\" LEFT JOIN \"Departments\" AS \"t1\" ON \"t0\".\"department_id\" = \"t1\".\"department_key\" WHERE \"t0\".\"Id\" BETWEEN @p0 AND @p1 AND \"t1\".\"label\" LIKE @p2 OR \"t1\".\"department_key\" IS NULL AND \"t0\".\"department_id\" = \"t1\".\"department_key\" OR \"t0\".\"Id\" = @p3");
        await Assert.That(query.Parameters.Count).IsEqualTo(4);
        await Assert.That(query.Parameters[0].Value).IsEqualTo(1);
        await Assert.That(query.Parameters[1].Value).IsEqualTo(5);
        await Assert.That(query.Parameters[2].Value).IsEqualTo("Eng%");
        await Assert.That(query.Parameters[3].Value).IsEqualTo(9);
    }

    /// <summary>Checks naming a join leaves its projection intact and invalid shapes leave existing filters intact.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Compiler-generated shape accessors are statically referenced; the tree is only inspected.")]
    public async Task NamedJoinDoesNotChangeProjectionOrMutateOnFailure()
    {
        var factory = new SqlQueryBuilder(new SqliteDialect());
        var joined = factory.CreateSelect<UserRow>()
            .Select([user => user.Id])
            .Join<DepartmentRow>(JoinType.Left, (user, department) => user.DepartmentId == department.Id);
        var before = joined.Build();
        var named = joined.As((user, department) => new { Person = user, Division = department });
        await Assert.That(named.Build().Sql).IsEqualTo(before.Sql);

        named.Where(x => x.Person.Id, WhereOperator.Equal, 7);
        var filtered = named.Build();
        await Assert.That(() => joined.As((user, department) => new { Person = user })).Throws<ArgumentException>();
        await Assert.That(() => joined.As((user, department) => new { Person = user, Division = department, Extra = 1 })).Throws<ArgumentException>();
        await Assert.That(() => named.AndWhere(x => x.Division.Name.Length, WhereOperator.Equal, 2)).Throws<ArgumentException>();
        var after = named.Build();
        await Assert.That(after.Sql).IsEqualTo(filtered.Sql);
        await Assert.That(after.Parameters.Count).IsEqualTo(1);
        await Assert.That(after.Parameters[0].Value).IsEqualTo(7);
    }

    /// <summary>Checks joined column mappings, logical grouping, and cached parameter values.</summary>
    /// <param name="cached">Whether to cache SQL.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task JoinedFiltersResolveBothSidesAndCurrentValues(bool cached)
    {
        IQueryCache cache = cached ? new MemoryQueryCache() : new NoCacheQueryCache();
        var factory = new SqlQueryBuilder(new SqliteDialect(), cache);
        foreach (var minimum in new[] { 1, 2 })
        {
            var name = "Engineering";
            var query = factory.CreateSelect<UserRow>().Select([row => row.Id])
                .Select<DepartmentRow>(row => row.Name)
                .Join<DepartmentRow>(JoinType.Left, (user, department) => user.DepartmentId == department.Id)
                .Where(x => x.Right.Name == name && (minimum < x.Left.Id || x.Right.Name == null))
                .AndWhere(x => x.Left.DepartmentId == x.Right.Id)
                .OrWhere(x => x.Right.Id, WhereOperator.In, new[] { 10, 20 })
                .Build();
            await Assert.That(query.Sql).IsEqualTo(
                "SELECT \"t0\".\"Id\", \"t1\".\"label\" FROM \"Users\" AS \"t0\" LEFT JOIN \"Departments\" AS \"t1\" ON \"t0\".\"department_id\" = \"t1\".\"department_key\" WHERE (\"t1\".\"label\" = @p0 AND (\"t0\".\"Id\" > @p1 OR \"t1\".\"label\" IS NULL)) AND \"t0\".\"department_id\" = \"t1\".\"department_key\" OR \"t1\".\"department_key\" IN (@p2, @p3)");
            await Assert.That(query.Parameters.Count).IsEqualTo(4);
            await Assert.That(query.Parameters[0].Value).IsEqualTo(name);
            await Assert.That(query.Parameters[1].Value).IsEqualTo(minimum);
            await Assert.That(query.Parameters[2].Value).IsEqualTo(10);
            await Assert.That(query.Parameters[3].Value).IsEqualTo(20);
        }
    }

    /// <summary>Checks legacy selectors, chained join sources, and rejection without partial mutation.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task JoinedFiltersPreserveExistingSyntaxAndRejectUnsupportedExpressions()
    {
        var factory = new SqlQueryBuilder(new SqliteDialect());
        var joined = factory.CreateSelect<UserRow>().Select([row => row.Id])
            .Join<DepartmentRow>(JoinType.Left, (user, department) => user.DepartmentId == department.Id);
        await Assert.That(() => joined.Where(x => x.Left.Id + 1, WhereOperator.Equal, 2)).Throws<ArgumentException>();
        await Assert.That(joined.Build().Parameters.Count).IsEqualTo(0);
        var existing = joined
            .Where(user => user.Id, WhereOperator.GreaterThan, 0)
            .Where<DepartmentRow, string>(department => department.Name, WhereOperator.Equal, "Engineering")
            .Where(group => group.Where(user => user.Name, WhereOperator.Equal, "Ada"))
            .Build();
        await Assert.That(existing.Parameters.Count).IsEqualTo(3);
        var nextJoin = joined.Join<DepartmentRow, CompanyRow>(
            JoinType.Inner, (department, company) => department.CompanyId == company.Id)
            .Where(x => x.Left.CompanyId == x.Right.Id)
            .Build();
        await Assert.That(nextJoin.Sql.Contains("\"t1\".\"CompanyId\" = \"t2\".\"Id\"")).IsTrue();
    }

    /// <summary>Checks joined filters against actual SQLite outer-join results.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Compiler-generated shape accessors are statically referenced; the tree is only inspected.")]
    public async Task JoinedFiltersExecuteOuterJoinNullChecks()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE Users (Id INTEGER, department_id INTEGER);
            CREATE TABLE Departments (department_key INTEGER, label TEXT);
            INSERT INTO Users VALUES (1, 10), (2, 20), (3, 30);
            INSERT INTO Departments VALUES (10, 'Engineering'), (20, 'Sales');
            """;
        await command.ExecuteNonQueryAsync();
        var factory = new SqlQueryBuilder(new SqliteDialect());
        var query = factory.CreateSelect<UserRow>().Select([row => row.Id])
            .Join<DepartmentRow>(JoinType.Left, (user, department) => user.DepartmentId == department.Id)
            .As((user, department) => new { User = user, Department = department })
            .Where(x => x.Department.Name == "Engineering" || x.Department.Name == null)
            .AndWhere(x => x.User.Id, WhereOperator.GreaterThan, 0)
            .OrderBy(row => row.Id).Build();
        SetQuery(command, query);
        await using var reader = await command.ExecuteReaderAsync();
        var ids = new List<int>();
        while (await reader.ReadAsync())
        {
            ids.Add(reader.GetInt32(0));
        }

        await Assert.That(ids.SequenceEqual(new[] { 1, 3 })).IsTrue();
    }

    /// <summary>Checks dialect restrictions on limited membership subqueries, including typed and grouped predicates.</summary>
    /// <param name="cached">Whether to cache SQL.</param>
    /// <param name="negated">Whether to use NOT IN.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task LimitedMembershipSubqueriesRespectDialect(bool cached, bool negated)
    {
        foreach (var dialect in new ISqlDialect[] { new SqliteDialect(), new PostgreSqlDialect(), new MySqlDialect(), new MariaDbDialect() })
        {
            IQueryCache cache = cached ? new MemoryQueryCache() : new NoCacheQueryCache();
            var factory = new SqlQueryBuilder(dialect, cache);
            var named = factory.CreateSelect().Select("Id").From("Users");
            var typed = factory.CreateSelect<UserRow>().Select([row => row.Id]);
            Action<ISelectQueryBuilder> configure = sub => sub.Select("Id").From("Users").Limit(1);
            Action<ISelectQueryBuilder<UserRow>> typedConfigure = sub => sub.Select([row => row.Id]).Limit(1);
            if (dialect is MySqlDialect or MariaDbDialect)
            {
                await Assert.That(() => named.WhereInSubquery("Id", configure, negated)).Throws<NotSupportedException>();
                await Assert.That(() => typed.WhereInSubquery<UserRow>(row => row.Id, typedConfigure, negated: negated)).Throws<NotSupportedException>();
                await Assert.That(() => named.Where(group => group.WhereInSubquery("Id", configure, negated))).Throws<NotSupportedException>();
                await Assert.That(() => typed.Where(group => group.WhereInSubquery<UserRow>(row => row.Id, typedConfigure, negated: negated))).Throws<NotSupportedException>();
                await Assert.That(named.Build().Parameters.Count).IsEqualTo(0);
                await Assert.That(typed.Build().Sql).IsEqualTo(named.Build().Sql);
                var scalar = factory.CreateSelect().Select("Id").From("Users")
                    .WhereSubquery("Id", WhereOperator.Equal, configure).Build();
                await Assert.That(scalar.Sql.Contains("LIMIT @p0")).IsTrue();
                var derived = factory.CreateSelect().Select("Id").From("Users")
                    .WhereInSubquery("Id", sub => sub.Select("Id").FromSubquery(configure, "page"), negated).Build();
                await Assert.That(derived.Parameters[0].Value).IsEqualTo(1);
            }
            else
            {
                var namedQuery = named.WhereInSubquery("Id", configure, negated).Build();
                var typedQuery = typed.WhereInSubquery<UserRow>(row => row.Id, typedConfigure, negated: negated).Build();
                await Assert.That(typedQuery.Sql).IsEqualTo(namedQuery.Sql);
                await Assert.That(namedQuery.Sql.Contains(negated ? " NOT IN (" : " IN (")).IsTrue();
                await Assert.That(namedQuery.Parameters[0].Value).IsEqualTo(1);
            }
        }
    }

    /// <summary>Checks DISTINCT sorts must select their source expression on PostgreSQL and MySQL.</summary>
    /// <param name="cached">Whether to cache SQL.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DistinctOrderingRespectsDialect(bool cached)
    {
        foreach (var dialect in new ISqlDialect[] { new SqliteDialect(), new PostgreSqlDialect(), new MySqlDialect(), new MariaDbDialect() })
        {
            IQueryCache cache = cached ? new MemoryQueryCache() : new NoCacheQueryCache();
            var factory = new SqlQueryBuilder(dialect, cache);
            var named = factory.CreateSelect().Select("Id").From("Users", "u").Distinct().OrderBy("Name");
            var typed = factory.CreateSelect<UserRow>().Select([row => row.Id]).Distinct().OrderBy(row => row.Name);
            if (dialect is PostgreSqlDialect or MySqlDialect)
            {
                await Assert.That(() => named.Build()).Throws<InvalidOperationException>();
                await Assert.That(() => typed.Build()).Throws<InvalidOperationException>();
                named.Select("Name");
                typed.Select([row => row.Name]);
                await Assert.That(named.Build().Sql.Contains(" ORDER BY ")).IsTrue();
                await Assert.That(typed.Build().Sql.Contains(" ORDER BY ")).IsTrue();
                await Assert.That(() => factory.CreateSelect().Select(AggregateFunction.Count, "Id")
                    .From("Users").Distinct().OrderBy("Id").Build()).Throws<InvalidOperationException>();
            }
            else
            {
                await Assert.That(named.Build().Sql.Contains(" ORDER BY ")).IsTrue();
                await Assert.That(typed.Build().Sql.Contains(" ORDER BY ")).IsTrue();
            }

            var selected = factory.CreateSelect().SelectColumn("Id", "u").From("Users", "u").Distinct().OrderBy("Id").Build();
            await Assert.That(selected.Sql).IsEqualTo(
                $"SELECT DISTINCT {dialect.QuoteIdentifier("u")}.{dialect.QuoteIdentifier("Id")} FROM {dialect.QuoteIdentifier("Users")} AS {dialect.QuoteIdentifier("u")} ORDER BY {dialect.QuoteIdentifier("u")}.{dialect.QuoteIdentifier("Id")} ASC");
            var outputAlias = factory.CreateSelect().SelectJsonText("Name", "$.name", "Value")
                .From("Users", "u").Distinct().OrderBy("Value").Build();
            await Assert.That(outputAlias.Sql.EndsWith($"ORDER BY {dialect.QuoteIdentifier("Value")} ASC", StringComparison.Ordinal)).IsTrue();
        }
    }

    /// <summary>Checks wildcard rendering, literal star identifiers and DISTINCT ordering across dialects and caches.</summary>
    /// <param name="cached">Whether to cache SQL.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task WildcardSelectionsRespectDialectAndCaching(bool cached)
    {
        foreach (var dialect in new ISqlDialect[] { new SqliteDialect(), new PostgreSqlDialect(), new MySqlDialect(), new MariaDbDialect() })
        {
            IQueryCache cache = cached ? new MemoryQueryCache() : new NoCacheQueryCache();
            var factory = new SqlQueryBuilder(dialect, cache);
            var source = dialect.QuoteIdentifier("u");
            var table = dialect.QuoteIdentifier("Users");
            var name = dialect.QuoteIdentifier("Name");
            var star = dialect.QuoteIdentifier("*");
            var output = dialect.QuoteIdentifier("output");
            var wildcard = factory.CreateSelect().Select("*").From("Users", "u").Distinct().OrderBy("Name").Build();
            await Assert.That(wildcard.Sql).IsEqualTo($"SELECT DISTINCT * FROM {table} AS {source} ORDER BY {source}.{name} ASC");
            var qualified = factory.CreateSelect().SelectColumn("*", "u").From("Users", "u").Build();
            await Assert.That(qualified.Sql).IsEqualTo($"SELECT {source}.* FROM {table} AS {source}");
            var literal = factory.CreateSelect().SelectColumn("*", "u", "output").From("Users", "u").Build();
            await Assert.That(literal.Sql).IsEqualTo($"SELECT {source}.{star} AS {output} FROM {table} AS {source}");
        }
    }

    /// <summary>Checks selected aggregate aliases sort without source qualification and preserve cached SQL.</summary>
    /// <param name="cached">Whether to cache SQL.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task AggregateAliasesCanBeOrdered(bool cached)
    {
        foreach (var dialect in new ISqlDialect[] { new SqliteDialect(), new PostgreSqlDialect(), new MySqlDialect(), new MariaDbDialect() })
        {
            IQueryCache cache = cached ? new MemoryQueryCache() : new NoCacheQueryCache();
            var factory = new SqlQueryBuilder(dialect, cache);
            foreach (var minimum in new[] { 0, 1 })
            {
                var query = factory.CreateSelect().Select("department_id")
                    .Select(AggregateFunction.Count, alias: "Total")
                    .From("Users", "u").Where("Id", WhereOperator.GreaterThan, minimum)
                    .GroupBy("department_id").OrderByDescending("Total").Build();
                await Assert.That(query.Sql.EndsWith($"ORDER BY {dialect.QuoteIdentifier("Total")} DESC", StringComparison.Ordinal)).IsTrue();
                await Assert.That(query.Parameters[0].Value).IsEqualTo(minimum);
                await Assert.That(() => factory.CreateSelect().Select("department_id")
                    .Select(AggregateFunction.Count, alias: "Total").From("Users")
                    .GroupBy("department_id").OrderBy("Name").Build()).Throws<InvalidOperationException>();
                if (dialect is SqliteDialect)
                {
                    await using var connection = CreateAggregateDatabase();
                    await using var command = connection.CreateCommand();
                    SetQuery(command, query);
                    await using var reader = await command.ExecuteReaderAsync();
                    await Assert.That(reader.Read()).IsTrue();
                    await Assert.That(reader.GetInt32(0)).IsEqualTo(10);
                    await Assert.That(reader.GetInt32(1)).IsEqualTo(minimum == 0 ? 4 : 3);
                }
            }

            var typed = factory.CreateSelect<UserRow>().Select(AggregateFunction.Count, alias: "Id").OrderBy(row => row.Id);
            await Assert.That(() => typed.Build()).Throws<InvalidOperationException>();
        }
    }

    /// <summary>Checks pagination SQL, parameter order, and changing cached page values across dialects.</summary>
    /// <param name="cached">Whether to use SQL caching.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task PaginationPreservesSqlShapeAndCurrentValues(bool cached)
    {
        foreach (var dialect in new ISqlDialect[] { new SqliteDialect(), new PostgreSqlDialect(), new MySqlDialect(), new MariaDbDialect() })
        {
            IQueryCache cache = cached ? new MemoryQueryCache() : new NoCacheQueryCache();
            var factory = new SqlQueryBuilder(dialect, cache);
            var id = dialect.QuoteIdentifier("Id");
            var table = dialect.QuoteIdentifier("Users");
            foreach (var (limit, offset) in new[] { (10, 20), (5, 30), (0, 0) })
            {
                var query = factory.CreateSelect<UserRow>().Select([row => row.Id])
                    .Where(row => row.Id, WhereOperator.GreaterThan, 0)
                    .OrderBy(row => row.Id).Offset(offset).Limit(limit).Build();
                await Assert.That(query.Sql).IsEqualTo(
                    $"SELECT {id} FROM {table} WHERE {id} > @p0 ORDER BY {id} ASC LIMIT @p1 OFFSET @p2");
                await Assert.That(query.Parameters.Count).IsEqualTo(3);
                await Assert.That(query.Parameters[0].Value).IsEqualTo(0);
                await Assert.That(query.Parameters[1].Value).IsEqualTo(limit);
                await Assert.That(query.Parameters[2].Value).IsEqualTo(offset);
                await Assert.That(query.ToString(formatted: false, inlineParameters: true)).IsEqualTo(
                    $"SELECT {id} FROM {table} WHERE {id} > 0 ORDER BY {id} ASC LIMIT {limit} OFFSET {offset}");
                await Assert.That(query.ToString(formatted: true, inlineParameters: true)).IsEqualTo(
                    $"""
                    SELECT
                        {id}
                    FROM {table}
                    WHERE
                        {id} > 0
                    ORDER BY
                        {id} ASC
                    LIMIT
                        {limit}
                    OFFSET
                        {offset}
                    """.ReplaceLineEndings(Environment.NewLine));
            }

            var limitOnly = factory.CreateSelect().Select("Id").From("Users").Limit(5).Build();
            await Assert.That(limitOnly.Sql).IsEqualTo($"SELECT {id} FROM {table} LIMIT @p0");
            await Assert.That(limitOnly.Parameters.Count).IsEqualTo(1);
            await Assert.That(limitOnly.Parameters[0].Value).IsEqualTo(5);
            var unlimited = factory.CreateSelect().Select("Id").From("Users").Build();
            await Assert.That(unlimited.Sql).IsEqualTo($"SELECT {id} FROM {table}");
            await Assert.That(unlimited.Parameters.Count).IsEqualTo(0);
        }
    }

    /// <summary>Checks all SELECT builder variants return exactly the requested SQLite page.</summary>
    /// <param name="limit">The maximum row count.</param>
    /// <param name="offset">The number of rows to skip.</param>
    /// <param name="expected">The expected result identifiers.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(10, 20, "21,22,23,24,25,26,27,28,29,30")]
    [Arguments(0, 0, "")]
    [Arguments(10, 40, "")]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Compiler-generated projection accessors are statically referenced; the tree is only inspected.")]
    public async Task PaginationExecutesAcrossSelectBuilders(int limit, int offset, string expected)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE Users (Id INTEGER);
            WITH RECURSIVE ids(Id) AS (SELECT 1 UNION ALL SELECT Id + 1 FROM ids WHERE Id < 40)
            INSERT INTO Users SELECT Id FROM ids;
            """;
        command.ExecuteNonQuery();
        var queries = new IBuiltQuery[]
        {
            Queries.CreateSelect().Select("Id").From("Users").OrderBy("Id").Limit(limit).Offset(offset).Build(),
            Queries.CreateSelect<UserRow>().Select([row => row.Id]).OrderBy(row => row.Id).Limit(limit).Offset(offset).Build(),
            Queries.CreateSelect<UserRow>().Select(row => new { row.Id })
                .OrderBy(row => row.Id).Limit(limit).Offset(offset).Build(),
        };
        foreach (var query in queries)
        {
            SetQuery(command, query);
            await using var reader = await command.ExecuteReaderAsync();
            var ids = new List<int>();
            while (reader.Read())
            {
                ids.Add(reader.GetInt32(0));
            }

            await Assert.That(string.Join(",", ids)).IsEqualTo(expected);
        }
    }

    /// <summary>Checks nested pagination and cached parameters preserve rendering order.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task PaginationInSubqueriesPreservesParameterOrder()
    {
        foreach (var offset in new[] { 20, 30 })
        {
            var query = Queries.CreateSelect().Select("Id")
                .FromSubquery(sub => sub.Select("Id").From("Users").OrderBy("Id").Limit(10).Offset(offset), "page")
                .Where("Id", WhereOperator.GreaterThan, 25).OrderBy("Id").Limit(2).Build();
            await Assert.That(query.Sql).IsEqualTo(
                "SELECT \"page\".\"Id\" FROM (SELECT \"Id\" FROM \"Users\" ORDER BY \"Id\" ASC LIMIT @p0 OFFSET @p1) AS \"page\" WHERE \"page\".\"Id\" > @p2 ORDER BY \"page\".\"Id\" ASC LIMIT @p3");
            await Assert.That(query.Parameters.Count).IsEqualTo(4);
            await Assert.That(query.Parameters[0].Value).IsEqualTo(10);
            await Assert.That(query.Parameters[1].Value).IsEqualTo(offset);
            await Assert.That(query.Parameters[2].Value).IsEqualTo(25);
            await Assert.That(query.Parameters[3].Value).IsEqualTo(2);
        }
    }

    /// <summary>Checks repeated pagination is rejected without changing the original page.</summary>
    /// <param name="cached">Whether to use SQL caching.</param>
    /// <param name="count">The initial count, including zero.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, 0)]
    [Arguments(true, 0)]
    [Arguments(false, 5)]
    [Arguments(true, 5)]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Compiler-generated projection accessors are statically referenced; the tree is only inspected.")]
    public async Task PaginationRejectsRepeatedCounts(bool cached, int count)
    {
        IQueryCache cache = cached ? new MemoryQueryCache() : new NoCacheQueryCache();
        var factory = new SqlQueryBuilder(new SqliteDialect(), cache);
        var untyped = factory.CreateSelect().Select("Id").From("Users");
        var typed = factory.CreateSelect<UserRow>().Select([row => row.Id]);
        var projected = factory.CreateSelect<UserRow>().Select(row => new { row.Id });
        foreach (var builder in new (Action<int> Limit, Action<int> Offset, Func<IBuiltQuery> Build)[]
        {
            (value => untyped.Limit(value), value => untyped.Offset(value), () => untyped.Build()),
            (value => typed.Limit(value), value => typed.Offset(value), () => typed.Build()),
            (value => projected.Limit(value), value => projected.Offset(value), () => projected.Build()),
        })
        {
            builder.Limit(count);
            builder.Offset(count);
            await Assert.That(() => builder.Limit(count)).Throws<InvalidOperationException>()
                .WithMessage("LIMIT can only be specified once per query.");
            await Assert.That(() => builder.Limit(count + 1)).Throws<InvalidOperationException>()
                .WithMessage("LIMIT can only be specified once per query.");
            await Assert.That(() => builder.Offset(count)).Throws<InvalidOperationException>()
                .WithMessage("OFFSET can only be specified once per query.");
            await Assert.That(() => builder.Offset(count + 1)).Throws<InvalidOperationException>()
                .WithMessage("OFFSET can only be specified once per query.");
            var query = builder.Build();
            await Assert.That(query.Parameters[0].Value).IsEqualTo(count);
            await Assert.That(query.Parameters[1].Value).IsEqualTo(count);
            await Assert.That(builder.Build().Sql).IsEqualTo(query.Sql);
        }
    }

    /// <summary>Checks source and projected queries have independent pagination.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Compiler-generated projection accessors are statically referenced; the tree is only inspected.")]
    public async Task PaginationBeforeAndAfterProjectionIsIndependent()
    {
        var query = Queries.CreateSelect<UserRow>().Limit(10).Offset(5)
            .Select(row => new { row.Id }).Limit(2).Offset(1).Build();
        await Assert.That(string.Join(",", query.Parameters.Select(parameter => parameter.Value))).IsEqualTo("10,5,2,1");
    }

    /// <summary>Checks invalid pagination is rejected before rendering or using cached SQL.</summary>
    /// <param name="cached">Whether to use SQL caching.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Compiler-generated projection accessors are statically referenced; the tree is only inspected.")]
    public async Task PaginationRejectsNegativeCountsAndOffsetWithoutLimit(bool cached)
    {
        IQueryCache cache = cached ? new MemoryQueryCache() : new NoCacheQueryCache();
        var factory = new SqlQueryBuilder(new SqliteDialect(), cache);
        var untyped = factory.CreateSelect().Select("Id").From("Users");
        var typed = factory.CreateSelect<UserRow>().Select([row => row.Id]);
        var projected = factory.CreateSelect<UserRow>().Select(row => new { row.Id });
        await Assert.That(() => untyped.Limit(-1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => untyped.Offset(-1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => typed.Limit(-1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => typed.Offset(-1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => projected.Limit(-1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => projected.Offset(-1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => untyped.Offset(20).Build()).Throws<InvalidOperationException>().WithMessage("OFFSET requires LIMIT.");
        await Assert.That(() => typed.Offset(20).Build()).Throws<InvalidOperationException>().WithMessage("OFFSET requires LIMIT.");
        await Assert.That(() => projected.Offset(20).Build()).Throws<InvalidOperationException>().WithMessage("OFFSET requires LIMIT.");
        await Assert.That(() => factory.CreateSelect().Select("Id")
            .FromSubquery(sub => sub.Select("Id").From("Users").Offset(20), "page"))
            .Throws<InvalidOperationException>().WithMessage("OFFSET requires LIMIT.");
    }

    /// <summary>Checks correlated scalar projections cannot reference ungrouped outer columns.</summary>
    /// <param name="cached">Whether to use SQL caching.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task GroupedScalarSubqueriesRequireGroupedCorrelationColumns(bool cached)
    {
        foreach (var dialect in new ISqlDialect[] { new SqliteDialect(), new PostgreSqlDialect(), new MySqlDialect() })
        {
            IQueryCache cache = cached ? new MemoryQueryCache() : new NoCacheQueryCache();
            var factory = new SqlQueryBuilder(dialect, cache);
            var aggregate = factory.CreateSelect<UserRow>().Select(AggregateFunction.Count)
                .SelectSubquery<DepartmentRow>(
                    sub => sub.Select(AggregateFunction.Count),
                    "Departments",
                    (user, department) => user.DepartmentId == department.Id);
            await Assert.That(() => aggregate.Build()).Throws<InvalidOperationException>()
                .WithMessage("Every outer column referenced by a correlated scalar projection must appear in GROUP BY.");
            var grouped = factory.CreateSelect<UserRow>().Select([user => user.Id]).GroupBy(user => user.Id)
                .SelectSubquery<DepartmentRow>(
                    sub => sub.Select(AggregateFunction.Count),
                    "Departments",
                    (user, department) => department.Id == user.DepartmentId);
            await Assert.That(() => grouped.Build()).Throws<InvalidOperationException>();
        }
    }

    /// <summary>Checks grouped correlated projections and uncorrelated aggregate projections execute correctly.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GroupedScalarSubqueriesExecuteWhenCorrelationColumnsAreGrouped()
    {
        var query = Queries.CreateSelect<UserRow>().Select([user => user.DepartmentId])
            .Select(AggregateFunction.Count)
            .SelectSubquery<DepartmentRow>(
                sub => sub.Select(AggregateFunction.Count)
                    .Where(department => department.Name, WhereOperator.Equal, "Engineering"),
                "Departments",
                (user, department) => user.DepartmentId == department.Id)
            .GroupBy(user => user.DepartmentId).OrderBy(user => user.DepartmentId).Build();
        var uncorrelated = Queries.CreateSelect<UserRow>().Select(AggregateFunction.Count)
            .SelectSubquery<DepartmentRow>(sub => sub.Select(AggregateFunction.Count), "Departments").Build();
        await Assert.That(query.Sql).IsEqualTo(
            "SELECT \"t0\".\"department_id\", COUNT(*), (SELECT COUNT(*) FROM \"Departments\" AS \"t0e0\" WHERE \"t0\".\"department_id\" = \"t0e0\".\"department_key\" AND (\"t0e0\".\"label\" = @p0)) AS \"Departments\" FROM \"Users\" AS \"t0\" GROUP BY \"t0\".\"department_id\" ORDER BY \"t0\".\"department_id\" ASC");
        await Assert.That(query.Parameters.Count).IsEqualTo(1);
        await Assert.That(query.Parameters[0].Value).IsEqualTo("Engineering");
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        SetQuery(command, query);
        await using (var reader = await command.ExecuteReaderAsync())
        {
            var rows = new List<string>();
            while (reader.Read())
            {
                rows.Add($"{reader.GetInt32(0)}:{reader.GetInt32(1)}:{reader.GetInt32(2)}");
            }

            await Assert.That(string.Join(",", rows)).IsEqualTo("10:1:1,99:1:0");
        }

        SetQuery(command, uncorrelated);
        await using var totals = await command.ExecuteReaderAsync();
        await Assert.That(totals.Read()).IsTrue();
        await Assert.That(totals.GetInt32(0)).IsEqualTo(2);
        await Assert.That(totals.GetInt32(1)).IsEqualTo(2);
        await Assert.That(totals.Read()).IsFalse();
    }

    /// <summary>Checks database-null HAVING predicates against null and non-null groups.</summary>
    /// <param name="typed">Whether to use mapped selectors.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DatabaseNullHavingFiltersExecuteAgainstGroupedColumns(bool typed)
    {
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO Users VALUES (3, NULL, 'NullKey')";
        command.ExecuteNonQuery();
        foreach (var (op, keyword, expected) in new[]
        {
            (WhereOperator.Equal, "IS NULL", "null:1"),
            (WhereOperator.NotEqual, "IS NOT NULL", "10:1,99:1"),
        })
        {
            var query = typed
                ? Queries.CreateSelect<NullableUserRow>().Select([user => user.DepartmentId])
                    .Select(AggregateFunction.Count).GroupBy(user => user.DepartmentId)
                    .Having(user => user.DepartmentId, op, DBNull.Value)
                    .Having(AggregateFunction.Count, WhereOperator.GreaterThan, 0)
                    .OrderBy(user => user.DepartmentId).Build()
                : Queries.CreateSelect().Select("department_id").From("Users")
                    .Select(AggregateFunction.Count).GroupBy("department_id")
                    .Having("department_id", op, DBNull.Value)
                    .Having(AggregateFunction.Count, WhereOperator.GreaterThan, 0)
                    .OrderBy("department_id").Build();
            await Assert.That(query.Sql).IsEqualTo(
                $"SELECT \"department_id\", COUNT(*) FROM \"Users\" GROUP BY \"department_id\" HAVING \"department_id\" {keyword} AND COUNT(*) > @p0 ORDER BY \"department_id\" ASC");
            await Assert.That(query.Parameters.Count).IsEqualTo(1);
            await Assert.That(query.Parameters[0].Value).IsEqualTo(0);
            SetQuery(command, query);
            await using var reader = await command.ExecuteReaderAsync();
            var rows = new List<string>();
            while (reader.Read())
            {
                rows.Add($"{(reader.IsDBNull(0) ? "null" : reader.GetInt32(0).ToString())}:{reader.GetInt32(1)}");
            }

            await Assert.That(string.Join(",", rows)).IsEqualTo(expected);
        }
    }

    /// <summary>Gets or sets the CorrelatedColumnComparisonsSupportAllOperators value.</summary>
    /// <param name="op">The op value.</param>
    /// <param name="keyword">The keyword value.</param>
    /// <param name="expected">The expected value.</param>
    /// <returns>The operation result.</returns>
    [Test]
    [Arguments(WhereOperator.Equal, "=", "1")]
    [Arguments(WhereOperator.NotEqual, "<>", "1,2")]
    [Arguments(WhereOperator.GreaterThan, ">", "1")]
    [Arguments(WhereOperator.GreaterThanOrEqual, ">=", "1")]
    [Arguments(WhereOperator.LessThan, "<", "2")]
    [Arguments(WhereOperator.LessThanOrEqual, "<=", "1,2")]
    public async Task CorrelatedColumnComparisonsSupportAllOperators(WhereOperator op, string keyword, string expected)
    {
        var query = Queries.CreateSelect().Select("Id").From("Users", "u")
            .WhereExists(sub => sub.From("Departments", "d")
                .WhereColumns("department_key", op, "department_id", "d", "u"))
            .OrderBy("Id").Build();
        await Assert.That(query.Sql.Contains($"\"d\".\"department_key\" {keyword} \"u\".\"department_id\"")).IsTrue();
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        SetQuery(command, query);
        await using var reader = await command.ExecuteReaderAsync();
        var ids = new List<int>();
        while (reader.Read())
        {
            ids.Add(reader.GetInt32(0));
        }

        await Assert.That(string.Join(",", ids)).IsEqualTo(expected);
    }

    /// <summary>Gets or sets the GroupedExistsAlternativesPreserveOrSemantics value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task GroupedExistsAlternativesPreserveOrSemantics()
    {
        var named = Queries.CreateSelect().Select("Id").From("Users", "u")
            .Where(group => group.WhereNotExists(sub => sub.From("Departments", "d")
                    .WhereColumns("department_key", WhereOperator.Equal, "department_id", "d", "u"))
                .OrWhereExists(sub => sub.From("Companies").Where("Id", WhereOperator.Equal, 100)))
            .OrderBy("Id").Build();
        var typed = Queries.CreateSelect<UserRow>().Select([user => user.Id])
            .WhereNotExists<DepartmentRow>(sub => { }, (user, department) => user.DepartmentId == department.Id)
            .OrWhereNotExists<CompanyRow>(sub => sub.Where(company => company.Id, WhereOperator.Equal, 100))
            .Build();
        await Assert.That(named.Sql.Contains(" OR EXISTS (SELECT")).IsTrue();
        await Assert.That(typed.Sql.Contains(" OR NOT EXISTS (SELECT")).IsTrue();
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        foreach (var (query, expected) in new[] { (named, "1,2"), (typed, "2") })
        {
            SetQuery(command, query);
            await using var reader = await command.ExecuteReaderAsync();
            var ids = new List<int>();
            while (reader.Read())
            {
                ids.Add(reader.GetInt32(0));
            }

            await Assert.That(string.Join(",", ids)).IsEqualTo(expected);
        }
    }

    /// <summary>Gets or sets the JoinedFiltersSupportNestedGroupsAndMappedSources value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task JoinedFiltersSupportNestedGroupsAndMappedSources()
    {
        var query = Queries.CreateSelect<UserRow>().Select([user => user.Id])
            .Join<DepartmentRow>(JoinType.Left, (user, department) => user.DepartmentId == department.Id)
            .AndWhere<DepartmentRow, string>(department => department.Name, WhereOperator.Equal, "Engineering")
            .Where(group => group.Where(nested => nested.Where(user => user.Id, WhereOperator.GreaterThan, 0))
                .AndWhere<DepartmentRow, string>(department => department.Name, WhereOperator.Equal, "Engineering"))
            .Build();
        await Assert.That(query.Sql).IsEqualTo(
            "SELECT \"t0\".\"Id\" FROM \"Users\" AS \"t0\" LEFT JOIN \"Departments\" AS \"t1\" ON \"t0\".\"department_id\" = \"t1\".\"department_key\" WHERE \"t1\".\"label\" = @p0 AND ((\"t0\".\"Id\" > @p1) AND \"t1\".\"label\" = @p2)");
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        SetQuery(command, query);
        await Assert.That(Convert.ToInt32(command.ExecuteScalar())).IsEqualTo(1);
    }

    /// <summary>Gets or sets the NameBasedExistsAlternativesWorkInsideAndOutsideGroups value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task NameBasedExistsAlternativesWorkInsideAndOutsideGroups()
    {
        var query = Queries.CreateSelect().Select("Id").From("Users", "u")
            .WhereNotExists(sub => sub.From("Departments", "d")
                .WhereColumns("department_key", WhereOperator.Equal, "department_id", "d", "u"))
            .OrWhereExists(sub => sub.From("Companies").Where("Id", WhereOperator.Equal, 100))
            .Where(group => group.Where("Id", WhereOperator.Equal, 1)
                .OrWhereNotExists(sub => sub.From("Companies").Where("Id", WhereOperator.Equal, 999)))
            .OrderBy("Id").Build();
        await Assert.That(query.Sql.Contains(" OR EXISTS (SELECT")).IsTrue();
        await Assert.That(query.Sql.Contains(" OR NOT EXISTS (SELECT")).IsTrue();
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        SetQuery(command, query);
        await using var reader = await command.ExecuteReaderAsync();
        var ids = new List<int>();
        while (reader.Read())
        {
            ids.Add(reader.GetInt32(0));
        }

        await Assert.That(string.Join(",", ids)).IsEqualTo("1,2");
    }

    /// <summary>Gets or sets the GroupedQueriesRejectInvalidHavingAndExistsShapes value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task GroupedQueriesRejectInvalidHavingAndExistsShapes()
    {
        await Assert.That(() => Queries.CreateSelect<UserRow>().Select([user => user.Id])
            .WhereExists<DepartmentRow>(sub => sub.Having(AggregateFunction.Count, WhereOperator.GreaterThan, 0)))
            .Throws<InvalidOperationException>();
        await Assert.That(() => Queries.CreateSelect<UserRow>().Select(AggregateFunction.Count)
            .Having(user => user.Name, WhereOperator.Equal, "Ada").Build()).Throws<InvalidOperationException>();
        await Assert.That(() => Queries.CreateSelect<UserRow>().Select(AggregateFunction.Count)
            .OrderBy(user => user.Name).Build()).Throws<InvalidOperationException>();
    }

    /// <summary>Gets or sets the ScalarSubqueryComparisonOperatorsExecute value.</summary>
    /// <param name="op">The op value.</param>
    /// <param name="keyword">The keyword value.</param>
    /// <param name="expected">The expected value.</param>
    /// <returns>The operation result.</returns>
    [Test]
    [Arguments(WhereOperator.Equal, "=", "2")]
    [Arguments(WhereOperator.NotEqual, "<>", "1")]
    [Arguments(WhereOperator.GreaterThan, ">", "")]
    [Arguments(WhereOperator.GreaterThanOrEqual, ">=", "2")]
    [Arguments(WhereOperator.LessThan, "<", "1")]
    [Arguments(WhereOperator.LessThanOrEqual, "<=", "1,2")]
    public async Task ScalarSubqueryComparisonOperatorsExecute(WhereOperator op, string keyword, string expected)
    {
        var typed = Queries.CreateSelect<UserRow>().Select([user => user.Id])
            .WhereSubquery<UserRow>(user => user.Id, op, sub => sub.Select(AggregateFunction.Count)).OrderBy(user => user.Id).Build();
        var named = Queries.CreateSelect().Select("Id").From("Users")
            .WhereSubquery("Id", op, sub => sub.Select(AggregateFunction.Count).From("Users")).OrderBy("Id").Build();
        await Assert.That(typed.Sql).IsEqualTo(
            $"SELECT \"Id\" FROM \"Users\" WHERE \"Id\" {keyword} (SELECT COUNT(*) FROM \"Users\") ORDER BY \"Id\" ASC");
        await Assert.That(named.Sql).IsEqualTo(typed.Sql);
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        foreach (var query in new[] { typed, named })
        {
            SetQuery(command, query);
            await using var reader = await command.ExecuteReaderAsync();
            var ids = new List<int>();
            while (reader.Read())
            {
                ids.Add(reader.GetInt32(0));
            }

            await Assert.That(string.Join(",", ids)).IsEqualTo(expected);
        }
    }

    /// <summary>Gets or sets the SubqueryPredicatesComposeWithOrAndGroups value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task SubqueryPredicatesComposeWithOrAndGroups()
    {
        var typed = Queries.CreateSelect<UserRow>().Select([user => user.Id])
            .Where(user => user.Name, WhereOperator.Equal, "Grace")
            .WhereSubquery<DepartmentRow>(
                user => user.DepartmentId,
                WhereOperator.Equal,
                sub => sub.Select([department => department.Id]).Where(department => department.Name, WhereOperator.Equal, "Engineering"),
                (user, department) => user.DepartmentId == department.Id,
                or: true)
            .OrderBy(user => user.Id).Build();
        var named = Queries.CreateSelect().Select("Id").From("Users")
            .Where("Name", WhereOperator.Equal, "Grace")
            .WhereInSubquery(
                "department_id",
                sub => sub.Select("department_key").From("Departments")
                    .Where("label", WhereOperator.Equal, "Engineering"),
                or: true)
            .OrderBy("Id").Build();
        var grouped = Queries.CreateSelect().Select("Id").From("Users")
            .Where(group => group.Where("Name", WhereOperator.Equal, "Grace")
                .WhereInSubquery(
                    "department_id",
                    sub => sub.Select("department_key").From("Departments")
                        .Where("label", WhereOperator.Equal, "Engineering"),
                    or: true))
            .OrderBy("Id").Build();
        var notInGroup = Queries.CreateSelect<UserRow>().Select([user => user.Id])
            .Where(group => group.WhereInSubquery<UserRow>(
                user => user.Id,
                sub => sub.Select([user => user.Id]).Where(user => user.Name, WhereOperator.Equal, "Ada"),
                negated: true))
            .Build();

        await Assert.That(typed.Sql.Contains(" OR \"t0\".\"department_id\" = (SELECT")).IsTrue();
        await Assert.That(named.Sql.Contains(" OR \"department_id\" IN (SELECT")).IsTrue();
        await Assert.That(grouped.Sql.Contains(" OR \"department_id\" IN (SELECT")).IsTrue();
        await Assert.That(notInGroup.Sql.Contains(" NOT IN (SELECT")).IsTrue();
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        foreach (var (query, expected) in new[] { (typed, "1,2"), (named, "1,2"), (grouped, "1,2"), (notInGroup, "2") })
        {
            SetQuery(command, query);
            await using var reader = await command.ExecuteReaderAsync();
            var ids = new List<int>();
            while (reader.Read())
            {
                ids.Add(reader.GetInt32(0));
            }

            await Assert.That(string.Join(",", ids)).IsEqualTo(expected);
        }
    }

    /// <summary>Gets or sets the StringSubqueryJoinValidatesAliasesAndSupportsPreviousJoinSource value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task StringSubqueryJoinValidatesAliasesAndSupportsPreviousJoinSource()
    {
        var builder = Queries.CreateSelect().Select("Id");
        await Assert.That(() => builder.JoinSubquery(JoinType.Cross, sub => sub.Select("Id").From("Companies"), "c"))
            .Throws<InvalidOperationException>();
        builder.From("Users", "u")
            .JoinSubquery(
                JoinType.Inner,
                sub => sub.Select("department_key", "CompanyId").From("Departments"),
                "d",
                "department_id",
                "department_key");
        var snapshot = builder.Build().Sql;
        await Assert.That(() => builder.JoinSubquery(
            JoinType.Inner,
            sub => sub.Select("Id").From("Companies"),
            "c",
            "CompanyId",
            "Id",
            "missing")).Throws<ArgumentException>();
        await Assert.That(builder.Build().Sql).IsEqualTo(snapshot);
        var query = builder.JoinSubquery(
            JoinType.Inner,
            sub => sub.Select("Id", "Name").From("Companies"),
            "c",
            "CompanyId",
            "Id",
            "d").SelectColumn("Name", "c").Build();
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        SetQuery(command, query);
        await using var reader = await command.ExecuteReaderAsync();
        await Assert.That(reader.Read()).IsTrue();
        await Assert.That(reader.GetInt32(0)).IsEqualTo(1);
        await Assert.That(reader.GetString(1)).IsEqualTo("Example");
        await Assert.That(reader.Read()).IsFalse();
    }

    /// <summary>Gets or sets the TypedSubqueriesComposeAndExecuteWithParametersInSqlOrder value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task TypedSubqueriesComposeAndExecuteWithParametersInSqlOrder()
    {
        var query = Queries.CreateSelect<UserRow>()
            .FromSubquery<UserRow>(source => source.Select(user => user.Id, user => user.Name, user => user.DepartmentId)
                .Where(user => user.Id, WhereOperator.GreaterThan, 0))
            .Select([user => user.Name])
            .Select<DepartmentRow>(department => department.Name)
            .SelectSubquery<CompanyRow>(
                sub => sub.Select(AggregateFunction.Count)
                    .Where(company => company.Id, WhereOperator.Equal, 100),
                "CompanyCount")
            .JoinSubquery<DepartmentRow, DepartmentRow>(
                JoinType.Inner,
                sub => sub.Select(department => department.Id, department => department.Name)
                    .Where(department => department.Name, WhereOperator.Equal, "Engineering"),
                (user, department) => user.DepartmentId == department.Id)
            .WhereInSubquery<UserRow>(
                user => user.Id,
                sub => sub.Select([user => user.Id]).Where(user => user.Name, WhereOperator.Equal, "Ada"))
            .WhereSubquery<UserRow>(
                user => user.Id,
                WhereOperator.LessThan,
                sub => sub.Select(AggregateFunction.Count).Where(user => user.Id, WhereOperator.GreaterThan, 0))
            .Build();

        await Assert.That(query.Sql).IsEqualTo(
            "SELECT \"t0\".\"Name\", \"t1\".\"label\", (SELECT COUNT(*) FROM \"Companies\" WHERE \"Id\" = @p0) AS \"CompanyCount\" FROM (SELECT \"Id\", \"Name\", \"department_id\" FROM \"Users\" WHERE \"Id\" > @p1) AS \"t0\" INNER JOIN (SELECT \"department_key\", \"label\" FROM \"Departments\" WHERE \"label\" = @p2) AS \"t1\" ON \"t0\".\"department_id\" = \"t1\".\"department_key\" WHERE \"t0\".\"Id\" IN (SELECT \"Id\" FROM \"Users\" WHERE \"Name\" = @p3) AND \"t0\".\"Id\" < (SELECT COUNT(*) FROM \"Users\" WHERE \"Id\" > @p4)");
        await Assert.That(string.Join(",", query.Parameters.Select(parameter => parameter.Value)))
            .IsEqualTo("100,0,Engineering,Ada,0");
        await Assert.That(query.ToString(formatted: false, inlineParameters: true)!.Contains("\"label\" = 'Engineering'")).IsTrue();
        await Assert.That(query.ToString(formatted: false, inlineParameters: true)!.Contains("\"Name\" = 'Ada'")).IsTrue();
        await Assert.That(query.ToString(formatted: false, inlineParameters: true)!.Contains("@p")).IsFalse();
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        SetQuery(command, query);
        await using var reader = await command.ExecuteReaderAsync();
        await Assert.That(reader.Read()).IsTrue();
        await Assert.That(reader.GetString(0)).IsEqualTo("Ada");
        await Assert.That(reader.GetString(1)).IsEqualTo("Engineering");
        await Assert.That(reader.GetInt32(2)).IsEqualTo(1);
        await Assert.That(reader.Read()).IsFalse();
    }

    /// <summary>Gets or sets the NestedCorrelatedScalarSubqueriesKeepAliasesAndParametersScoped value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task NestedCorrelatedScalarSubqueriesKeepAliasesAndParametersScoped()
    {
        var query = Queries.CreateSelect<UserRow>().Select([user => user.Id])
            .SelectSubquery<DepartmentRow>(
                departments => departments
                    .SelectSubquery<CompanyRow>(
                        companies => companies
                                .Select([company => company.Name])
                                .Where(company => company.Name, WhereOperator.Equal, "Example"),
                        "CompanyName",
                        (department, company) => department.CompanyId == company.Id)
                    .Where(department => department.Name, WhereOperator.Equal, "Engineering"),
                "Company",
                (user, department) => user.DepartmentId == department.Id)
            .Where(user => user.Id, WhereOperator.GreaterThan, 0)
            .OrderBy(user => user.Id).Build();

        await Assert.That(query.Sql).IsEqualTo(
            "SELECT \"t0\".\"Id\", (SELECT (SELECT \"t0e0e0\".\"Name\" FROM \"Companies\" AS \"t0e0e0\" WHERE \"t0e0\".\"CompanyId\" = \"t0e0e0\".\"Id\" AND (\"t0e0e0\".\"Name\" = @p0)) AS \"CompanyName\" FROM \"Departments\" AS \"t0e0\" WHERE \"t0\".\"department_id\" = \"t0e0\".\"department_key\" AND (\"t0e0\".\"label\" = @p1)) AS \"Company\" FROM \"Users\" AS \"t0\" WHERE \"t0\".\"Id\" > @p2 ORDER BY \"t0\".\"Id\" ASC");
        await Assert.That(string.Join(",", query.Parameters.Select(parameter => parameter.Value)))
            .IsEqualTo("Example,Engineering,0");
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        SetQuery(command, query);
        await using var reader = await command.ExecuteReaderAsync();
        await Assert.That(reader.Read()).IsTrue();
        await Assert.That(reader.GetInt32(0)).IsEqualTo(1);
        await Assert.That(reader.GetString(1)).IsEqualTo("Example");
        await Assert.That(reader.Read()).IsTrue();
        await Assert.That(reader.GetInt32(0)).IsEqualTo(2);
        await Assert.That(reader.IsDBNull(1)).IsTrue();
        await Assert.That(reader.Read()).IsFalse();
    }

    /// <summary>Gets or sets the TypedAndNameBasedSubqueriesCanBeNestedRepeatedly value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task TypedAndNameBasedSubqueriesCanBeNestedRepeatedly()
    {
        Action<ISelectQueryBuilder<UserRow>> typed = sub => sub.Select([user => user.Id])
            .Where(user => user.Id, WhereOperator.Equal, 1);
        Action<ISelectQueryBuilder<UserRow>> correlated = typed;
        Action<ISelectQueryBuilder> named = sub => sub.Select("Id").From("Users")
            .Where("Id", WhereOperator.Equal, 1);
        for (var depth = 0; depth < 8; depth++)
        {
            var innerTyped = typed;
            var innerCorrelated = correlated;
            var innerNamed = named;
            typed = sub => sub.Select([user => user.Id])
                .Where(user => user.Id, WhereOperator.GreaterThan, 0)
                .WhereInSubquery<UserRow>(user => user.Id, innerTyped);
            correlated = sub => sub.Select([user => user.Id])
                .Where(user => user.Id, WhereOperator.GreaterThan, 0)
                .WhereInSubquery<UserRow>(user => user.Id, innerCorrelated, (outer, inner) => outer.Id == inner.Id);
            named = sub => sub.Select("Id").From("Users")
                .Where("Id", WhereOperator.GreaterThan, 0)
                .WhereInSubquery("Id", innerNamed);
        }

        var typedQuery = Queries.CreateSelect<UserRow>().Select([user => user.Id])
            .WhereInSubquery<UserRow>(user => user.Id, typed).Build();
        var namedQuery = Queries.CreateSelect().Select("Id").From("Users")
            .WhereInSubquery("Id", named).Build();
        var correlatedQuery = Queries.CreateSelect<UserRow>().Select([user => user.Id])
            .WhereInSubquery<UserRow>(user => user.Id, correlated, (outer, inner) => outer.Id == inner.Id).Build();
        await Assert.That(typedQuery.Sql).IsEqualTo(namedQuery.Sql);
        await Assert.That(correlatedQuery.Sql.Contains("\"t0e0e0e0e0e0e0e0e0e0\".\"Id\"")).IsTrue();
        await Assert.That(typedQuery.Parameters.Count).IsEqualTo(9);
        await Assert.That(string.Join(",", typedQuery.Parameters.Select(parameter => parameter.Value)))
            .IsEqualTo("0,0,0,0,0,0,0,0,1");
        await Assert.That(string.Join(",", correlatedQuery.Parameters.Select(parameter => parameter.Value)))
            .IsEqualTo("0,0,0,0,0,0,0,0,1");
        await using var connection = CreateJoinDatabase();
        foreach (var query in new[] { typedQuery, namedQuery, correlatedQuery })
        {
            await using var command = connection.CreateCommand();
            SetQuery(command, query);
            await using var reader = await command.ExecuteReaderAsync();
            await Assert.That(reader.Read()).IsTrue();
            await Assert.That(reader.GetInt32(0)).IsEqualTo(1);
            await Assert.That(reader.Read()).IsFalse();
        }
    }

    /// <summary>Gets or sets the NameBasedSubqueriesSupportDerivedTablesAndNotIn value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task NameBasedSubqueriesSupportDerivedTablesAndNotIn()
    {
        var query = Queries.CreateSelect()
            .Select("Name")
            .SelectColumn("label", "d")
            .FromSubquery(
                sub => sub.Select("Id", "Name", "department_id").From("Users")
                    .Where("Id", WhereOperator.GreaterThan, 0),
                "u")
            .JoinSubquery(
                JoinType.Inner,
                sub => sub.Select("department_key", "label").From("Departments"),
                "d",
                "department_id",
                "department_key")
            .WhereInSubquery(
                "Id",
                sub => sub.Select("Id").From("Users")
                    .Where("Name", WhereOperator.Equal, "Grace"),
                negated: true)
            .Build();

        await Assert.That(query.Sql).IsEqualTo(
            "SELECT \"u\".\"Name\", \"d\".\"label\" FROM (SELECT \"Id\", \"Name\", \"department_id\" FROM \"Users\" WHERE \"Id\" > @p0) AS \"u\" INNER JOIN (SELECT \"department_key\", \"label\" FROM \"Departments\") AS \"d\" ON \"u\".\"department_id\" = \"d\".\"department_key\" WHERE \"u\".\"Id\" NOT IN (SELECT \"Id\" FROM \"Users\" WHERE \"Name\" = @p1)");
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        SetQuery(command, query);
        await using var reader = await command.ExecuteReaderAsync();
        await Assert.That(reader.Read()).IsTrue();
        await Assert.That(reader.GetString(0)).IsEqualTo("Ada");
        await Assert.That(reader.GetString(1)).IsEqualTo("Engineering");
        await Assert.That(reader.Read()).IsFalse();
    }

    /// <summary>Gets or sets the NameBasedScalarSubqueriesAndGroupedConditionsExecute value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task NameBasedScalarSubqueriesAndGroupedConditionsExecute()
    {
        var query = Queries.CreateSelect().Select("Id")
            .SelectSubquery(
                sub => sub.Select(AggregateFunction.Count).From("Companies")
                    .Where("Id", WhereOperator.Equal, 100),
                "CompanyCount")
            .From("Users")
            .Where(group => group.Where("Name", WhereOperator.Equal, "Grace")
                .WhereSubquery(
                    "Id",
                    WhereOperator.LessThan,
                    sub => sub.Select(AggregateFunction.Count).From("Users"),
                    or: true))
            .OrderBy("Id").Build();
        await Assert.That(query.Sql).IsEqualTo(
            "SELECT \"Id\", (SELECT COUNT(*) FROM \"Companies\" WHERE \"Id\" = @p0) AS \"CompanyCount\" FROM \"Users\" WHERE (\"Name\" = @p1 OR \"Id\" < (SELECT COUNT(*) FROM \"Users\")) ORDER BY \"Id\" ASC");
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        SetQuery(command, query);
        await using var reader = await command.ExecuteReaderAsync();
        await Assert.That(reader.Read()).IsTrue();
        await Assert.That(reader.GetInt32(0)).IsEqualTo(1);
        await Assert.That(reader.GetInt32(1)).IsEqualTo(1);
        await Assert.That(reader.Read()).IsTrue();
        await Assert.That(reader.GetInt32(0)).IsEqualTo(2);
        await Assert.That(reader.Read()).IsFalse();
    }

    /// <summary>Gets or sets the SubqueriesValidateShapeAndDoNotMutateOnFailure value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task SubqueriesValidateShapeAndDoNotMutateOnFailure()
    {
        var builder = Queries.CreateSelect<UserRow>().Select([user => user.Id]);
        await Assert.That(() => builder.WhereInSubquery<UserRow>(
            user => user.Id,
            sub => sub.Select(user => user.Id, user => user.Name))).Throws<InvalidOperationException>();
        await Assert.That(() => builder.WhereSubquery<UserRow>(
            user => user.Id,
            WhereOperator.In,
            sub => sub.Select([user => user.Id]))).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => builder.SelectSubquery<UserRow>(sub => sub.Select(), "Bad"))
            .Throws<ArgumentException>();
        await Assert.That(() => builder.FromSubquery<UserRow>(sub => sub.Select(AggregateFunction.Count)))
            .Throws<InvalidOperationException>();
        await Assert.That(() => builder.JoinSubquery<DepartmentRow, DepartmentRow>(
            JoinType.Left,
            sub => sub.Select(department => department.Id, department => department.Id),
            (user, department) => user.DepartmentId == department.Id)).Throws<InvalidOperationException>();
        await Assert.That(builder.Build().Sql).IsEqualTo("SELECT \"Id\" FROM \"Users\"");
        var strings = Queries.CreateSelect().Select("Id").From("Users");
        await Assert.That(() => strings.WhereSubquery(
            "Id",
            WhereOperator.Between,
            sub => sub.Select("Id").From("Users"))).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => strings.JoinSubquery(JoinType.Cross, sub => sub.Select("Id").From("Users"), "u", "Id"))
            .Throws<ArgumentException>();
        await Assert.That(strings.Build().Sql).IsEqualTo("SELECT \"Id\" FROM \"Users\"");
    }

    /// <summary>Gets or sets the GroupedSubqueriesWorkInSelectAndWriteFilters value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task GroupedSubqueriesWorkInSelectAndWriteFilters()
    {
        var select = Queries.CreateSelect<UserRow>().Select([user => user.Id])
            .Where(group => group.Where(user => user.Name, WhereOperator.Equal, "Grace")
                .WhereInSubquery<DepartmentRow>(
                    user => user.DepartmentId,
                    sub => sub.Select([department => department.Id])
                        .Where(department => department.Name, WhereOperator.Equal, "Engineering"),
                    or: true))
            .OrderBy(user => user.Id).Build();
        await Assert.That(select.Sql).IsEqualTo(
            "SELECT \"Id\" FROM \"Users\" WHERE (\"Name\" = @p0 OR \"department_id\" IN (SELECT \"department_key\" FROM \"Departments\" WHERE \"label\" = @p1)) ORDER BY \"Id\" ASC");
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        SetQuery(command, select);
        await using (var reader = await command.ExecuteReaderAsync())
        {
            await Assert.That(reader.Read()).IsTrue();
            await Assert.That(reader.GetInt32(0)).IsEqualTo(1);
            await Assert.That(reader.Read()).IsTrue();
            await Assert.That(reader.GetInt32(0)).IsEqualTo(2);
            await Assert.That(reader.Read()).IsFalse();
        }

        var update = Queries.CreateUpdate<UserRow>().Set(user => user.Name, "Updated")
            .Where(group => group.WhereSubquery<DepartmentRow>(
                user => user.DepartmentId,
                WhereOperator.Equal,
                sub => sub.Select([department => department.Id]).Where(department => department.Name, WhereOperator.Equal, "Engineering")))
            .Build();
        SetQuery(command, update);
        await Assert.That(command.ExecuteNonQuery()).IsEqualTo(1);
    }

    /// <summary>Gets or sets the TypedScalarAndInSubqueriesCanCorrelateWithoutAliasCollisions value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task TypedScalarAndInSubqueriesCanCorrelateWithoutAliasCollisions()
    {
        var query = Queries.CreateSelect<UserRow>()
            .Select([user => user.Id])
            .SelectSubquery<DepartmentRow>(
                sub => sub.Select([department => department.Name]),
                "Department",
                (user, department) => user.DepartmentId == department.Id)
            .WhereInSubquery<DepartmentRow>(
                user => user.DepartmentId,
                sub => sub.Select([department => department.Id]).Where(department => department.Name, WhereOperator.Equal, "Engineering"),
                (user, department) => user.DepartmentId == department.Id)
            .Build();
        await Assert.That(query.Sql).IsEqualTo(
            "SELECT \"t0\".\"Id\", (SELECT \"t0e0\".\"label\" FROM \"Departments\" AS \"t0e0\" WHERE \"t0\".\"department_id\" = \"t0e0\".\"department_key\") AS \"Department\" FROM \"Users\" AS \"t0\" WHERE \"t0\".\"department_id\" IN (SELECT \"t0e0\".\"department_key\" FROM \"Departments\" AS \"t0e0\" WHERE \"t0\".\"department_id\" = \"t0e0\".\"department_key\" AND (\"t0e0\".\"label\" = @p0))");
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        SetQuery(command, query);
        await using var reader = await command.ExecuteReaderAsync();
        await Assert.That(reader.Read()).IsTrue();
        await Assert.That(reader.GetInt32(0)).IsEqualTo(1);
        await Assert.That(reader.GetString(1)).IsEqualTo("Engineering");
        await Assert.That(reader.Read()).IsFalse();
    }

    /// <summary>Gets or sets the MySqlSubqueriesRenderBackticksAndPreserveSnapshots value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task MySqlSubqueriesRenderBackticksAndPreserveSnapshots()
    {
        var queries = new SqlQueryBuilder(new MySqlDialect());
        ISelectQueryBuilder<UserRow>? inner = null;
        var outer = queries.CreateSelect<UserRow>().Select([user => user.Id])
            .WhereInSubquery<UserRow>(
                user => user.Id,
                sub =>
                {
                    inner = sub.Select([user => user.Id]).Where(user => user.Name, WhereOperator.Equal, "Ada");
                },
                negated: true,
                or: true);
        inner!.Where(user => user.Id, WhereOperator.Equal, 2);
        var query = outer.Build();
        await Assert.That(query.Sql).IsEqualTo(
            "SELECT `Id` FROM `Users` WHERE `Id` NOT IN (SELECT `Id` FROM `Users` WHERE `Name` = @p0)");
        await Assert.That(query.Parameters.Count).IsEqualTo(1);
        await Assert.That(query.Parameters[0].Value).IsEqualTo("Ada");
    }

    /// <summary>Gets or sets the StringDerivedJoinRejectsAliasCollisionsAndSourceChanges value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task StringDerivedJoinRejectsAliasCollisionsAndSourceChanges()
    {
        var builder = Queries.CreateSelect().Select("Id").From("Users", "u")
            .JoinSubquery(JoinType.Cross, sub => sub.Select("Id").From("Companies"), "c");
        var expected = builder.Build().Sql;
        await Assert.That(() => builder.JoinSubquery(JoinType.Cross, sub => sub.Select("Id").From("Companies"), "C"))
            .Throws<ArgumentException>();
        await Assert.That(() => builder.From("Companies")).Throws<InvalidOperationException>();
        await Assert.That(() => builder.FromSubquery(sub => sub.Select("Id").From("Companies"), "x"))
            .Throws<InvalidOperationException>();
        await Assert.That(builder.Build().Sql).IsEqualTo(expected);
    }

    /// <summary>Gets or sets the AnonymousProjectionSupportsSelectingFilteringAndOrderingAliases value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Select<TResult> preserves the public properties referenced by this compiler-generated projection.")]
    public async Task AnonymousProjectionSupportsSelectingFilteringAndOrderingAliases()
    {
        var projected = Queries.CreateSelect<UserRow>()
            .Where(user => user.Id, WhereOperator.GreaterThan, 0)
            .Select(user => new { Taha = user.Name, NextId = user.Id + 1 })
            .Where(x => x.NextId, WhereOperator.GreaterThan, 2)
            .OrderBy(x => x.NextId)
            .Select(x => x.Taha);
        var query = projected.Build();
        await Assert.That(query.Sql).IsEqualTo(
            "SELECT \"projection\".\"Taha\" FROM (SELECT \"Name\" AS \"Taha\", (\"Id\" + @p0) AS \"NextId\" FROM \"Users\" WHERE \"Id\" > @p1) AS \"projection\" WHERE \"projection\".\"NextId\" > @p2 ORDER BY \"projection\".\"NextId\" ASC");
        await Assert.That(query.ToString(formatted: true, inlineParameters: true)).IsEqualTo(
            """
            SELECT
                "projection"."Taha"
            FROM (
                SELECT
                    "Name" AS "Taha",
                    ("Id" + 1) AS "NextId"
                FROM "Users"
                WHERE
                    "Id" > 0
            ) AS "projection"
            WHERE
                "projection"."NextId" > 2
            ORDER BY
                "projection"."NextId" ASC
            """.ReplaceLineEndings(Environment.NewLine));
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        SetQuery(command, query);
        await Assert.That(command.ExecuteScalar()).IsEqualTo("Grace");
    }

    /// <summary>Gets or sets the SafeProjectionExpressionsExecuteWithCSharpResults value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Select<TResult> preserves the public properties referenced by this compiler-generated projection.")]
    public async Task SafeProjectionExpressionsExecuteWithCSharpResults()
    {
        var query = Queries.CreateSelect<SafeProjectionRow>()
            .Select(row => new
            {
                row.Id,
                Remainder = row.Id % 3,
                Negative = -(long)row.Id,
                Widened = (long)row.Id,
                Absolute = Math.Abs((long)row.Id),
                Name = row.Name ?? "unknown",
                Choice = row.Id > 0 ? row.Optional ?? 7 : 99,
            }).OrderBy(row => row.Id).Build();
        await Assert.That(string.Join(",", query.Parameters.Select(parameter => parameter.Value)))
            .IsEqualTo("3,unknown,0,7,99");

        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE ProjectionValues (Id INTEGER NOT NULL, Optional INTEGER, Name TEXT);
            INSERT INTO ProjectionValues VALUES (-2147483648, NULL, NULL), (-1, 5, 'negative'),
                (1, NULL, NULL), (2, 8, 'positive');
            """;
        command.ExecuteNonQuery();
        SetQuery(command, query);
        await using var reader = await command.ExecuteReaderAsync();
        var inputs = new[]
        {
            new SafeProjectionRow { Id = int.MinValue },
            new SafeProjectionRow { Id = -1, Optional = 5, Name = "negative" },
            new SafeProjectionRow { Id = 1 },
            new SafeProjectionRow { Id = 2, Optional = 8, Name = "positive" },
        };
        foreach (var row in inputs)
        {
            await Assert.That(reader.Read()).IsTrue();
            await Assert.That(reader.GetInt32(0)).IsEqualTo(row.Id);
            await Assert.That(reader.GetInt32(1)).IsEqualTo(row.Id % 3);
            await Assert.That(reader.GetInt64(2)).IsEqualTo(-(long)row.Id);
            await Assert.That(reader.GetInt64(3)).IsEqualTo((long)row.Id);
            await Assert.That(reader.GetInt64(4)).IsEqualTo(Math.Abs((long)row.Id));
            await Assert.That(reader.GetString(5)).IsEqualTo(row.Name ?? "unknown");
            await Assert.That(reader.GetInt32(6)).IsEqualTo(row.Id > 0 ? row.Optional ?? 7 : 99);
        }

        await Assert.That(reader.Read()).IsFalse();
        await reader.DisposeAsync();

        var aliased = Queries.CreateSelect<SafeProjectionRow>()
            .Select(row => row.Id % 3, "Remainder")
            .Where(row => row.Id, WhereOperator.Equal, int.MinValue).Build();
        SetQuery(command, aliased);
        await Assert.That(Convert.ToInt32(command.ExecuteScalar())).IsEqualTo(int.MinValue % 3);
    }

    /// <summary>Gets or sets the SafeProjectionBoundariesAndConditionalComparisonsMatchCSharp value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Select<TResult> preserves the public properties referenced by this compiler-generated projection.")]
    public async Task SafeProjectionBoundariesAndConditionalComparisonsMatchCSharp()
    {
        var query = Queries.CreateSelect<BoundaryProjectionRow>()
            .OrderBy(row => row.Value)
            .Select(row => new
            {
                Remainder = row.Value % 7L,
                NegativeRemainder = -(row.Value % 7L),
                AbsoluteRemainder = Math.Abs(row.Value % 7L),
                NegativeSmall = checked(-row.Small),
                NegativeUnsigned = checked(-row.Unsigned),
                Equal = row.Value == 0L ? 1 : 0,
                NotEqual = row.Value != 0L ? 1 : 0,
                Greater = row.Value > 0L ? 1 : 0,
                GreaterOrEqual = row.Value >= 0L ? 1 : 0,
                Less = row.Value < 0L ? 1 : 0,
                LessOrEqual = row.Value <= 0L ? 1 : 0,
            }).Build();
        var inputs = new[] { long.MinValue, -1L, 0L, 1L, long.MaxValue };
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "CREATE TABLE BoundaryProjectionRow (Value INTEGER, Small INTEGER, Unsigned INTEGER)";
        command.ExecuteNonQuery();
        command.CommandText = "INSERT INTO BoundaryProjectionRow VALUES (@value, @small, @unsigned)";
        var value = command.Parameters.Add("@value", SqliteType.Integer);
        command.Parameters.AddWithValue("@small", short.MinValue);
        command.Parameters.AddWithValue("@unsigned", ushort.MaxValue);
        foreach (var input in inputs)
        {
            value.Value = input;
            command.ExecuteNonQuery();
        }

        SetQuery(command, query);
        await using var reader = await command.ExecuteReaderAsync();
        foreach (var input in inputs)
        {
            await Assert.That(reader.Read()).IsTrue();
            await Assert.That(reader.GetInt64(0)).IsEqualTo(input % 7L);
            await Assert.That(reader.GetInt64(1)).IsEqualTo(-(input % 7L));
            await Assert.That(reader.GetInt64(2)).IsEqualTo(Math.Abs(input % 7L));
            await Assert.That(reader.GetInt32(3)).IsEqualTo(checked(-short.MinValue));
            await Assert.That(reader.GetInt32(4)).IsEqualTo(checked(-ushort.MaxValue));
            await Assert.That(reader.GetInt32(5)).IsEqualTo(input == 0L ? 1 : 0);
            await Assert.That(reader.GetInt32(6)).IsEqualTo(input != 0L ? 1 : 0);
            await Assert.That(reader.GetInt32(7)).IsEqualTo(input > 0L ? 1 : 0);
            await Assert.That(reader.GetInt32(8)).IsEqualTo(input >= 0L ? 1 : 0);
            await Assert.That(reader.GetInt32(9)).IsEqualTo(input < 0L ? 1 : 0);
            await Assert.That(reader.GetInt32(10)).IsEqualTo(input <= 0L ? 1 : 0);
        }

        await Assert.That(reader.Read()).IsFalse();
    }

    /// <summary>Gets or sets the SafeProjectionExpressionsRenderForSupportedDialectsAndRespectGrouping value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Select<TResult> preserves the public properties referenced by these compiler-generated projections.")]
    public async Task SafeProjectionExpressionsRenderForSupportedDialectsAndRespectGrouping()
    {
        foreach (var dialect in new ISqlDialect[] { new SqliteDialect(), new PostgreSqlDialect(), new MySqlDialect() })
        {
            var factory = new SqlQueryBuilder(dialect);
            var query = factory.CreateSelect<SafeProjectionRow>().GroupBy(row => row.Id)
                .Select(row => new { Neg = -(long)row.Id, Abs = Math.Abs(row.Id % 3), Choice = row.Id > 0 ? 1 : 2 })
                .Build();
            var castType = dialect is MySqlDialect ? "SIGNED" : dialect.GetColumnType(ColumnType.BigInt);
            await Assert.That(query.Sql.Contains($" AS {castType})")).IsTrue();
            await Assert.That(query.Sql.Contains("ABS(")).IsTrue();
            await Assert.That(query.Sql.Contains("CASE WHEN")).IsTrue();
            await Assert.That(string.Join(",", query.Parameters.Select(parameter => parameter.Value))).IsEqualTo("3,0,1,2");
            await Assert.That(() => factory.CreateSelect<SafeProjectionRow>().GroupBy(row => row.Id)
                .Select(row => new { Name = row.Name ?? "unknown" })).Throws<InvalidOperationException>();
            await Assert.That(() => factory.CreateSelect<SafeProjectionRow>().GroupBy(row => row.Id)
                .Select(row => new { Value = row.Id > 0 ? row.Optional ?? 7 : 99 })).Throws<InvalidOperationException>();
            await Assert.That(() => factory.CreateSelect<SafeProjectionRow>().GroupBy(row => row.Optional)
                .Select(row => new { Value = -(long)row.Id })).Throws<InvalidOperationException>();
            await Assert.That(() => factory.CreateSelect<SafeProjectionRow>().GroupBy(row => row.Optional)
                .Select(row => new { Value = (long)row.Id })).Throws<InvalidOperationException>();
            await Assert.That(() => factory.CreateSelect<SafeProjectionRow>().GroupBy(row => row.Optional)
                .Select(row => new { Value = Math.Abs(row.Id % 3) })).Throws<InvalidOperationException>();
        }
    }

    /// <summary>Gets or sets the UnsafeProjectionExpressionsAreRejectedWithoutMutatingTheBuilder value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Select<TResult> preserves the public properties referenced by these compiler-generated projections.")]
    public async Task UnsafeProjectionExpressionsAreRejectedWithoutMutatingTheBuilder()
    {
        var source = Queries.CreateSelect<SafeProjectionRow>();
        await Assert.That(() => source.Select(row => new { Value = row.Id % row.Id })).Throws<ArgumentException>();
        await Assert.That(() => source.Select(row => new { Value = row.Id % -1 })).Throws<ArgumentException>();
        await Assert.That(() => source.Select(row => new { Value = row.Id % 0 })).Throws<ArgumentException>();
        await Assert.That(() => source.Select(row => new { Value = -row.Id })).Throws<ArgumentException>();
        await Assert.That(() => source.Select(row => new { Value = Math.Abs(row.Id) })).Throws<ArgumentException>();
        await Assert.That(() => source.Select(row => new { Value = (short)row.Id })).Throws<ArgumentException>();
        await Assert.That(() => source.Select(row => new { Value = row.Name == "x" ? 1 : 2 })).Throws<ArgumentException>();
        await Assert.That(() => source.Select(row => new { Value = row.Name != "x" ? 1 : 2 })).Throws<ArgumentException>();
        await Assert.That(() => source.Select(row => new { Value = row.Name == null ? 1 : 2 })).Throws<ArgumentException>();

        Expression<Func<SafeProjectionRow, string?>> name = row => row.Name;
        foreach (var value in new[] { Expression.Constant("x"), Expression.Constant(null, typeof(string)) })
        {
            foreach (var comparison in new[] { Expression.ReferenceEqual(name.Body, value), Expression.ReferenceNotEqual(name.Body, value) })
            {
                var selector = Expression.Lambda<Func<SafeProjectionRow, int>>(
                    Expression.Condition(comparison, Expression.Constant(1), Expression.Constant(2)), name.Parameters);
                await Assert.That(() => source.Select(selector, "Value")).Throws<ArgumentException>();
            }
        }

        await Assert.That(source.Select([row => row.Id]).Build().Sql).IsEqualTo("SELECT \"Id\" FROM \"ProjectionValues\"");
    }

    /// <summary>Gets or sets the DtoProjectionValidatesAssignedMembersAndKeepsSourceSnapshot value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Select<TResult> preserves the DTO public properties, including the accessors used by Expression.Bind.")]
    public async Task DtoProjectionValidatesAssignedMembersAndKeepsSourceSnapshot()
    {
        var source = Queries.CreateSelect<UserRow>().Where(user => user.Id, WhereOperator.Equal, 1);
        var projected = source.Select(user => new ProjectionRow { Name = user.Name, NextId = user.Id + 1 });
        source.Where(user => user.Id, WhereOperator.Equal, 2);
        await Assert.That(() => projected.Where(row => row.Unselected, WhereOperator.Equal, 0))
            .Throws<ArgumentException>();
        await Assert.That(() => projected.Select(row => row.Name!.Length)).Throws<ArgumentException>();
        var query = projected.OrderBy(row => row.NextId).Build();
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        SetQuery(command, query);
        await using var reader = await command.ExecuteReaderAsync();
        await Assert.That(reader.Read()).IsTrue();
        await Assert.That(reader.GetString(0)).IsEqualTo("Ada");
        await Assert.That(reader.GetInt32(1)).IsEqualTo(2);
        await Assert.That(reader.Read()).IsFalse();
    }

    /// <summary>Gets or sets the InvalidTypedProjectionDoesNotMutateSource value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Select<TResult> preserves the public properties referenced by this compiler-generated projection.")]
    public async Task InvalidTypedProjectionDoesNotMutateSource()
    {
        var source = Queries.CreateSelect<UserRow>().GroupBy(user => user.Name);
        await Assert.That(() => source.Select(user => new { NextId = user.Id + 1 }))
            .Throws<InvalidOperationException>();
        await Assert.That(source.Select([user => user.Name]).Build().Sql)
            .IsEqualTo("SELECT \"Name\" FROM \"Users\" GROUP BY \"Name\"");
    }

    /// <summary>Gets or sets the ProjectedQueriesWorkWithPostgresAndRejectUnsupportedMembers value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Select<TResult> preserves the public properties referenced by these compiler-generated projections.")]
    public async Task ProjectedQueriesWorkWithPostgresAndRejectUnsupportedMembers()
    {
        var factory = new SqlQueryBuilder(new PostgreSqlDialect());
        var projected = factory.CreateSelect<UserRow>()
            .Select(user => new { Name = user.Name, NextId = user.Id + 1 })
            .Where(item => item.Name, WhereOperator.Equal, null)
            .OrderByDescending(item => item.NextId);
        var query = projected.Build();
        await Assert.That(query.Sql).IsEqualTo(
            "SELECT \"projection\".\"Name\", \"projection\".\"NextId\" FROM (SELECT \"Name\" AS \"Name\", (\"Id\" + @p0) AS \"NextId\" FROM \"Users\") AS \"projection\" WHERE \"projection\".\"Name\" IS NULL ORDER BY \"projection\".\"NextId\" DESC");
        await Assert.That(factory.CreateSelect<UserRow>().Select(user => new { Bad = user.Name!.Length }).Build().Sql)
            .Contains("AS utf16_value");
        await Assert.That(() => factory.CreateSelect<UserRow>().Select(user => new { }))
            .Throws<ArgumentException>();
        await Assert.That(projected.Build().Sql).IsEqualTo(query.Sql);
    }

    /// <summary>Gets or sets the ProjectedConditionsCombineAndOrAndPreserveSnapshots value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Select<TResult> preserves the public properties referenced by this compiler-generated projection.")]
    public async Task ProjectedConditionsCombineAndOrAndPreserveSnapshots()
    {
        var projected = Queries.CreateSelect<UserRow>()
            .Select(user => new { Name = user.Name, NextId = user.Id + 1 })
            .Where(item => item.NextId, WhereOperator.GreaterThan, 1)
            .AndWhere(item => item.Name, WhereOperator.Equal, "Ada")
            .OrWhere(item => item.Name, WhereOperator.Equal, "Grace");
        await Assert.That(() => projected.Select()).Throws<ArgumentException>();
        var snapshot = projected.Build();
        projected.Select(item => item.NextId);
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        SetQuery(command, snapshot);
        await using var reader = await command.ExecuteReaderAsync();
        var names = new List<string>();
        while (reader.Read())
        {
            names.Add(reader.GetString(0));
        }

        await Assert.That(string.Join(",", names)).IsEqualTo("Ada,Grace");
        await Assert.That(snapshot.Sql.Contains(" AND \"projection\".\"Name\" = @p2 OR \"projection\".\"Name\" = @p3")).IsTrue();
        await Assert.That(projected.Build().Sql.StartsWith("SELECT \"projection\".\"NextId\" FROM ")).IsTrue();
    }

    /// <summary>Gets or sets the TypedProjectionRejectsDuplicateAliasesAndEarlierSelections value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Select<TResult> preserves the public properties referenced by these compiler-generated projections.")]
    public async Task TypedProjectionRejectsDuplicateAliasesAndEarlierSelections()
    {
        var source = Queries.CreateSelect<UserRow>();
        await Assert.That(() => source.Select(user => new { Name = user.Name, name = user.Name }))
            .Throws<ArgumentException>();
        var selected = source.Select([user => user.Id]);
        await Assert.That(() => selected.Select(user => new { user.Name })).Throws<InvalidOperationException>();
        await Assert.That(selected.Build().Sql).IsEqualTo("SELECT \"Id\" FROM \"Users\"");
    }

    /// <summary>Gets or sets the ArithmeticSelectionParametersAndGroupingAreValidated value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task ArithmeticSelectionParametersAndGroupingAreValidated()
    {
        var query = Queries.CreateSelect<UserRow>()
            .Select(user => (user.Id + 1) * 2, alias: "Next\"Id")
            .Where(user => user.Id, WhereOperator.Equal, 1)
            .Build();
        await Assert.That(query.Sql).IsEqualTo(
            "SELECT ((\"Id\" + @p0) * @p1) AS \"Next\"\"Id\" FROM \"Users\" WHERE \"Id\" = @p2");
        await Assert.That(query.ToString(formatted: true, inlineParameters: true)).IsEqualTo(
            """
            SELECT
                (("Id" + 1) * 2) AS "Next""Id"
            FROM "Users"
            WHERE
                "Id" = 1
            """.ReplaceLineEndings(Environment.NewLine));
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        SetQuery(command, query);
        await Assert.That(Convert.ToInt32(command.ExecuteScalar())).IsEqualTo(4);
        await Assert.That(() => Queries.CreateSelect<UserRow>()
            .Select(user => user.Id + 1, alias: "Next").Select(AggregateFunction.Count).Build())
            .Throws<InvalidOperationException>();
        await Assert.That(Queries.CreateSelect<UserRow>()
            .Select(user => user.Id + 1, alias: "Next").Select(AggregateFunction.Count)
            .GroupBy(user => user.Id).Build().Sql.Contains("GROUP BY \"Id\"")).IsTrue();
        await Assert.That(Queries.CreateSelect<UserRow>()
            .Select(user => user.Name!.Length + 1, alias: "Length").Build().Sql)
            .Contains("unicode(substr(source, position, 1))");
        await Assert.That(() => Queries.CreateSelect<UserRow>()
            .Select(user => user.Id + 1, alias: string.Empty)).Throws<ArgumentException>();
    }

    /// <summary>Gets or sets the ArithmeticSelectionExecutesAllSupportedOperatorsAndRejectsUnsupportedExpressions value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task ArithmeticSelectionExecutesAllSupportedOperatorsAndRejectsUnsupportedExpressions()
    {
        var query = Queries.CreateSelect<UserRow>()
            .Select(user => ((user.Id - 1) / 2) + (user.Id * 3), alias: "Value")
            .Where(user => user.Id, WhereOperator.Equal, 2).Build();
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        SetQuery(command, query);
        await Assert.That(Convert.ToInt32(command.ExecuteScalar())).IsEqualTo(6);

        var offset = 1;
        var captured = Queries.CreateSelect<UserRow>()
            .Select(user => user.Id + offset, alias: "Value")
            .Where(user => user.Id, WhereOperator.Equal, 2).Build();
        offset = 5;
        var changed = Queries.CreateSelect<UserRow>()
            .Select(user => user.Id + offset, alias: "Value")
            .Where(user => user.Id, WhereOperator.Equal, 2).Build();
        SetQuery(command, captured);
        await Assert.That(Convert.ToInt32(command.ExecuteScalar())).IsEqualTo(3);
        SetQuery(command, changed);
        await Assert.That(Convert.ToInt32(command.ExecuteScalar())).IsEqualTo(7);
        await Assert.That(() => Queries.CreateSelect<UserRow>()
            .Select(user => user.Id % user.Id, alias: "Value")).Throws<ArgumentException>();
        var concatenated = Queries.CreateSelect<UserRow>()
            .Select(user => user.Name + "x", alias: "Value").Build();
        await Assert.That(concatenated.Sql).IsEqualTo(
            "SELECT (COALESCE(\"Name\", '') || COALESCE(@p0, '')) AS \"Value\" FROM \"Users\"");
        await Assert.That(concatenated.Parameters[0].Value).IsEqualTo("x");

        foreach (var dialect in new ISqlDialect[] { new SqliteDialect(), new PostgreSqlDialect(), new MySqlDialect(), new MariaDbDialect() })
        {
            var rendered = new SqlQueryBuilder(dialect)
                .CreateSelect<UserRow>()
                .Select(user => user.Id / 2, alias: "Half")
                .Build();
            if (dialect is MySqlDialect or MariaDbDialect)
            {
                await Assert.That(rendered.Sql).Contains(" DIV ");
            }
            else
            {
                await Assert.That(rendered.Sql).Contains(" / ");
            }
        }
    }

    /// <summary>Checks that projected and filtered string lengths match .NET UTF-16 units.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Select<TResult> preserves the public properties referenced by these compiler-generated projections.")]
    public async Task StringLengthUsesUtf16CodeUnitsAcrossExpressions()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE Users (Id INTEGER, Name TEXT, department_id INTEGER);
            INSERT INTO Users VALUES (1, 'A😀B', 10), (2, 'plain', 10);
            """;
        command.ExecuteNonQuery();
        var query = Queries.CreateSelect<UserRow>()
            .Where(user => user.Name.Length == 4)
            .OrderBy(user => user.Name.Length)
            .Select(user => new { user.Name, Length = user.Name.Length })
            .Build();
        var selectorQuery = Queries.CreateSelect<UserRow>()
            .Where(user => user.Name.Length, WhereOperator.Equal, 4)
            .OrderBy(user => user.Name.Length)
            .Select(user => new { user.Name, Length = user.Name.Length })
            .Build();
        await Assert.That(query.Sql).IsEqualTo(selectorQuery.Sql);
        SetQuery(command, query);
        await using var reader = await command.ExecuteReaderAsync();
        await Assert.That(reader.Read()).IsTrue();
        await Assert.That(reader.GetString(0)).IsEqualTo("A😀B");
        await Assert.That(reader.GetInt32(1)).IsEqualTo(4);
        await Assert.That(reader.Read()).IsFalse();

        foreach (var dialect in new ISqlDialect[] { new PostgreSqlDialect(), new MySqlDialect(), new MariaDbDialect() })
        {
            var rendered = new SqlQueryBuilder(dialect)
                .CreateSelect<UserRow>().Select(user => user.Name.Length, alias: "Length").Build().Sql;
            await Assert.That(rendered).Contains("utf16", StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>Checks null and Unicode whitespace predicates against their .NET semantics.</summary>
    /// <param name="cached">Whether to cache SQL.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task StringNullChecksMatchDotNetWhitespace(bool cached)
    {
        IQueryCache cache = cached ? new MemoryQueryCache() : new NoCacheQueryCache();
        var factory = new SqlQueryBuilder(new SqliteDialect(), cache);
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE Users (Id INTEGER, Name TEXT, department_id INTEGER);
            INSERT INTO Users VALUES
                (1, NULL, 10), (2, '', 10), (3, ' ', 10), (4, char(160), 10),
                (5, char(8195), 10), (6, char(133), 10), (7, 'x', 10), (8, ' x ', 10);
            """;
        await command.ExecuteNonQueryAsync();

        var emptyQuery = factory.CreateSelect<UserRow>()
            .Where(user => string.IsNullOrEmpty(user.Name))
            .Select([user => user.Id])
            .OrderBy(user => user.Id)
            .Build();
        SetQuery(command, emptyQuery);
        var emptyIds = new List<int>();
        await using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                emptyIds.Add(reader.GetInt32(0));
            }
        }

        await Assert.That(emptyIds.SequenceEqual([1, 2])).IsTrue();

        var whitespaceQuery = factory.CreateSelect<UserRow>()
            .Where(user => string.IsNullOrWhiteSpace(user.Name))
            .Select([user => user.Id])
            .OrderBy(user => user.Id)
            .Build();
        SetQuery(command, whitespaceQuery);
        var whitespaceIds = new List<int>();
        await using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                whitespaceIds.Add(reader.GetInt32(0));
            }
        }

        await Assert.That(whitespaceIds.SequenceEqual([1, 2, 3, 4, 5, 6])).IsTrue();
        await Assert.That(emptyQuery.Parameters.Count).IsEqualTo(0);
        await Assert.That(whitespaceQuery.Parameters.Count).IsEqualTo(0);
    }

    /// <summary>Checks ordinal string comparisons, null checks, and numeric min/max on all dialects.</summary>
    /// <param name="cached">Whether to cache SQL.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Select<TResult> preserves the public properties referenced by this compiler-generated projection.")]
    public async Task StringComparisonOverloadsMatchSupportedModes(bool cached)
    {
        IQueryCache cache = cached ? new MemoryQueryCache() : new NoCacheQueryCache();
        var factory = new SqlQueryBuilder(new SqliteDialect(), cache);
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE Users (Id INTEGER, Name TEXT, department_id INTEGER);
            INSERT INTO Users VALUES (1, 'Alpha', 10), (2, 'ALPHA', 10), (3, 'alphabet', 10), (4, 'beta', 10);
            """;
        await command.ExecuteNonQueryAsync();

        var cases = new (Expression<Func<UserRow, bool>> Predicate, int[] Expected, string ParameterValue, int ParameterCount)[]
        {
            (user => user.Name.Contains("ALPHA", StringComparison.Ordinal), [2], "ALPHA", 1),
            (user => user.Name.Contains("ALPHA", StringComparison.OrdinalIgnoreCase), [1, 2, 3], "ALPHA", 1),
            (user => user.Name.StartsWith("AL", StringComparison.Ordinal), [2], "AL", 2),
            (user => user.Name.StartsWith("AL", StringComparison.OrdinalIgnoreCase), [1, 2, 3], "AL", 2),
            (user => user.Name.EndsWith("A", StringComparison.Ordinal), [2], "A", 3),
            (user => user.Name.EndsWith("A", StringComparison.OrdinalIgnoreCase), [1, 2, 4], "A", 3),
        };
        foreach (var (predicate, expected, parameterValue, parameterCount) in cases)
        {
            var query = factory.CreateSelect<UserRow>()
                .Where(predicate)
                .Select([user => user.Id])
                .OrderBy(user => user.Id)
                .Build();
            await Assert.That(query.Parameters.Count).IsEqualTo(parameterCount);
            await Assert.That(query.Parameters.All(parameter => Equals(parameter.Value, parameterValue))).IsTrue();
            SetQuery(command, query);
            var actual = new List<int>();
            await using (var reader = await command.ExecuteReaderAsync())
            {
                while (await reader.ReadAsync())
                {
                    actual.Add(reader.GetInt32(0));
                }
            }

            await Assert.That(actual.SequenceEqual(expected)).IsTrue();
        }

        foreach (var dialect in new ISqlDialect[]
        {
            new SqliteDialect(), new PostgreSqlDialect(), new MySqlDialect(), new MariaDbDialect(),
        })
        {
            var rendered = new SqlQueryBuilder(dialect)
                .CreateSelect<UserRow>()
                .Where(user => user.Name.Contains("ALPHA", StringComparison.OrdinalIgnoreCase))
                .Select(user => new
                {
                    Minimum = Math.Min(user.Id, 4),
                    Maximum = Math.Max(user.Id, 4),
                    IsEmpty = string.IsNullOrEmpty(user.Name),
                    IsWhite = string.IsNullOrWhiteSpace(user.Name),
                })
                .Build();
            await Assert.That(rendered.Sql).Contains("UPPER");
            await Assert.That(rendered.Sql.Contains("LEAST", StringComparison.OrdinalIgnoreCase)
                || rendered.Sql.Contains("min(", StringComparison.OrdinalIgnoreCase)).IsTrue();
            await Assert.That(rendered.Sql).Contains("COALESCE");
            await Assert.That(rendered.Sql).Contains("REPLACE");
        }
    }

    /// <summary>Checks cached min/max parameters match the dialect-rendered parameter occurrences.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Select<TResult> preserves the public properties referenced by this compiler-generated projection.")]
    public async Task MinMaxFunctionsRebindCachedParametersAcrossDialects()
    {
        foreach (var dialect in new ISqlDialect[]
        {
            new SqliteDialect(), new PostgreSqlDialect(), new MySqlDialect(), new MariaDbDialect(),
        })
        {
            var factory = new SqlQueryBuilder(dialect, new MemoryQueryCache());
            string? sharedSql = null;
            var limit = 2d;
            foreach (var value in new[] { 2d, 3d })
            {
                limit = value;
                var query = factory.CreateSelect<BoundaryProjectionRow>()
                    .Select(row => new
                    {
                        Minimum = Math.Min(row.DoubleValue, limit),
                        Maximum = Math.Max(row.DoubleValue, limit),
                    })
                    .Build();
                sharedSql ??= query.Sql;
                await Assert.That(ReferenceEquals(sharedSql, query.Sql)).IsTrue();
                var expectedParameterCount = dialect is PostgreSqlDialect ? 4 : 2;
                await Assert.That(query.Parameters.Count).IsEqualTo(expectedParameterCount);
                await Assert.That(query.Parameters.All(parameter => Equals(parameter.Value, limit))).IsTrue();
            }
        }
    }

    /// <summary>Checks numeric arithmetic and functions, including Native AOT operator discovery.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Select<TResult> preserves the public properties referenced by this compiler-generated projection.")]
    public async Task AdditionSupportsFloatingPointDecimalAndUnsignedProperties()
    {
        var multiplier = 2;
        var query = Queries.CreateSelect<BoundaryProjectionRow>()
            .Where(row => Math.Min(row.DoubleValue, 3d) == 2.5d)
            .Select(row => new
            {
                Decimal = row.DecimalValue + 0.5m,
                Double = row.DoubleValue + 0.25,
                Float = row.FloatValue + 0.5f,
                Unsigned = row.WideUnsigned + 1UL,
                DecimalDifference = row.DecimalValue - 0.5m,
                DecimalProduct = row.DecimalValue * multiplier,
                DecimalQuotient = row.DecimalValue / 0.5m,
                Rounded = Math.Round(row.DecimalValue),
                Choice = row.DecimalValue > 1m ? Math.Round(row.DecimalValue, MidpointRounding.AwayFromZero) : 0m,
                Floor = Math.Floor(row.DoubleValue),
                Ceiling = Math.Ceiling(row.DoubleValue),
                Truncate = Math.Truncate(row.DoubleValue),
                Minimum = Math.Min(row.DoubleValue, 2d),
                Maximum = Math.Max(row.DoubleValue, 2d),
            }).Build();
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using (var setup = connection.CreateCommand())
        {
            setup.CommandText = """
                CREATE TABLE BoundaryProjectionRow (DecimalValue NUMERIC, DoubleValue REAL, FloatValue REAL, WideUnsigned INTEGER);
                INSERT INTO BoundaryProjectionRow VALUES (1.5, 2.5, 3.5, 4);
                """;
            await setup.ExecuteNonQueryAsync();
        }

        await using var command = connection.CreateCommand();
        SetQuery(command, query);
        await using var reader = await command.ExecuteReaderAsync();
        await Assert.That(reader.Read()).IsTrue();
        await Assert.That(reader.GetDecimal(0)).IsEqualTo(2m);
        await Assert.That(reader.GetDouble(1)).IsEqualTo(2.75);
        await Assert.That(reader.GetFloat(2)).IsEqualTo(4f);
        await Assert.That(reader.GetInt64(3)).IsEqualTo(5L);
        await Assert.That(reader.GetDecimal(4)).IsEqualTo(1m);
        await Assert.That(reader.GetDecimal(5)).IsEqualTo(3m);
        await Assert.That(reader.GetDecimal(6)).IsEqualTo(3m);
        await Assert.That(reader.GetDecimal(7)).IsEqualTo(2m);
        await Assert.That(reader.GetDecimal(8)).IsEqualTo(2m);
        await Assert.That(reader.GetDouble(9)).IsEqualTo(2d);
        await Assert.That(reader.GetDouble(10)).IsEqualTo(3d);
        await Assert.That(reader.GetDouble(11)).IsEqualTo(2d);
        await Assert.That(reader.GetDouble(12)).IsEqualTo(2d);
        await Assert.That(reader.GetDouble(13)).IsEqualTo(2.5d);
    }

    /// <summary>Checks translated string functions in projections, filters, and ordering.</summary>
    /// <param name="cached">Whether to cache SQL.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Select<TResult> preserves the public properties referenced by this compiler-generated projection.")]
    public async Task StringFunctionsTranslateAndExecute(bool cached)
    {
        IQueryCache cache = cached ? new MemoryQueryCache() : new NoCacheQueryCache();
        var factory = new SqlQueryBuilder(new SqliteDialect(), cache);
        var query = factory.CreateSelect<UserRow>()
            .Where(user => user.Name.Contains("Grace"), WhereOperator.Equal, true)
            .OrderBy(user => user.Name.ToUpper())
            .Select(user => new
            {
                Upper = user.Name.ToUpper(),
                Lower = user.Name.ToLower(),
                Trimmed = user.Name.Trim(),
                Length = user.Name.Length,
                Slice = user.Name.Substring(1, 2),
                Combined = user.Name + "!",
                StartsWith = user.Name.StartsWith("Gra"),
                EndsWith = user.Name.EndsWith("ace"),
            })
            .Build();

        await Assert.That(string.Join(",", query.Parameters.Select(parameter => parameter.Value)))
            .IsEqualTo("2,2,!,Gra,Gra,ace,ace,ace,Grace");
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        SetQuery(command, query);
        await using var reader = await command.ExecuteReaderAsync();
        await Assert.That(reader.Read()).IsTrue();
        await Assert.That(reader.GetString(0)).IsEqualTo("GRACE");
        await Assert.That(reader.GetString(1)).IsEqualTo("grace");
        await Assert.That(reader.GetString(2)).IsEqualTo("Grace");
        await Assert.That(reader.GetInt32(3)).IsEqualTo(5);
        await Assert.That(reader.GetString(4)).IsEqualTo("ra");
        await Assert.That(reader.GetString(5)).IsEqualTo("Grace!");
        await Assert.That(reader.GetBoolean(6)).IsTrue();
        await Assert.That(reader.GetBoolean(7)).IsTrue();
        await Assert.That(reader.Read()).IsFalse();
    }

    /// <summary>Checks cached boolean string predicates rebind only values present in rendered SQL.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task CachedStringPredicatesRebindWithoutSyntheticBooleanParameters()
    {
        var factory = new SqlQueryBuilder(new SqliteDialect());
        string? sharedSql = null;
        foreach (var (needle, expected) in new[] { ("Grace", 2), ("Ada", 1) })
        {
            var query = factory.CreateSelect<UserRow>()
                .Where(user => user.Name.Contains(needle), WhereOperator.Equal, true)
                .Select([user => user.Id])
                .Build();
            sharedSql ??= query.Sql;
            await Assert.That(ReferenceEquals(sharedSql, query.Sql)).IsTrue();
            await Assert.That(query.Parameters.Count).IsEqualTo(1);
            await Assert.That(query.Parameters[0].Value).IsEqualTo(needle);

            await using var connection = CreateJoinDatabase();
            await using var command = connection.CreateCommand();
            SetQuery(command, query);
            await Assert.That(Convert.ToInt32(command.ExecuteScalar())).IsEqualTo(expected);
        }
    }

    /// <summary>Checks concatenation overloads and arithmetic nested in coalescing expressions.</summary>
    /// <param name="cached">Whether to cache SQL.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Select<TResult> preserves the public properties referenced by this compiler-generated projection.")]
    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "String array initializers are inspected for SQL concatenation; the expression tree is never compiled.")]
    public async Task ConcatenationAndNestedAdditionExecute(bool cached)
    {
        IQueryCache cache = cached ? new MemoryQueryCache() : new NoCacheQueryCache();
        var factory = new SqlQueryBuilder(new SqliteDialect(), cache);
        var suffix = "!";
        await using var connection = CreateJoinDatabase();
        foreach (var value in new[] { "!", "?" })
        {
            suffix = value;
            var query = factory.CreateSelect<UserRow>()
                .Where(row => row.Id, WhereOperator.Equal, 1)
                .Select(row => new
                {
                    Pair = string.Concat(row.Name, suffix),
                    Triple = string.Concat(row.Name, null, suffix),
                    Four = string.Concat(row.Name, ":", null, suffix),
                    Array = string.Concat(new[] { row.Name, ":", null, ":", suffix }),
                    Plus = row.Name + suffix,
                    Nested = (int?)(row.Id + 1) ?? (row.Id + 2),
                    Empty = string.Concat(new string[] { }),
                    Single = string.Concat(new string[] { null! }),
                }).Build();
            await using var command = connection.CreateCommand();
            SetQuery(command, query);
            await using var reader = await command.ExecuteReaderAsync();
            await Assert.That(reader.Read()).IsTrue();
            await Assert.That(reader.GetString(0)).IsEqualTo("Ada" + suffix);
            await Assert.That(reader.GetString(1)).IsEqualTo("Ada" + suffix);
            await Assert.That(reader.GetString(2)).IsEqualTo("Ada:" + suffix);
            await Assert.That(reader.GetString(3)).IsEqualTo("Ada::" + suffix);
            await Assert.That(reader.GetString(4)).IsEqualTo("Ada" + suffix);
            await Assert.That(reader.GetInt32(5)).IsEqualTo(2);
            await Assert.That(reader.GetString(6)).IsEqualTo(string.Empty);
            await Assert.That(reader.GetString(7)).IsEqualTo(string.Empty);
        }

        await Assert.That(() => factory.CreateSelect<UserRow>()
            .Select(row => row.Name + row.Id, alias: "Value")).Throws<ArgumentException>();
        await Assert.That(() => factory.CreateSelect<UserRow>()
            .Select(row => string.Concat(row.Name, (object)row.Id), alias: "Value")).Throws<ArgumentException>();
        await Assert.That(() => factory.CreateSelect<UserRow>()
            .Select(row => row.Id % row.Id, alias: "Value")).Throws<ArgumentException>();
    }

    /// <summary>Checks parameter ordering for nested string predicates in every supported dialect.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task StringFunctionParametersFollowDialectSqlOrder()
    {
        foreach (var dialect in new ISqlDialect[] { new SqliteDialect(), new PostgreSqlDialect(), new MySqlDialect(), new MariaDbDialect() })
        {
            var factory = new SqlQueryBuilder(dialect);
            var query = factory.CreateSelect<UserRow>()
                .Where(user => (user.Name + "!").Contains("A"), WhereOperator.Equal, true)
                .Select([user => user.Id])
                .Build();
            await Assert.That(string.Join(",", query.Parameters.Select(parameter => parameter.Value)))
                .IsEqualTo(dialect is MySqlDialect or MariaDbDialect ? "A,!" : "!,A");
            var concat = factory.CreateSelect<UserRow>()
                .Select(row => string.Concat(row.Name, ":", "!"), alias: "Value").Build();
            await Assert.That(concat.Sql).IsEqualTo(dialect is MySqlDialect or MariaDbDialect
                ? "SELECT CONCAT(COALESCE(`Name`, ''), COALESCE(@p0, ''), COALESCE(@p1, '')) AS `Value` FROM `Users`"
                : "SELECT (COALESCE(\"Name\", '') || COALESCE(@p0, '') || COALESCE(@p1, '')) AS \"Value\" FROM \"Users\"");
        }
    }

    /// <summary>Checks UTC offset date arithmetic, captured dates, and nested date expressions.</summary>
    /// <param name="cached">Whether to cache SQL.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Select<TResult> preserves the public properties referenced by these compiler-generated projections.")]
    public async Task DateTimeOffsetExpressionsUseUtc(bool cached)
    {
        IQueryCache cache = cached ? new MemoryQueryCache() : new NoCacheQueryCache();
        var factory = new SqlQueryBuilder(new SqliteDialect(), cache);
        var fallback = new DateTime(2024, 1, 1);
        var offsetFallback = new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero);
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using (var setup = connection.CreateCommand())
        {
            setup.CommandText = """
                CREATE TABLE DateFunctionValues (CreatedAt TEXT, Offset TEXT, OptionalDate TEXT, OptionalOffset TEXT);
                INSERT INTO DateFunctionValues VALUES ('2024-01-31 23:30:15', '2024-01-31 23:30:15-02:00', NULL, NULL);
                """;
            await setup.ExecuteNonQueryAsync();
        }

        var query = factory.CreateSelect<DateFunctionRow>()
            .Where(row => row.Offset.Month, WhereOperator.Equal, 2)
            .OrderBy(row => row.Offset.AddDays(1))
            .Select(row => new
            {
                Year = row.Offset.Year,
                Month = row.Offset.Month,
                Day = row.Offset.Day,
                Hour = row.Offset.Hour,
                Minute = row.Offset.Minute,
                Second = row.Offset.Second,
                NextDay = row.Offset.AddDays(0.5),
                NextMonth = row.Offset.AddMonths(1),
                NextYear = row.Offset.AddYears(1),
                NestedMonth = row.CreatedAt.AddMonths(1).Month,
                NestedOffset = row.Offset.AddMonths(1).AddDays(1).Day,
                DateFallback = row.OptionalDate ?? fallback,
                OffsetFallback = row.OptionalOffset ?? offsetFallback,
            }).Build();
        await using var command = connection.CreateCommand();
        SetQuery(command, query);
        await using var reader = await command.ExecuteReaderAsync();
        await Assert.That(reader.Read()).IsTrue();
        await Assert.That(reader.GetInt32(0)).IsEqualTo(2024);
        await Assert.That(reader.GetInt32(1)).IsEqualTo(2);
        await Assert.That(reader.GetInt32(2)).IsEqualTo(1);
        await Assert.That(reader.GetInt32(3)).IsEqualTo(1);
        await Assert.That(reader.GetInt32(4)).IsEqualTo(30);
        await Assert.That(reader.GetInt32(5)).IsEqualTo(15);
        await Assert.That(DateTimeOffset.Parse(reader.GetString(6))).IsEqualTo(
            new DateTimeOffset(2024, 2, 1, 13, 30, 15, TimeSpan.Zero));
        await Assert.That(DateTimeOffset.Parse(reader.GetString(7))).IsEqualTo(
            new DateTimeOffset(2024, 3, 1, 1, 30, 15, TimeSpan.Zero));
        await Assert.That(DateTimeOffset.Parse(reader.GetString(8))).IsEqualTo(
            new DateTimeOffset(2025, 2, 1, 1, 30, 15, TimeSpan.Zero));
        await Assert.That(reader.GetInt32(9)).IsEqualTo(2);
        await Assert.That(reader.GetInt32(10)).IsEqualTo(2);
        await Assert.That(reader.GetDateTime(11)).IsEqualTo(fallback);
        await Assert.That(DateTimeOffset.Parse(reader.GetString(12))).IsEqualTo(offsetFallback);

        var postgres = new SqlQueryBuilder(new PostgreSqlDialect(), cache);
        var pgQuery = postgres.CreateSelect<DateFunctionRow>()
            .Select(row => new
            {
                Second = row.CreatedAt.Second,
                OffsetSecond = row.Offset.Second,
                Month = row.Offset.AddMonths(1).Month,
            }).Build();
        await Assert.That(pgQuery.Sql.Contains("FLOOR(EXTRACT(SECOND FROM \"CreatedAt\"))")).IsTrue();
        await Assert.That(pgQuery.Sql.Contains("AT TIME ZONE 'UTC'")).IsTrue();
        await Assert.That(pgQuery.Sql.Contains("EXTRACT(MONTH FROM ")).IsTrue();
        await Assert.That(pgQuery.Sql.Contains("(\"Offset\" AT TIME ZONE 'UTC')")).IsTrue();
        await Assert.That(pgQuery.Sql.Contains("@p0 * INTERVAL '1 month'")).IsTrue();
        foreach (var dialect in new ISqlDialect[] { new MySqlDialect(), new MariaDbDialect() })
        {
            var unsupported = new SqlQueryBuilder(dialect, cache);
            await Assert.That(() => unsupported.CreateSelect<DateFunctionRow>()
                .Select(row => row.Offset.Year, alias: "Year")).Throws<NotSupportedException>()
                .WithMessage("The SQL dialect does not support DateTimeOffset date operations with UTC semantics.");
            await Assert.That(() => unsupported.CreateSelect<DateFunctionRow>()
                .Select(row => row.Offset.AddDays(1), alias: "Next")).Throws<NotSupportedException>()
                .WithMessage("The SQL dialect does not support DateTimeOffset date operations with UTC semantics.");
        }
    }

    /// <summary>Checks date parts and month-end-safe arithmetic across SQL dialects.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Select<TResult> preserves the public properties referenced by these compiler-generated projections.")]
    public async Task DateFunctionsTranslateAndExecuteAcrossDialects()
    {
        foreach (var dialect in new ISqlDialect[] { new SqliteDialect(), new PostgreSqlDialect(), new MySqlDialect(), new MariaDbDialect() })
        {
            var factory = new SqlQueryBuilder(dialect);
            var sql = factory.CreateSelect<DateFunctionRow>()
                .Where(row => row.CreatedAt.Year, WhereOperator.Equal, 2024)
                .OrderBy(row => row.CreatedAt.AddMonths(1))
                .Select(row => new
                {
                    Year = row.CreatedAt.Year,
                    Month = row.CreatedAt.Month,
                    NextMonth = row.CreatedAt.AddMonths(1),
                    NextYear = row.CreatedAt.AddYears(1),
                    NextDate = row.DateOnlyValue.AddDays(1),
                })
                .Build();
            await Assert.That(string.Join(",", sql.Parameters.Select(parameter => parameter.Value)))
                .IsEqualTo(dialect is SqliteDialect
                    ? "1,1,1,1,1,2024,1,1"
                    : "1,1,1,2024,1");

            if (dialect is SqliteDialect)
            {
                await Assert.That(sql.Sql.Contains("strftime('%Y'")).IsTrue();
                await Assert.That(sql.Sql.Contains("printf('%+d months'")).IsTrue();
            }
            else if (dialect is PostgreSqlDialect)
            {
                await Assert.That(sql.Sql.Contains("EXTRACT(YEAR FROM")).IsTrue();
                await Assert.That(sql.Sql.Contains("INTERVAL '1 month'")).IsTrue();
            }
            else
            {
                await Assert.That(sql.Sql.Contains("YEAR(")).IsTrue();
                await Assert.That(sql.Sql.Contains("DATE_ADD(")).IsTrue();
            }
        }

        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using (var setup = connection.CreateCommand())
        {
            setup.CommandText = """
                CREATE TABLE DateFunctionValues (CreatedAt TEXT NOT NULL, DateOnlyValue TEXT NOT NULL);
                INSERT INTO DateFunctionValues VALUES ('2024-01-31 13:14:15', '2024-01-31');
                """;
            await setup.ExecuteNonQueryAsync();
        }

        var sqliteFactory = new SqlQueryBuilder(new SqliteDialect());
        var query = sqliteFactory.CreateSelect<DateFunctionRow>()
            .Where(row => row.CreatedAt.Year, WhereOperator.Equal, 2024)
            .OrderBy(row => row.CreatedAt.AddMonths(1))
            .Select(row => new
            {
                Year = row.CreatedAt.Year,
                Month = row.CreatedAt.Month,
                NextMonth = row.CreatedAt.AddMonths(1),
                NextYear = row.CreatedAt.AddYears(1),
                NextDate = row.DateOnlyValue.AddDays(1),
            })
            .Build();
        await using var command = connection.CreateCommand();
        SetQuery(command, query);
        await using var reader = await command.ExecuteReaderAsync();
        await Assert.That(reader.Read()).IsTrue();
        await Assert.That(reader.GetInt32(0)).IsEqualTo(2024);
        await Assert.That(reader.GetInt32(1)).IsEqualTo(1);
        await Assert.That(reader.GetString(2)).IsEqualTo("2024-02-29 13:14:15");
        await Assert.That(reader.GetString(3)).IsEqualTo("2025-01-31 13:14:15");
        await Assert.That(reader.GetString(4)).IsEqualTo("2024-02-01");
        await Assert.That(reader.Read()).IsFalse();
    }

    /// <summary>Gets or sets the JoinedProjectionsResolveAliasesInJoinOrder value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task JoinedProjectionsResolveAliasesInJoinOrder()
    {
        var builder = Queries.CreateSelect<UserRow>()
            .Select<CompanyRow>(company => company.Name)
            .Select(AggregateFunction.Sum, (DepartmentRow department) => department.Id)
            .Select([user => user.Name]);
        await Assert.That(() => builder.Build()).Throws<InvalidOperationException>();
        var query = builder
            .Join<DepartmentRow>(JoinType.Inner, (user, department) => user.DepartmentId == department.Id)
            .Join<DepartmentRow, CompanyRow>(JoinType.Left, (department, company) => department.CompanyId == company.Id)
            .GroupBy<CompanyRow>(company => company.Name)
            .GroupBy(user => user.Name)
            .Build();
        await Assert.That(query.Sql).IsEqualTo(
            "SELECT \"t2\".\"Name\", SUM(\"t1\".\"department_key\"), \"t0\".\"Name\" FROM \"Users\" AS \"t0\" INNER JOIN \"Departments\" AS \"t1\" ON \"t0\".\"department_id\" = \"t1\".\"department_key\" LEFT JOIN \"Companies\" AS \"t2\" ON \"t1\".\"CompanyId\" = \"t2\".\"Id\" GROUP BY \"t2\".\"Name\", \"t0\".\"Name\"");
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        SetQuery(command, query);
        await using var reader = await command.ExecuteReaderAsync();
        await Assert.That(reader.Read()).IsTrue();
        await Assert.That(reader.GetString(0)).IsEqualTo("Example");
        await Assert.That(reader.GetInt32(1)).IsEqualTo(10);
        await Assert.That(reader.GetString(2)).IsEqualTo("Ada");
        await Assert.That(reader.Read()).IsFalse();
    }

    /// <summary>Gets or sets the DistinctAppliesToTheEntireProjection value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task DistinctAppliesToTheEntireProjection()
    {
        var query = Queries.CreateSelect<UserRow>()
            .Select(user => user.Name, user => user.DepartmentId)
            .Where(user => user.Name, WhereOperator.Equal, "Grace")
            .Distinct().Distinct()
            .OrderBy(user => user.DepartmentId)
            .Build();
        var stringQuery = Queries.CreateSelect().From("Users")
            .Select("Name", "department_id").Distinct()
            .Where("Name", WhereOperator.Equal, "Grace").OrderBy("department_id").Build();
        await Assert.That(query.Sql).IsEqualTo(
            "SELECT DISTINCT \"Name\", \"department_id\" FROM \"Users\" WHERE \"Name\" = @p0 ORDER BY \"department_id\" ASC");
        await Assert.That(stringQuery.Sql).IsEqualTo(query.Sql);
        await using var connection = CreateAggregateDatabase();
        await using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO Users VALUES (7, 10, 'Grace')";
        command.ExecuteNonQuery();
        foreach (var builtQuery in new[] { query, stringQuery })
        {
            SetQuery(command, builtQuery);
            await using var reader = await command.ExecuteReaderAsync();
            var rows = new List<string>();
            while (reader.Read())
            {
                rows.Add($"{reader.GetString(0)}:{reader.GetInt32(1)}");
            }

            await Assert.That(string.Join(",", rows)).IsEqualTo("Grace:10,Grace:99");
        }
    }

    /// <summary>Gets or sets the GroupedAggregatesAndHavingExecuteInClauseOrder value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task GroupedAggregatesAndHavingExecuteInClauseOrder()
    {
        var query = Queries.CreateSelect<UserRow>()
            .Having(AggregateFunction.Count, WhereOperator.GreaterThan, 2)
            .Having(AggregateFunction.Sum, user => user.Id, WhereOperator.Between, 10, 20)
            .OrderBy(user => user.DepartmentId)
            .Select([user => user.DepartmentId])
            .Select(AggregateFunction.Count, alias: "total\"rows")
            .Select(AggregateFunction.Count, user => user.Name)
            .Select(AggregateFunction.Sum, user => user.Id, alias: "sum")
            .Select(AggregateFunction.Average, user => user.Id)
            .Select(AggregateFunction.Min, user => user.Id)
            .Select(AggregateFunction.Max, user => user.Id)
            .GroupBy(user => user.DepartmentId)
            .Where(user => user.Id, WhereOperator.GreaterThanOrEqual, 1)
            .Build();
        var stringQuery = Queries.CreateSelect().From("Users").Select("department_id")
            .Select(AggregateFunction.Count, alias: "total\"rows")
            .Select(AggregateFunction.Count, "Name")
            .Select(AggregateFunction.Sum, "Id", alias: "sum")
            .Select(AggregateFunction.Average, "Id")
            .Select(AggregateFunction.Min, "Id")
            .Select(AggregateFunction.Max, "Id")
            .Where("Id", WhereOperator.GreaterThanOrEqual, 1).GroupBy("department_id")
            .Having(AggregateFunction.Count, WhereOperator.GreaterThan, 2)
            .Having(AggregateFunction.Sum, WhereOperator.Between, 10, "Id", 20)
            .OrderBy("department_id").Build();
        await Assert.That(query.Sql).IsEqualTo(
            "SELECT \"department_id\", COUNT(*) AS \"total\"\"rows\", COUNT(\"Name\"), SUM(\"Id\") AS \"sum\", AVG(\"Id\"), MIN(\"Id\"), MAX(\"Id\") FROM \"Users\" WHERE \"Id\" >= @p0 GROUP BY \"department_id\" HAVING COUNT(*) > @p1 AND SUM(\"Id\") BETWEEN @p2 AND @p3 ORDER BY \"department_id\" ASC");
        await Assert.That(stringQuery.Sql).IsEqualTo(query.Sql);
        await Assert.That(string.Join(",", query.Parameters.Select(parameter => parameter.Value))).IsEqualTo("1,2,10,20");
        await using var connection = CreateAggregateDatabase();
        await using var command = connection.CreateCommand();
        foreach (var builtQuery in new[] { query, stringQuery })
        {
            SetQuery(command, builtQuery);
            await using var reader = await command.ExecuteReaderAsync();
            await Assert.That(reader.Read()).IsTrue();
            await Assert.That(reader.GetInt32(0)).IsEqualTo(10);
            await Assert.That(reader.GetInt32(1)).IsEqualTo(4);
            await Assert.That(reader.GetInt32(2)).IsEqualTo(3);
            await Assert.That(reader.GetInt32(3)).IsEqualTo(14);
            await Assert.That(reader.GetDouble(4)).IsEqualTo(3.5);
            await Assert.That(reader.GetInt32(5)).IsEqualTo(1);
            await Assert.That(reader.GetInt32(6)).IsEqualTo(6);
            await Assert.That(reader.Read()).IsFalse();
        }
    }

    /// <summary>Counts distinct column values in typed and name-based queries.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task CountDistinctExecutesForTypedAndNameBasedQueries()
    {
        var typed = Queries.CreateSelect<UserRow>()
            .Select(AggregateFunction.CountDistinct, user => user.DepartmentId, "departments")
            .Build();
        var stringQuery = Queries.CreateSelect()
            .From("Users")
            .Select(AggregateFunction.CountDistinct, "department_id", "departments")
            .Build();
        await Assert.That(typed.Sql)
            .IsEqualTo("SELECT COUNT(DISTINCT \"department_id\") AS \"departments\" FROM \"Users\"");
        await Assert.That(stringQuery.Sql).IsEqualTo(typed.Sql);
        await using var connection = CreateAggregateDatabase();
        await using var command = connection.CreateCommand();
        foreach (var query in new[] { typed, stringQuery })
        {
            SetQuery(command, query);
            await using var reader = await command.ExecuteReaderAsync();
            await Assert.That(reader.Read()).IsTrue();
            await Assert.That(reader.GetInt32(0)).IsEqualTo(2);
        }

        var havingTyped = Queries.CreateSelect<UserRow>()
            .Select([user => user.Id])
            .Select(AggregateFunction.CountDistinct, user => user.DepartmentId)
            .GroupBy(user => user.Id)
            .Having(AggregateFunction.CountDistinct, user => user.DepartmentId, WhereOperator.Equal, 1)
            .Build();
        var havingString = Queries.CreateSelect()
            .From("Users")
            .Select("Id")
            .Select(AggregateFunction.CountDistinct, "department_id")
            .GroupBy("Id")
            .Having(AggregateFunction.CountDistinct, WhereOperator.Equal, 1, "department_id")
            .Build();
        await Assert.That(havingTyped.Sql).IsEqualTo(
            "SELECT \"Id\", COUNT(DISTINCT \"department_id\") FROM \"Users\" GROUP BY \"Id\" " +
            "HAVING COUNT(DISTINCT \"department_id\") = @p0");
        await Assert.That(havingString.Sql).IsEqualTo(havingTyped.Sql);
    }

    /// <summary>Renders composite typed join predicates.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task JoinsSupportCompositeColumnPredicates()
    {
        var query = Queries.CreateSelect<UserRow>()
            .Join<DepartmentRow>(
                JoinType.Left,
                (user, department) =>
                    user.DepartmentId == department.Id
                    && user.Name == department.Name)
            .Select([user => user.Id])
            .Build();

        await Assert.That(query.Sql).IsEqualTo(
            "SELECT \"t0\".\"Id\" FROM \"Users\" AS \"t0\" " +
            "LEFT JOIN \"Departments\" AS \"t1\" " +
            "ON (\"t0\".\"department_id\" = \"t1\".\"department_key\" " +
            "AND \"t0\".\"Name\" = \"t1\".\"label\")");
    }

    /// <summary>Gets or sets the GroupByCallsAppendKeysAndSupportJoinedModels value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task GroupByCallsAppendKeysAndSupportJoinedModels()
    {
        var query = Queries.CreateSelect<UserRow>()
            .Join<DepartmentRow>(JoinType.Inner, (user, department) => user.DepartmentId == department.Id)
            .Select<DepartmentRow>(department => department.Name)
            .Select([user => user.Name])
            .Select(AggregateFunction.Count)
            .Select(AggregateFunction.Sum, (DepartmentRow department) => department.Id, alias: "DepartmentSum")
            .GroupBy<DepartmentRow>(department => department.Name)
            .GroupBy(user => user.Name)
            .Having(AggregateFunction.Count, (DepartmentRow department) => department.Name, WhereOperator.GreaterThan, 0)
            .OrderBy(user => user.Name)
            .Build();
        await Assert.That(query.Sql).IsEqualTo(
            "SELECT \"t1\".\"label\", \"t0\".\"Name\", COUNT(*), SUM(\"t1\".\"department_key\") AS \"DepartmentSum\" FROM \"Users\" AS \"t0\" INNER JOIN \"Departments\" AS \"t1\" ON \"t0\".\"department_id\" = \"t1\".\"department_key\" GROUP BY \"t1\".\"label\", \"t0\".\"Name\" HAVING COUNT(\"t1\".\"label\") > @p0 ORDER BY \"t0\".\"Name\" ASC");
        await using var connection = CreateAggregateDatabase();
        await using var command = connection.CreateCommand();
        SetQuery(command, query);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<string>();
        while (reader.Read())
        {
            rows.Add($"{reader.GetString(0)}:{(reader.IsDBNull(1) ? "null" : reader.GetString(1))}:{reader.GetInt32(2)}:{reader.GetInt32(3)}");
        }

        await Assert.That(string.Join(",", rows))
            .IsEqualTo("Engineering:null:1:10,Engineering:Ada:1:10,Engineering:Linus:1:10,Engineering:Other:1:10");
    }

    /// <summary>Gets or sets the GlobalAggregateHavingCanFilterTheSingleAggregateRow value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task GlobalAggregateHavingCanFilterTheSingleAggregateRow()
    {
        var builder = Queries.CreateSelect<UserRow>().Select(AggregateFunction.Count, alias: "count")
            .Having(AggregateFunction.Count, WhereOperator.Equal, 6);
        await using var connection = CreateAggregateDatabase();
        await using var command = connection.CreateCommand();
        SetQuery(command, builder.Build());
        await using (var reader = await command.ExecuteReaderAsync())
        {
            await Assert.That(reader.Read()).IsTrue();
            await Assert.That(reader.GetInt32(0)).IsEqualTo(6);
            await Assert.That(reader.Read()).IsFalse();
        }

        SetQuery(command, builder.Having(AggregateFunction.Count, WhereOperator.GreaterThan, 6).Build());
        await using var filtered = await command.ExecuteReaderAsync();
        await Assert.That(filtered.Read()).IsFalse();
    }

    /// <summary>Gets or sets the AggregateHavingSupportsEveryFunction value.</summary>
    /// <param name="function">The function value.</param>
    /// <param name="keyword">The keyword value.</param>
    /// <param name="expected">The expected value.</param>
    /// <returns>The operation result.</returns>
    [Test]
    [Arguments(AggregateFunction.Count, "COUNT", 4)]
    [Arguments(AggregateFunction.Sum, "SUM", 14)]
    [Arguments(AggregateFunction.Average, "AVG", 3.5)]
    [Arguments(AggregateFunction.Min, "MIN", 1)]
    [Arguments(AggregateFunction.Max, "MAX", 6)]
    public async Task AggregateHavingSupportsEveryFunction(AggregateFunction function, string keyword, double expected)
    {
        var typed = Queries.CreateSelect<UserRow>()
            .Select([user => user.DepartmentId]).GroupBy(user => user.DepartmentId)
            .Where(user => user.DepartmentId, WhereOperator.Equal, 10)
            .Having(function, user => user.Id, WhereOperator.Equal, expected).Build();
        var strings = Queries.CreateSelect().From("Users")
            .Select("department_id").GroupBy("department_id")
            .Where("department_id", WhereOperator.Equal, 10)
            .Having(function, WhereOperator.Equal, expected, "Id").Build();
        var sql = $"SELECT \"department_id\" FROM \"Users\" WHERE \"department_id\" = @p0 GROUP BY \"department_id\" HAVING {keyword}(\"Id\") = @p1";
        await Assert.That(typed.Sql).IsEqualTo(sql);
        await Assert.That(strings.Sql).IsEqualTo(sql);
        await using var connection = CreateAggregateDatabase();
        await using var command = connection.CreateCommand();
        foreach (var query in new[] { typed, strings })
        {
            SetQuery(command, query);
            await using var reader = await command.ExecuteReaderAsync();
            await Assert.That(reader.Read()).IsTrue();
            await Assert.That(reader.GetInt32(0)).IsEqualTo(10);
            await Assert.That(reader.Read()).IsFalse();
        }
    }

    /// <summary>Gets or sets the HavingSupportsCountStarCountColumnAndGroupedColumn value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task HavingSupportsCountStarCountColumnAndGroupedColumn()
    {
        var typed = Queries.CreateSelect<UserRow>()
            .Select([user => user.DepartmentId]).GroupBy(user => user.DepartmentId)
            .Having(user => user.DepartmentId, WhereOperator.Equal, 10)
            .Having(AggregateFunction.Count, WhereOperator.Equal, 4)
            .Having(AggregateFunction.Count, user => user.Name, WhereOperator.Equal, 3).Build();
        var strings = Queries.CreateSelect().From("Users")
            .Select("department_id").GroupBy("department_id")
            .Having("department_id", WhereOperator.Equal, 10)
            .Having(AggregateFunction.Count, WhereOperator.Equal, 4)
            .Having(AggregateFunction.Count, WhereOperator.Equal, 3, "Name").Build();
        await Assert.That(typed.Sql).IsEqualTo(
            "SELECT \"department_id\" FROM \"Users\" GROUP BY \"department_id\" HAVING \"department_id\" = @p0 AND COUNT(*) = @p1 AND COUNT(\"Name\") = @p2");
        await Assert.That(strings.Sql).IsEqualTo(typed.Sql);
        await using var connection = CreateAggregateDatabase();
        await using var command = connection.CreateCommand();
        foreach (var query in new[] { typed, strings })
        {
            SetQuery(command, query);
            await using var reader = await command.ExecuteReaderAsync();
            await Assert.That(reader.Read()).IsTrue();
            await Assert.That(reader.GetInt32(0)).IsEqualTo(10);
            await Assert.That(reader.Read()).IsFalse();
        }
    }

    /// <summary>Gets or sets the GroupedHavingSupportsJoinedPropertiesAndRejectsUngroupedColumns value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task GroupedHavingSupportsJoinedPropertiesAndRejectsUngroupedColumns()
    {
        var query = Queries.CreateSelect<UserRow>()
            .Join<DepartmentRow>(JoinType.Inner, (user, department) => user.DepartmentId == department.Id)
            .Select<DepartmentRow>(department => department.Name)
            .GroupBy<DepartmentRow>(department => department.Name)
            .Having((DepartmentRow department) => department.Name, WhereOperator.Equal, "Engineering")
            .Build();
        await Assert.That(query.Sql).IsEqualTo(
            "SELECT \"t1\".\"label\" FROM \"Users\" AS \"t0\" INNER JOIN \"Departments\" AS \"t1\" ON \"t0\".\"department_id\" = \"t1\".\"department_key\" GROUP BY \"t1\".\"label\" HAVING \"t1\".\"label\" = @p0");
        await using var connection = CreateAggregateDatabase();
        await using var command = connection.CreateCommand();
        SetQuery(command, query);
        await using (var reader = await command.ExecuteReaderAsync())
        {
            await Assert.That(reader.Read()).IsTrue();
            await Assert.That(reader.GetString(0)).IsEqualTo("Engineering");
            await Assert.That(reader.Read()).IsFalse();
        }

        await Assert.That(() => Queries.CreateSelect<UserRow>().Select(AggregateFunction.Count)
            .Having(user => user.Name, WhereOperator.Equal, "Ada").Build()).Throws<InvalidOperationException>();
        await Assert.That(() => Queries.CreateSelect().From("Users").Select("department_id")
            .GroupBy("department_id").Having("Name", WhereOperator.Equal, "Ada").Build()).Throws<InvalidOperationException>();
        await Assert.That(() => Queries.CreateSelect<UserRow>()
            .Having(AggregateFunction.Sum, WhereOperator.GreaterThan, 0)).Throws<ArgumentException>();
        await Assert.That(() => Queries.CreateSelect().From("Users")
            .Having((AggregateFunction)999, WhereOperator.Equal, 0)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Gets or sets the CorrelatedExistsKeepsCorrelationOutsideOrConditions value.</summary>
    /// <param name="negated">The negated value.</param>
    /// <param name="keyword">The keyword value.</param>
    /// <param name="expectedRows">The expected rows value.</param>
    /// <returns>The operation result.</returns>
    [Test]
    [Arguments(false, "EXISTS", "1")]
    [Arguments(true, "NOT EXISTS", "2")]
    public async Task CorrelatedExistsKeepsCorrelationOutsideOrConditions(bool negated, string keyword, string expectedRows)
    {
        var builder = Queries.CreateSelect<UserRow>().Select([user => user.Id])
            .Where(user => user.Id, WhereOperator.GreaterThan, 0);
        Action<ISelectQueryBuilder<DepartmentRow>> configure = subquery => subquery
            .Where(department => department.Name, WhereOperator.Equal, "Sales")
            .OrWhere(department => department.Name, WhereOperator.Equal, "Engineering");
        if (negated)
        {
            builder.WhereNotExists(configure, (user, department) => user.DepartmentId == department.Id);
        }
        else
        {
            builder.WhereExists(configure, (user, department) => department.Id == user.DepartmentId);
        }

        var query = builder.OrderBy(user => user.Id).Build();
        await Assert.That(query.Sql).IsEqualTo(
            $"SELECT \"t0\".\"Id\" FROM \"Users\" AS \"t0\" WHERE \"t0\".\"Id\" > @p0 AND {keyword} (SELECT 1 FROM \"Departments\" AS \"t0e0\" WHERE \"t0\".\"department_id\" = \"t0e0\".\"department_key\" AND (\"t0e0\".\"label\" = @p1 OR \"t0e0\".\"label\" = @p2)) ORDER BY \"t0\".\"Id\" ASC");
        await Assert.That(string.Join(",", query.Parameters.Select(parameter => parameter.Name))).IsEqualTo("@p0,@p1,@p2");
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO Departments VALUES (10, 'Engineering', 100)";
        command.ExecuteNonQuery();
        SetQuery(command, query);
        await using var reader = await command.ExecuteReaderAsync();
        var ids = new List<int>();
        while (reader.Read())
        {
            ids.Add(reader.GetInt32(0));
        }

        await Assert.That(string.Join(",", ids)).IsEqualTo(expectedRows);
    }

    /// <summary>Gets or sets the CorrelatedExistsSupportsReversedNullableKeys value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task CorrelatedExistsSupportsReversedNullableKeys()
    {
        var query = Queries.CreateSelect<NullableUserRow>().Select([user => user.Id])
            .WhereExists<DepartmentRow>(subquery => { }, (user, department) => department.Id == user.DepartmentId)
            .Build();
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO Users VALUES (3, NULL, 'Unknown')";
        command.ExecuteNonQuery();
        SetQuery(command, query);
        await using var reader = await command.ExecuteReaderAsync();
        await Assert.That(reader.Read()).IsTrue();
        await Assert.That(reader.GetInt32(0)).IsEqualTo(1);
        await Assert.That(reader.Read()).IsFalse();
    }

    /// <summary>Gets or sets the NestedExistsUsesIndependentScopesAndSnapshots value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task NestedExistsUsesIndependentScopesAndSnapshots()
    {
        ISelectQueryBuilder<DepartmentRow>? captured = null;
        var builder = Queries.CreateSelect<UserRow>().Select([user => user.Id])
            .Where(user => user.Id, WhereOperator.GreaterThan, 0)
            .Where(group => group
                .WhereExists<DepartmentRow>(
                    subquery =>
                    {
                        captured = subquery;
                        subquery.Where(department => department.Name, WhereOperator.Equal, "Engineering")
                            .WhereExists<CompanyRow>(
                                company => company.Where(row => row.Name, WhereOperator.Equal, "Example"),
                                (department, company) => department.CompanyId == company.Id);
                    },
                    (user, department) => user.DepartmentId == department.Id)
                .OrWhereExists<UserRow>(
                    subquery => subquery.Where(user => user.Id, WhereOperator.Equal, 2),
                    (outer, inner) => outer.Id == inner.Id))
            .Where(user => user.Name, WhereOperator.NotEqual, "Ada' OR 1=1 --")
            .OrderBy(user => user.Id);
        var query = builder.Build();
        captured!.Where(department => department.Id, WhereOperator.Equal, 999);
        await Assert.That(builder.Build().Sql).IsEqualTo(query.Sql);
        await Assert.That(query.Sql.Contains("FROM \"Companies\" AS \"t0e0e0\"")).IsTrue();
        await Assert.That(query.Sql.Contains("FROM \"Users\" AS \"t0e0\"")).IsTrue();
        await Assert.That(string.Join(",", query.Parameters.Select(parameter => parameter.Value)))
            .IsEqualTo("0,Engineering,Example,2,Ada' OR 1=1 --");
        await Assert.That(string.Join(",", query.Parameters.Select(parameter => parameter.Name)))
            .IsEqualTo("@p0,@p1,@p2,@p3,@p4");
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        SetQuery(command, query);
        await using var reader = await command.ExecuteReaderAsync();
        var ids = new List<int>();
        while (reader.Read())
        {
            ids.Add(reader.GetInt32(0));
        }

        await Assert.That(string.Join(",", ids)).IsEqualTo("1,2");
    }

    /// <summary>Gets or sets the StringExistsSupportsQuotedAliasesAndColumnCorrelation value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task StringExistsSupportsQuotedAliasesAndColumnCorrelation()
    {
        var query = Queries.CreateSelect().From("Users", "outer\"u").Select("Id")
            .Where("Id", WhereOperator.GreaterThan, 0)
            .Where(group => group.WhereExists(subquery => subquery.From("Departments", "d")
                .WhereColumns("department_key", WhereOperator.Equal, "department_id", rightAlias: "outer\"u")
                .Where("label", WhereOperator.Equal, "Engineering")))
            .OrderBy("Id").Build();
        await Assert.That(query.Sql).IsEqualTo(
            "SELECT \"outer\"\"u\".\"Id\" FROM \"Users\" AS \"outer\"\"u\" WHERE \"outer\"\"u\".\"Id\" > @p0 AND (EXISTS (SELECT 1 FROM \"Departments\" AS \"d\" WHERE \"d\".\"department_key\" = \"outer\"\"u\".\"department_id\" AND \"d\".\"label\" = @p1)) ORDER BY \"outer\"\"u\".\"Id\" ASC");
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        SetQuery(command, query);
        await using var reader = await command.ExecuteReaderAsync();
        await Assert.That(reader.Read()).IsTrue();
        await Assert.That(reader.GetInt32(0)).IsEqualTo(1);
        await Assert.That(reader.Read()).IsFalse();
    }

    /// <summary>Gets or sets the UncorrelatedExistsPreservesAggregateProjectionSemantics value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task UncorrelatedExistsPreservesAggregateProjectionSemantics()
    {
        var query = Queries.CreateSelect<UserRow>().Select([user => user.Id])
            .WhereExists<DepartmentRow>(subquery => subquery.Select(AggregateFunction.Count)
                .Where(department => department.Id, WhereOperator.LessThan, 0))
            .WhereNotExists<DepartmentRow>(subquery => subquery
                .Where(department => department.Id, WhereOperator.LessThan, 0))
            .OrderBy(user => user.Id).Build();
        await Assert.That(query.Sql).IsEqualTo(
            "SELECT \"Id\" FROM \"Users\" WHERE EXISTS (SELECT COUNT(*) FROM \"Departments\" WHERE \"department_key\" < @p0) AND NOT EXISTS (SELECT 1 FROM \"Departments\" WHERE \"department_key\" < @p1) ORDER BY \"Id\" ASC");
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        SetQuery(command, query);
        await using var reader = await command.ExecuteReaderAsync();
        var ids = new List<int>();
        while (reader.Read())
        {
            ids.Add(reader.GetInt32(0));
        }

        await Assert.That(string.Join(",", ids)).IsEqualTo("1,2");
    }

    /// <summary>Gets or sets the OrExistsAndGroupedNegationCombineCorrectly value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task OrExistsAndGroupedNegationCombineCorrectly()
    {
        var typed = Queries.CreateSelect<UserRow>().Select([user => user.Id])
            .Where(user => user.Id, WhereOperator.LessThan, 0)
            .OrWhereExists<DepartmentRow>(subquery => { })
            .OrderBy(user => user.Id).Build();
        var grouped = Queries.CreateSelect<UserRow>().Select([user => user.Id])
            .Where(group => group.Where(user => user.Id, WhereOperator.LessThan, 0)
                .OrWhereNotExists<DepartmentRow>(subquery => subquery.Where(row => row.Id, WhereOperator.LessThan, 0)))
            .OrderBy(user => user.Id).Build();
        var strings = Queries.CreateSelect().From("Users").Select("Id")
            .Where("Id", WhereOperator.LessThan, 0)
            .OrWhereNotExists(subquery => subquery.From("Departments").Where("department_key", WhereOperator.LessThan, 0))
            .OrderBy("Id").Build();
        await using var connection = CreateJoinDatabase();
        await using var command = connection.CreateCommand();
        foreach (var query in new[] { typed, grouped, strings })
        {
            SetQuery(command, query);
            await using var reader = await command.ExecuteReaderAsync();
            var ids = new List<int>();
            while (reader.Read())
            {
                ids.Add(reader.GetInt32(0));
            }

            await Assert.That(string.Join(",", ids)).IsEqualTo("1,2");
        }
    }

    /// <summary>Gets or sets the InvalidNewClausesDoNotPartiallyMutateBuilders value.</summary>
    /// <returns>The operation result.</returns>
    [Test]
    public async Task InvalidNewClausesDoNotPartiallyMutateBuilders()
    {
        var builder = Queries.CreateSelect().From("Users").Select("Id");
        await Assert.That(() => builder.GroupBy()).Throws<ArgumentException>();
        await Assert.That(() => builder.GroupBy("Id", string.Empty)).Throws<ArgumentException>();
        await Assert.That(() => builder.Select(AggregateFunction.Sum)).Throws<ArgumentException>();
        await Assert.That(() => builder.Select((AggregateFunction)999, "Id")).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => builder.Select(AggregateFunction.Count, alias: " ")).Throws<ArgumentException>();
        await Assert.That(() => builder.Having(AggregateFunction.Count, WhereOperator.GreaterThan, null)).Throws<ArgumentNullException>();
        await Assert.That(() => builder.From("Other", string.Empty)).Throws<ArgumentException>();
        await Assert.That(() => builder.WhereColumns("Id", WhereOperator.In, "Id")).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => builder.WhereExists(subquery => { })).Throws<InvalidOperationException>();
        await Assert.That(() => builder.OrWhereNotExists(null!)).Throws<ArgumentNullException>();
        await Assert.That(builder.Build().Sql).IsEqualTo("SELECT \"Id\" FROM \"Users\"");

        var typed = Queries.CreateSelect<UserRow>().Select([user => user.Id]);
        await Assert.That(() => typed.Select(AggregateFunction.Sum)).Throws<ArgumentException>();
        await Assert.That(() => typed.Select((AggregateFunction)999)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => typed.Select(AggregateFunction.Count, alias: " ")).Throws<ArgumentException>();
        await Assert.That(() => typed.Select(AggregateFunction.Sum, user => user.Id + 1)).Throws<ArgumentException>();
        await Assert.That(() => typed.GroupBy(user => user.Id, user => user.Name.Length)).Throws<ArgumentException>();
        await Assert.That(() => typed.WhereExists<DepartmentRow>(
            subquery => { },
            (user, department) => user.DepartmentId > department.Id)).Throws<ArgumentException>();
        await Assert.That(() => typed.WhereExists<DepartmentRow>(
            subquery =>
            {
                subquery.Where(department => department.Id, WhereOperator.Equal, 1);
                throw new InvalidOperationException("Callback failed.");
            },
            (user, department) => user.DepartmentId == department.Id)).Throws<InvalidOperationException>();
        await Assert.That(typed.Build().Sql).IsEqualTo("SELECT \"Id\" FROM \"Users\"");
        await Assert.That(() => Queries.CreateSelect<UserRow>().Select([user => user.Name])
            .GroupBy(user => user.DepartmentId).Build()).Throws<InvalidOperationException>();
        await Assert.That(() => Queries.CreateSelect<UserRow>().Select([user => user.Id]).Select(AggregateFunction.Count).Build())
            .Throws<InvalidOperationException>();
    }

    /// <summary>Gets or sets the CreateAggregateDatabase value.</summary>
    /// <returns>The operation result.</returns>
    private static SqliteConnection CreateAggregateDatabase()
    {
        var connection = CreateJoinDatabase();
        try
        {
            using var command = connection.CreateCommand();
            command.CommandText = "INSERT INTO Users VALUES (3, 10, 'Linus'), (4, 10, 'Other'), (5, 99, 'Grace'), (6, 10, NULL)";
            command.ExecuteNonQuery();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    /// <summary>Models boolean and nullable predicate operands.</summary>
    [Table("PredicateValues")]
    private sealed class PredicateRow
    {
        /// <summary>Gets or sets the identifier.</summary>
        public int Id { get; set; }

        /// <summary>Gets or sets a value indicating whether the row is active.</summary>
        public bool IsActive { get; set; }

        /// <summary>Gets or sets an optional value.</summary>
        public int? Optional { get; set; }

        /// <summary>Gets or sets a name.</summary>
        public string? Name { get; set; }
    }

    /// <summary>Exposes a failing captured getter.</summary>
    private sealed class ThrowingPredicateValue
    {
        /// <summary>Gets a value by throwing an explicit failure.</summary>
        public int Value => throw new InvalidOperationException("The captured value could not be read.");
    }

    /// <summary>Gets or sets the SafeProjectionRow value.</summary>
    [Table("ProjectionValues")]
    private sealed class SafeProjectionRow
    {
        /// <summary>Gets or sets the Id value.</summary>
        public int Id { get; set; }

        /// <summary>Gets or sets the Optional value.</summary>
        public int? Optional { get; set; }

        /// <summary>Gets or sets the Name value.</summary>
        public string? Name { get; set; }
    }

    /// <summary>Gets or sets the BoundaryProjectionRow value.</summary>
    private sealed class BoundaryProjectionRow
    {
        /// <summary>Gets or sets the Value value.</summary>
        public long Value { get; set; }

        /// <summary>Gets or sets the Small value.</summary>
        public short Small { get; set; }

        /// <summary>Gets or sets the Unsigned value.</summary>
        public ushort Unsigned { get; set; }

        /// <summary>Gets or sets the DecimalValue value.</summary>
        public decimal DecimalValue { get; set; }

        /// <summary>Gets or sets the DoubleValue value.</summary>
        public double DoubleValue { get; set; }

        /// <summary>Gets or sets the FloatValue value.</summary>
        public float FloatValue { get; set; }

        /// <summary>Gets or sets the WideUnsigned value.</summary>
        public ulong WideUnsigned { get; set; }
    }

    /// <summary>Gets or sets the ProjectionRow value.</summary>
    private sealed class ProjectionRow
    {
        /// <summary>Gets or sets the Name value.</summary>
        public string? Name { get; set; }

        /// <summary>Gets or sets the NextId value.</summary>
        public int NextId { get; set; }

        /// <summary>Gets or sets the Unselected value.</summary>
        public int Unselected { get; set; }
    }

    /// <summary>Provides date values for date-expression tests.</summary>
    [Table("DateFunctionValues")]
    private sealed class DateFunctionRow
    {
        /// <summary>Gets or sets the CreatedAt value.</summary>
        public DateTime CreatedAt { get; set; }

        /// <summary>Gets or sets the Offset value.</summary>
        public DateTimeOffset Offset { get; set; }

        /// <summary>Gets or sets the OptionalDate value.</summary>
        public DateTime? OptionalDate { get; set; }

        /// <summary>Gets or sets the OptionalOffset value.</summary>
        public DateTimeOffset? OptionalOffset { get; set; }

        /// <summary>Gets or sets the DateOnlyValue value.</summary>
        public DateOnly DateOnlyValue { get; set; }
    }
}
