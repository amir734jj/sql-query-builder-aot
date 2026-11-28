using System.Text;

namespace ConsoleApp;

public sealed class SqliteSelectQueryBuilder
{
    private readonly List<string> _columns = [];
    private readonly List<(string Column, string Value)> _conditions = [];
    private string? _table;

    public SqliteSelectQueryBuilder Select(params string[] columns)
    {
        ArgumentNullException.ThrowIfNull(columns);
        if (columns.Length == 0)
        {
            throw new ArgumentException("At least one column is required.", nameof(columns));
        }

        _columns.AddRange(columns);
        return this;
    }

    public SqliteSelectQueryBuilder From(string table)
    {
        _table = table;
        return this;
    }

    public SqliteSelectQueryBuilder WhereEquals(string column, string value)
    {
        _conditions.Add((column, value));
        return this;
    }

    public SqliteBuiltQuery Build()
    {
        if (_table is null)
        {
            throw new InvalidOperationException("A table must be specified.");
        }

        if (_columns.Count == 0)
        {
            throw new InvalidOperationException("At least one column must be specified.");
        }

        var sql = new StringBuilder("SELECT ");
        sql.AppendJoin(", ", _columns.Select(QuoteIdentifier));
        sql.Append(" FROM ").Append(QuoteIdentifier(_table));

        var parameters = new List<SqliteQueryParameter>(_conditions.Count);
        for (var index = 0; index < _conditions.Count; index++)
        {
            var (column, value) = _conditions[index];
            sql.Append(index == 0 ? " WHERE " : " AND ")
                .Append(QuoteIdentifier(column))
                .Append(" = @p")
                .Append(index);
            parameters.Add(new SqliteQueryParameter($"@p{index}", value));
        }

        return new SqliteBuiltQuery(sql.ToString(), parameters);
    }

    private static string QuoteIdentifier(string identifier)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(identifier);
        return $"\"{identifier.Replace("\"", "\"\"")}\"";
    }
}

public sealed record SqliteBuiltQuery(
    string Sql,
    IReadOnlyList<SqliteQueryParameter> Parameters);

public sealed record SqliteQueryParameter(string Name, string Value);