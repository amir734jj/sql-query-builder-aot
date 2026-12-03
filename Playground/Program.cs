// This file is part of SqlQueryBuilderAot.

using Dapper;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Playground;
using Spectre.Console;
using SqlQueryBuilderAot;
using SqlQueryBuilderAot.Caching.Metadata;
using SqlQueryBuilderAot.Caching.Query;
using SqlQueryBuilderAot.Dialects;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Output;
using SqlQueryBuilderAot.Rendering.Plans;

var services = new ServiceCollection();
services.AddMemoryCache();
services.AddSingleton<SqlQueryPipeline>(provider =>
    new SqlQueryPipeline(new SqliteDialect())
        .SetOptimizers(new QueryPlanOptimizer())
        .SetQueryCache(new MemoryQueryCache(provider.GetRequiredService<IMemoryCache>()))
        .SetMetadataCache(new DictionaryMetadataCache()));
await using var serviceProvider = services.BuildServiceProvider();

var pipeline = serviceProvider.GetRequiredService<SqlQueryPipeline>();
await using var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
await connection.OpenAsync();

// CREATE TABLE with typed columns, keys, defaults, and a foreign key.
var createUsers = pipeline.Build(builder => builder.CreateTable<User>()
    .Column(user => user.Id, ColumnType.Integer)
    .Column(user => user.Name, ColumnType.Text, nullable: false)
    .Column(user => user.JoinDate, ColumnType.Date, nullable: false)
    .Default(user => user.JoinDate, new DateOnly(2024, 1, 31))
    .PrimaryKey(user => user.Id)
    .IfNotExists());
await ExecuteAsync(createUsers);

var createBadges = pipeline.Build(builder => builder.CreateTable<Badge>()
    .Column(badge => badge.Id, ColumnType.Integer)
    .Column(badge => badge.Label, ColumnType.Text, nullable: false)
    .PrimaryKey(badge => badge.Id)
    .AutoIncrement(badge => badge.Id)
    .Default(badge => badge.Label, "Member")
    .IfNotExists());
await ExecuteAsync(createBadges);

var createTokens = pipeline.Build(builder => builder.CreateTable<Token>()
    .Column(token => token.Id, ColumnType.Integer)
    .Column(token => token.UserId, ColumnType.Integer, nullable: false)
    .Column(token => token.Value, ColumnType.Text, nullable: false)
    .PrimaryKey(token => token.Id)
    .AutoIncrement(token => token.Id)
    .ForeignKey<User>([token => token.UserId], user => user.Id));
await ExecuteAsync(createTokens);

var createUserBadges = pipeline.Build(builder => builder.CreateTable<UserBadge>()
    .Column(link => link.UserId, ColumnType.Integer, nullable: false)
    .Column(link => link.BadgeId, ColumnType.Integer, nullable: false)
    .PrimaryKey(link => link.UserId, link => link.BadgeId)
    .ForeignKey<User>([link => link.UserId], user => user.Id)
    .ForeignKey<Badge>([link => link.BadgeId], badge => badge.Id));
await ExecuteAsync(createUserBadges);

// INSERT one row and retrieve the generated key with RETURNING.
var insertAda = pipeline.Build(builder => builder.CreateInsert<User>()
    .Value(user => user.Name, "Ada Lovelace")
    .Returning(user => user.Id, user => user.Name));
var ada = await connection.QuerySingleAsync<User>(insertAda.Sql, Parameters(insertAda));
Console.WriteLine($"Inserted: {ada.Id}: {ada.Name}");

// INSERT multiple rows; RETURNING produces one result per inserted row.
var insertOthers = pipeline.Build(builder => builder.CreateInsert<User>()
    .Columns(user => user.Name)
    .Values([new User { Name = "Grace Hopper" }, new User { Name = "Alan Turing" }])
    .Returning(user => user.Id, user => user.Name));
var others = (await connection.QueryAsync<User>(insertOthers.Sql, Parameters(insertOthers))).ToArray();
var grace = others.Single(user => user.Name == "Grace Hopper");
var alan = others.Single(user => user.Name == "Alan Turing");
var sampleIds = new[] { ada.Id, grace.Id, alan.Id };
Console.WriteLine($"Inserted {others.Length} more users.");

// String-based builders can be mixed with typed builders.
var insertBadge = pipeline.Build(builder => builder.CreateInsert()
    .Into("SampleBadges")
    .Value("Label", "Pioneer")
    .Returning("Id"));
var pioneerId = await connection.QuerySingleAsync<int>(insertBadge.Sql, Parameters(insertBadge));
var insertSecondBadge = pipeline.Build(builder => builder.CreateInsert<Badge>()
    .Value(badge => badge.Label, "Mathematician")
    .Returning(badge => badge.Id));
var mathematicianId = await connection.QuerySingleAsync<int>(insertSecondBadge.Sql, Parameters(insertSecondBadge));

