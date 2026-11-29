// This file is part of SqlQueryBuilderAot.

using Dapper;
using Microsoft.Data.Sqlite;
using Sample;
using Spectre.Console;
using SqlQueryBuilderAot;
using SqlQueryBuilderAot.Caching;
using SqlQueryBuilderAot.Dialects;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces;

var cache = new LruQueryCache();
var queries = new SelectQueryBuilder(new SqliteDialect(), cache);
await using var connection = new SqliteConnection($"Data Source={Guid.NewGuid()}.db");
await connection.OpenAsync();

// CREATE TABLE with typed columns, keys, defaults, and a foreign key.
var createUsers = queries.CreateTable<User>()
    .Column(user => user.Name, ColumnType.Text, nullable: false)
    .PrimaryKey(user => user.Id)
    .IfNotExists()
    .Build();
await ExecuteAsync(createUsers);

var createBadges = queries.CreateTable<Badge>()
    .Column(badge => badge.Label, ColumnType.Text, nullable: false)
    .PrimaryKey(badge => badge.Id)
    .AutoIncrement(badge => badge.Id)
    .Default(badge => badge.Label, "Member")
    .ForeignKey<User>([badge => badge.UserId], user => user.Id)
    .IfNotExists()
    .Build();
await ExecuteAsync(createBadges);

// INSERT one row and retrieve the generated key with RETURNING.
var insertAda = queries.CreateInsert<User>()
    .Value(user => user.Name, "Ada Lovelace")
    .Returning(user => user.Id, user => user.Name)
    .Build();
var ada = await connection.QuerySingleAsync<User>(insertAda.Sql, Parameters(insertAda));
Console.WriteLine($"Inserted: {ada.Id}: {ada.Name}");

// INSERT multiple rows; RETURNING produces one result per inserted row.
var insertOthers = queries.CreateInsert<User>()
    .Columns(user => user.Name)
    .Values([new User { Name = "Grace Hopper" }, new User { Name = "Alan Turing" }])
    .Returning(user => user.Id, user => user.Name)
    .Build();
var others = (await connection.QueryAsync<User>(insertOthers.Sql, Parameters(insertOthers))).ToArray();
var grace = others.Single(user => user.Name == "Grace Hopper");
var alan = others.Single(user => user.Name == "Alan Turing");
var sampleIds = new[] { ada.Id, grace.Id, alan.Id };
Console.WriteLine($"Inserted {others.Length} more users.");

// String-based builders can be mixed with typed builders.
var insertBadge = queries.CreateInsert()
    .Into("SampleBadges")
    .Value("UserId", ada.Id)
    .Value("Label", "Pioneer")
    .Build();
await ExecuteAsync(insertBadge);

// UPDATE and DELETE require a filter unless AllowAllRows is explicitly used.
var update = queries.CreateUpdate<User>()
    .Set(user => user.Name, "Rear Admiral Grace Hopper")
    .Where(user => user.Id, WhereOperator.Equal, grace.Id)
    .Build();
Console.WriteLine($"Updated rows: {await ExecuteAsync(update)}");

// SELECT with grouped filters, IN, ordering, and a parameterized query.
var filtered = queries.CreateSelect<User>()
    .Select(user => user.Id, user => user.Name)
    .Where(user => user.Id, WhereOperator.In, sampleIds)
    .AndWhere(group => group
        .Where(user => user.Name, WhereOperator.Like, "Ada%")
        .OrWhere(user => user.Name, WhereOperator.Like, "%Grace%"))
    .OrderBy(user => user.Id, SortDirection.Descending)
    .Limit(20)
    .Build();
await ShowRowsAsync("Filtered users", filtered);

var nextIds = queries.CreateSelect<User>()
    .Select(user => user.Id + 1, alias: "NextId")
    .Where(user => user.Id, WhereOperator.In, sampleIds)
    .Build();
await ShowRowsAsync("Next IDs", nextIds);

var projected = queries.CreateSelect<User>()
    .Select(user => new { Taha = user.Name, NextId = user.Id + 1 })
    .Where(x => x.NextId, WhereOperator.GreaterThan, 1)
    .Select(x => x.Taha)
    .Build();
await ShowRowsAsync("Projected names", projected);

var dtoProjection = queries.CreateSelect<User>()
    .Select(user => new UserProjection { Taha = user.Name, NextId = user.Id + 1 })
    .Where(x => x.NextId, WhereOperator.GreaterThan, 1)
    .OrderBy(x => x.NextId)
    .Build();
await ShowRowsAsync("Projected models", dtoProjection);

// JOIN and correlated EXISTS / NOT EXISTS.
var joined = queries.CreateSelect<User>()
    .Select(user => user.Id, user => user.Name)
    .Select<Badge>(badge => badge.Label)
    .Join<Badge>(JoinType.Left, (user, badge) => user.Id == badge.UserId)
    .Where(user => user.Id, WhereOperator.In, sampleIds)
    .OrderBy(user => user.Id)
    .Build();
