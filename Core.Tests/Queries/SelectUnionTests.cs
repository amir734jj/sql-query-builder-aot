// This file is part of SqlQueryBuilderAot.

namespace Core.Tests.Queries;

using System.Diagnostics.CodeAnalysis;
using Core.Tests.Models;
using SqlQueryBuilderAot;
using SqlQueryBuilderAot.Caching.Query;
using SqlQueryBuilderAot.Dialects;
using SqlQueryBuilderAot.Enums;

public sealed partial class SqlQueryBuilderTests
{
    /// <summary>Checks UNION and UNION ALL duplicate behavior and parameter order.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task UnionAndUnionAllExecuteWithContiguousParameters()
    {
        var queries = new SqlQueryBuilder(new SqliteDialect());
        await using var connection = CreateJoinDatabase();
        await using (var setup = connection.CreateCommand())
        {
            setup.CommandText = "CREATE TABLE Suppliers (Name TEXT); INSERT INTO Suppliers VALUES ('Ada'), ('Acme');";
            setup.ExecuteNonQuery();
        }

        var unionAll = queries.CreateSelect()
            .Select("Name").From("Users")
            .Where("Name", WhereOperator.Equal, "Ada")
            .UnionAll(branch => branch.Select("Name").From("Suppliers").Where("Name", WhereOperator.Equal, "Ada"))
            .OrderBy("Name")
            .Build();
        await Assert.That(unionAll.Sql).IsEqualTo(
            "SELECT \"Name\" FROM \"Users\" WHERE \"Name\" = @p0 UNION ALL SELECT \"Name\" FROM \"Suppliers\" WHERE \"Name\" = @p1 ORDER BY \"Name\" ASC");
        await Assert.That(string.Join(",", unionAll.Parameters.Select(parameter => parameter.Name))).IsEqualTo("@p0,@p1");
        await Assert.That(string.Join(",", unionAll.Parameters.Select(parameter => parameter.Value))).IsEqualTo("Ada,Ada");

        await using var command = connection.CreateCommand();
        SetQuery(command, unionAll);
        await using (var reader = await command.ExecuteReaderAsync())
        {
            var names = new List<string>();
            while (reader.Read())
            {
                names.Add(reader.GetString(0));
            }

            await Assert.That(string.Join(",", names)).IsEqualTo("Ada,Ada");
        }

        var rebound = queries.CreateSelect()
            .Select("Name").From("Users")
            .Where("Name", WhereOperator.Equal, "Grace")
            .UnionAll(branch => branch.Select("Name").From("Suppliers").Where("Name", WhereOperator.Equal, "Acme"))
            .OrderBy("Name")
            .Build();
        await Assert.That(rebound.Sql).IsEqualTo(unionAll.Sql);
        await Assert.That(string.Join(",", rebound.Parameters.Select(parameter => parameter.Value))).IsEqualTo("Grace,Acme");
        SetQuery(command, rebound);
        await using (var reboundReader = await command.ExecuteReaderAsync())
        {
            var reboundNames = new List<string>();
            while (reboundReader.Read())
            {
                reboundNames.Add(reboundReader.GetString(0));
            }

            await Assert.That(string.Join(",", reboundNames)).IsEqualTo("Acme,Grace");
        }

        var union = queries.CreateSelect()
            .Select("Name").From("Users")
            .Where("Name", WhereOperator.Equal, "Ada")
            .Union(branch => branch.Select("Name").From("Suppliers").Where("Name", WhereOperator.Equal, "Ada"))
            .Build();
        await Assert.That(union.Sql).Contains(" UNION SELECT ");
        SetQuery(command, union);
        await using var distinctReader = await command.ExecuteReaderAsync();
        await Assert.That(distinctReader.Read()).IsTrue();
        await Assert.That(distinctReader.GetString(0)).IsEqualTo("Ada");
        await Assert.That(distinctReader.Read()).IsFalse();
    }