var insertLinks = pipeline.Build(builder => builder.CreateInsert<UserBadge>()
    .Columns(link => link.UserId, link => link.BadgeId)
    .Values([
        new UserBadge { UserId = ada.Id, BadgeId = pioneerId },
        new UserBadge { UserId = ada.Id, BadgeId = mathematicianId },
        new UserBadge { UserId = grace.Id, BadgeId = pioneerId },
    ]));
await ExecuteAsync(insertLinks);

var insertTokens = pipeline.Build(builder => builder.CreateInsert<Token>()
    .Columns(token => token.UserId, token => token.Value)
    .Values([
        new Token { UserId = ada.Id, Value = "ada-token-1" },
        new Token { UserId = ada.Id, Value = "ada-token-2" },
        new Token { UserId = grace.Id, Value = "grace-token" },
    ]));
await ExecuteAsync(insertTokens);

// There is no automatic Include/deep loading: fetch each relation in batches and
// assemble the graph explicitly. Separate queries avoid multiplying collection rows.
var usersQuery = pipeline.Build(builder => builder.CreateSelect<User>()
    .Select(user => user.Id, user => user.Name)
    .Where(user => sampleIds.Contains(user.Id)));
var users = (await connection.QueryAsync<User>(usersQuery.Sql, Parameters(usersQuery)))
    .ToDictionary(user => user.Id);

var tokensQuery = pipeline.Build(builder => builder.CreateSelect<Token>()
    .Select(token => token.Id, token => token.UserId, token => token.Value)
    .Where(token => sampleIds.Contains(token.UserId)));
foreach (var token in await connection.QueryAsync<Token>(tokensQuery.Sql, Parameters(tokensQuery)))
{
    var user = users[token.UserId];
    token.User = user;
    user.Tokens.Add(token);
}

var linksQuery = pipeline.Build(builder => builder.CreateSelect<UserBadge>()
    .Select(link => link.UserId, link => link.BadgeId)
    .Where(link => sampleIds.Contains(link.UserId)));
var links = (await connection.QueryAsync<UserBadge>(linksQuery.Sql, Parameters(linksQuery))).ToArray();
var badgeIds = links.Select(link => link.BadgeId).Distinct().ToArray();
if (badgeIds.Length > 0)
{
    var badgesQuery = pipeline.Build(builder => builder.CreateSelect<Badge>()
        .Select(badge => badge.Id, badge => badge.Label)
        .Where(badge => badgeIds.Contains(badge.Id)));
    var badges = (await connection.QueryAsync<Badge>(badgesQuery.Sql, Parameters(badgesQuery)))
        .ToDictionary(badge => badge.Id);
    foreach (var link in links)
    {
        var user = users[link.UserId];
        var badge = badges[link.BadgeId];
        user.Badges.Add(badge);
        badge.Users.Add(user);
    }
}

Console.WriteLine("\nUsers with tokens and badges:");
foreach (var user in users.Values.OrderBy(user => user.Id))
{
    Console.WriteLine($"{user.Name}: tokens [{string.Join(", ", user.Tokens.Select(token => token.Value))}]; " +
                      $"badges [{string.Join(", ", user.Badges.Select(badge => badge.Label))}]");
}

// UPDATE and DELETE require a filter unless AllowAllRows is explicitly used.
var update = pipeline.Build(builder => builder.CreateUpdate<User>()
    .Set(user => user.Name, "Rear Admiral Grace Hopper")
    .Where(user => user.Id, WhereOperator.Equal, grace.Id));
Console.WriteLine($"Updated rows: {await ExecuteAsync(update)}");

// SELECT with grouped filters, IN, ordering, and a parameterized query.
var filtered = pipeline.Build(builder => builder.CreateSelect<User>()
    .Select(user => user.Id, user => user.Name)
    .Where(user => user.Id, WhereOperator.In, sampleIds)
    .AndWhere(group => group
        .Where(user => user.Name, WhereOperator.Like, "Ada%")
        .OrWhere(user => user.Name, WhereOperator.Like, "%Grace%"))
    .OrderByDescending(user => user.Id)
    .Limit(20));
await ShowRowsAsync("Filtered users", filtered);

var nextIds = pipeline.Build(builder => builder.CreateSelect<User>()
    .Select(user => user.Id + 1, alias: "NextId")
    .Where(user => user.Id, WhereOperator.In, sampleIds));
await ShowRowsAsync("Next IDs", nextIds);

var stringExpressions = pipeline.Build(builder => builder.CreateSelect<User>()
    .Where(user => user.Name.StartsWith("A"), WhereOperator.Equal, true)
    .OrderBy(user => user.Name.ToUpper())
    .Select(user => new
    {
        Name = user.Name.Trim(),
        Length = user.Name.Length,
        Prefix = user.Name.Substring(0, 3),
    }));
await ShowRowsAsync("String expressions", stringExpressions);

var dateExpressions = pipeline.Build(builder => builder.CreateSelect<User>()
    .Where(user => user.JoinDate.Year, WhereOperator.Equal, 2024)
    .Select(user => new
    {
        Year = user.JoinDate.Year,
        NextMonth = user.JoinDate.AddMonths(1),
    }));
