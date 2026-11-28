using ConsoleApp;
using Dapper;
using Microsoft.Data.Sqlite;

using var connection = new SqliteConnection("Data Source=users.db");
connection.Open();

connection.Execute(
    """
    CREATE TABLE IF NOT EXISTS Users (
        Id INTEGER PRIMARY KEY,
        Name TEXT NOT NULL
    )
    """);

var addedUser = await connection.QuerySingleAsync<User>(
    "INSERT INTO Users (Name) VALUES (@Name) RETURNING Id, Name",
    new { Name = "Ada Lovelace" });

Console.WriteLine($"Saved user {addedUser.Id}: {addedUser.Name}");

var query = new SqliteSelectQueryBuilder()
    .Select("Id", "Name")
    .From("Users")
    .WhereEquals("Name", addedUser.Name)
    .Build();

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