await ShowRowsAsync("Users and badges", joined);

var withBadge = queries.CreateSelect<User>()
    .Select([user => user.Name])
    .Where(user => user.Id, WhereOperator.In, sampleIds)
    .WhereExists<Badge>(
        badge => badge.Where(item => item.Label, WhereOperator.Equal, "Pioneer"),
        (user, badge) => user.Id == badge.UserId)
    .Build();
await ShowRowsAsync("Users with a pioneer badge", withBadge);

var withoutBadge = queries.CreateSelect<User>()
    .Select([user => user.Name])
    .Where(user => user.Id, WhereOperator.In, sampleIds)
    .WhereNotExists<Badge>(_ => { }, (user, badge) => user.Id == badge.UserId)
    .Build();
await ShowRowsAsync("Users without a badge", withoutBadge);

var subqueries = queries.CreateSelect<User>()
    .FromSubquery<User>(sub => sub.Select(user => user.Id, user => user.Name)
        .Where(user => user.Id, WhereOperator.In, sampleIds))
    .Select([user => user.Name])
    .SelectSubquery<Badge>(
        sub => sub.Select(AggregateFunction.Count),
        "BadgeCount",
        (user, badge) => user.Id == badge.UserId)
    .JoinSubquery<Badge, Badge>(
        JoinType.Left,
        sub => sub.Select(badge => badge.UserId, badge => badge.Label),
        (user, badge) => user.Id == badge.UserId)
    .WhereInSubquery<Badge>(
        user => user.Id,
        sub => sub.Select([badge => badge.UserId]).Where(badge => badge.Label, WhereOperator.Equal, "Pioneer"))
    .WhereSubquery<User>(
        user => user.Id,
        WhereOperator.LessThanOrEqual,
        sub => sub.Select(AggregateFunction.Max, user => user.Id))
    .Build();
await ShowRowsAsync("Subqueries", subqueries);

// GROUP BY, aggregate, HAVING, and DISTINCT.
var totals = queries.CreateSelect<User>()
    .Select([user => user.Name])
    .Select(AggregateFunction.Count, alias: "Total")
    .GroupBy(user => user.Name)
    .Having(AggregateFunction.Count, WhereOperator.GreaterThanOrEqual, 1)
    .Where(user => user.Id, WhereOperator.In, sampleIds)
    .OrderBy(user => user.Name)
    .Build();
await ShowRowsAsync("Name counts", totals);

var distinct = queries.CreateSelect()
    .From("Users")
    .Select("Name")
    .Distinct()
    .Where("Id", WhereOperator.In, sampleIds)
    .OrderBy("Name")
    .Build();
await ShowRowsAsync("Distinct names (string builder)", distinct);

var delete = queries.CreateDelete<User>()
    .Where(user => user.Id, WhereOperator.Equal, alan.Id)
    .Build();
Console.WriteLine($"Deleted rows: {await ExecuteAsync(delete)}");

// The same builders can generate PostgreSQL SQL without executing it on SQLite.
var postgres = new SelectQueryBuilder(new PostgreSqlDialect(), cache);
var postgresInsert = postgres.CreateInsert<User>()
    .Value(user => user.Name, "Katherine Johnson")
    .Returning(user => user.Id, user => user.Name)
    .Build();
Console.Write("PostgreSQL: ");
WriteSql(postgresInsert.Sql);
var mysql = new SelectQueryBuilder(new MySqlDialect(), cache);
var mysqlInsert = mysql.CreateInsert<User>()
    .Value(user => user.Name, "Katherine Johnson")
    .Build();
Console.Write("MySQL: ");
WriteSql(mysqlInsert.Sql);
return;

async Task<int> ExecuteAsync(IBuiltQuery query)
{
    WriteSql(query.ToString(formatted: true));

    return await connection.ExecuteAsync(query.Sql, Parameters(query));
}

async Task ShowRowsAsync(string title, IBuiltQuery query)
{
    Console.WriteLine($"\n{title}:");
    WriteSql(query.ToString(formatted: true));
    await using var command = connection.CreateCommand();
    command.CommandText = query.Sql;
    foreach (var parameter in query.Parameters)
    {
        command.Parameters.AddWithValue(parameter.Name, parameter.Value);
    }

    await using var reader = await command.ExecuteReaderAsync();
    while (await reader.ReadAsync())
    {
        var values = Enumerable.Range(0, reader.FieldCount)
            .Select(index => reader.IsDBNull(index) ? "NULL" : reader.GetValue(index).ToString());
        Console.WriteLine(string.Join(" | ", values));
    }
}

static DynamicParameters Parameters(IBuiltQuery query)
{
    var parameters = new DynamicParameters();
    foreach (var parameter in query.Parameters)
    {
        parameters.Add(parameter.Name, parameter.Value);
    }

    return parameters;
}

static void WriteSql(string sql)
{
    AnsiConsole.Write(new Text(sql, new Style(Color.Aqua)));
    AnsiConsole.WriteLine();
}