await ShowRowsAsync("Date expressions", dateExpressions);

var projected = pipeline.Build(builder => builder.CreateSelect<User>()
    .Select(user => new { Taha = user.Name, NextId = user.Id + 1 })
    .Where(x => x.NextId, WhereOperator.GreaterThan, 1)
    .Select(x => x.Taha));
await ShowRowsAsync("Projected names", projected);

var dtoProjection = pipeline.Build(builder => builder.CreateSelect<User>()
    .Select(user => new UserProjection { Taha = user.Name, NextId = user.Id + 1 })
    .Where(x => x.NextId, WhereOperator.GreaterThan, 1)
    .OrderBy(x => x.NextId));
await ShowRowsAsync("Projected models", dtoProjection);

// JOIN and correlated EXISTS / NOT EXISTS.
var joined = pipeline.Build(builder => builder.CreateSelect<User>()
    .Select(user => user.Id, user => user.Name)
    .Select<Badge>(badge => badge.Label)
    .Join<UserBadge>(JoinType.Left, (user, link) => user.Id == link.UserId)
    .As((user, link) => new { User = user, Link = link })
    .Where(x => x.User.Id, WhereOperator.In, sampleIds)
    .Join<UserBadge, Badge>(JoinType.Left, (link, badge) => link.BadgeId == badge.Id)
    .As((link, badge) => new { Link = link, Badge = badge })
    .OrderBy(user => user.Id));
await ShowRowsAsync("Users and badges", joined);

var withBadge = pipeline.Build(builder => builder.CreateSelect<User>()
    .Select([user => user.Name])
    .Where(user => user.Id, WhereOperator.In, sampleIds)
    .WhereExists<UserBadge>(
        builder => builder.WhereInSubquery<Badge>(
            link => link.BadgeId,
            badges => badges.Select([badge => badge.Id]).Where(badge => badge.Label, WhereOperator.Equal, "Pioneer")),
        (user, link) => user.Id == link.UserId));
await ShowRowsAsync("Users with a pioneer badge", withBadge);

var withoutBadge = pipeline.Build(builder => builder.CreateSelect<User>()
    .Select([user => user.Name])
    .Where(user => user.Id, WhereOperator.In, sampleIds)
    .WhereNotExists<UserBadge>(_ => { }, (user, link) => user.Id == link.UserId));
await ShowRowsAsync("Users without a badge", withoutBadge);

var subqueries = pipeline.Build(builder => builder.CreateSelect<User>()
    .FromSubquery<User>(sub => sub.Select(user => user.Id, user => user.Name)
        .Where(user => user.Id, WhereOperator.In, sampleIds))
    .Select([user => user.Name])
    .SelectSubquery<UserBadge>(
        sub => sub.Select(AggregateFunction.Count),
        "BadgeCount",
        (user, link) => user.Id == link.UserId)
    .JoinSubquery<UserBadge, UserBadge>(
        JoinType.Left,
        sub => sub.Select(link => link.UserId, link => link.BadgeId),
        (user, link) => user.Id == link.UserId)
    .WhereInSubquery<UserBadge>(
        user => user.Id,
        sub => sub.Select([link => link.UserId]).Where(link => link.BadgeId, WhereOperator.Equal, pioneerId))
    .WhereSubquery<User>(
        user => user.Id,
        WhereOperator.LessThanOrEqual,
        sub => sub.Select(AggregateFunction.Max, user => user.Id)));
await ShowRowsAsync("Subqueries", subqueries);

// GROUP BY, aggregate, HAVING, and DISTINCT.
var totals = pipeline.Build(builder => builder.CreateSelect<User>()
    .Select([user => user.Name])
    .Select(AggregateFunction.Count, alias: "Total")
    .GroupBy(user => user.Name)
    .Having(AggregateFunction.Count, WhereOperator.GreaterThanOrEqual, 1)
    .Where(user => user.Id, WhereOperator.In, sampleIds)
    .OrderBy(user => user.Name));
await ShowRowsAsync("Name counts", totals);

var distinct = pipeline.Build(builder => builder.CreateSelect()
    .From("Users")
    .Select("Name")
    .Distinct()
    .Where("Id", WhereOperator.In, sampleIds)
    .OrderBy("Name"));
await ShowRowsAsync("Distinct names (string builder)", distinct);

var delete = pipeline.Build(builder => builder.CreateDelete<User>()
    .Where(user => user.Id, WhereOperator.Equal, alan.Id));
Console.WriteLine($"Deleted rows: {await ExecuteAsync(delete)}");
return;

async Task<int> ExecuteAsync(IBuiltQuery query)
{
    WriteSql(query.ToString(formatted: true, inlineParameters: true));

    return await connection.ExecuteAsync(query.Sql, Parameters(query));
}

async Task ShowRowsAsync(string title, IBuiltQuery query)
{
    Console.WriteLine($"\n{title}:");
    WriteSql(query.ToString(formatted: true, inlineParameters: true));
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