    /// <summary>Checks cached parameter binding and branch-local ordering and limits.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task UnionBindsBranchParametersAndWrapsLimitedBranches()
    {
        var queries = new SqlQueryBuilder(new SqliteDialect());
        await using var connection = CreateJoinDatabase();
        await using (var setup = connection.CreateCommand())
        {
            setup.CommandText = "CREATE TABLE Suppliers (Name TEXT); INSERT INTO Suppliers VALUES ('Acme'), ('Zenith');";
            setup.ExecuteNonQuery();
        }

        var query = queries.CreateSelect().Select("Name").From("Users")
            .Where("Name", WhereOperator.Equal, "Grace")
            .UnionAll(branch => branch.Select("Name").From("Suppliers")
                .Where("Name", WhereOperator.Equal, "Acme").OrderBy("Name").Limit(1))
            .Build();
        await Assert.That(query.Sql).IsEqualTo(
            "SELECT \"Name\" FROM \"Users\" WHERE \"Name\" = @p0 UNION ALL SELECT * FROM (SELECT \"Name\" FROM \"Suppliers\" WHERE \"Name\" = @p1 ORDER BY \"Name\" ASC LIMIT @p2) AS \"__union\"");
        await Assert.That(string.Join(",", query.Parameters.Select(parameter => parameter.Value))).IsEqualTo("Grace,Acme,1");

        await using var command = connection.CreateCommand();
        SetQuery(command, query);
        await using var reader = await command.ExecuteReaderAsync();
        var names = new List<string>();
        while (reader.Read())
        {
            names.Add(reader.GetString(0));
        }

        await Assert.That(string.Join(",", names)).IsEqualTo("Grace,Acme");
    }

    /// <summary>Checks typed and projected SELECT builders expose UNION.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Select<TResult> preserves the public properties referenced by this compiler-generated projection.")]
    public async Task TypedAndProjectedSelectBuildersSupportUnion()
    {
        var typed = Queries.CreateSelect<PlainRow>()
            .Select([row => row.Id])
            .Where(row => row.Id, WhereOperator.Equal, 1)
            .UnionAll(branch => branch.Select([row => row.Id]).Where(row => row.Id, WhereOperator.Equal, 2))
            .Build();
        await Assert.That(typed.Sql).IsEqualTo(
            "SELECT \"Id\" FROM \"PlainRow\" WHERE \"Id\" = @p0 UNION ALL SELECT \"Id\" FROM \"PlainRow\" WHERE \"Id\" = @p1");

        var projected = Queries.CreateSelect<PlainRow>()
            .Select(row => new { row.Id, row.Name })
            .UnionAll(branch => branch.Select("Id", "Name").From("ArchivedRows"))
            .Build();
        await Assert.That(projected.Sql).IsEqualTo(
            "SELECT \"projection\".\"Id\", \"projection\".\"Name\" FROM (SELECT \"Id\" AS \"Id\", \"Name\" AS \"Name\" FROM \"PlainRow\") AS \"projection\" UNION ALL SELECT \"Id\", \"Name\" FROM \"ArchivedRows\"");

        var aliasedOrder = Queries.CreateSelect()
            .From("Users", "u")
            .SelectColumn("Name", "u")
            .UnionAll(branch => branch.From("ArchivedUsers", "archived").SelectColumn("Name", "archived"))
            .OrderBy("Name")
            .Build();
        await Assert.That(aliasedOrder.Sql).IsEqualTo(
            "SELECT \"u\".\"Name\" FROM \"Users\" AS \"u\" UNION ALL SELECT \"archived\".\"Name\" FROM \"ArchivedUsers\" AS \"archived\" ORDER BY \"Name\" ASC");
    }

    /// <summary>Rejects UNION branches whose output widths differ.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task UnionRequiresMatchingColumnCounts()
    {
        var builder = Queries.CreateSelect().Select("Id").From("Users")
            .UnionAll(branch => branch.Select("Id", "Name").From("Suppliers"));
        await Assert.That(() => builder.Build()).Throws<InvalidOperationException>();
    }
}
