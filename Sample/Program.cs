using SqlQueryBuilderAot;
using Dapper;
using Microsoft.Data.Sqlite;

var dialect = new SqliteDialect();
var cache = new InMemoryQueryCache();
var queries = new SelectQueryBuilder(dialect, cache);
using var connection = new SqliteConnection("Data Source=users.db");
connection.Open();

var createTable = queries.CreateTable<User>()
    .Column(user => user.Name, ColumnType.Text, nullable: false)
    .PrimaryKey(user => user.Id)
    .IfNotExists()
    .Build();
connection.Execute(createTable.Sql);

var addedUser = await connection.QuerySingleAsync<User>(
    "INSERT INTO Users (Name) VALUES (@Name) RETURNING Id, Name",
    new { Name = "Ada Lovelace" });

Console.WriteLine($"Saved user {addedUser.Id}: {addedUser.Name}");

var query = queries.CreateSelect<User>()
    .Select(user => user.Id, user => user.Name)
    .Where(user => user.Name, WhereOperator.Equal, addedUser.Name)
    .OrderBy(user => user.Id)
    .Build();

Console.WriteLine(query.ToString());

await using var command = connection.CreateCommand();
command.CommandText = query.Sql;
foreach (var parameter in query.Parameters)
{
    command.Parameters.AddWithValue(parameter.Name, parameter.Value);
}

await using var reader = await command.ExecuteReaderAsync();
while (await reader.ReadAsync())
{
    var user = new User
    {
        Id = reader.GetInt32(0),
        Name = reader.GetString(1)
    };

    Console.WriteLine(user.Name);
}
