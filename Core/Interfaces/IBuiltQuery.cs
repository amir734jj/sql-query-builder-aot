// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Interfaces;

/// <summary>
/// A rendered SQL statement and its parameter values, ready for a database provider.
/// </summary>
public interface IBuiltQuery
{
    /// <summary>
    /// Gets the parameterized SQL, for example <c>SELECT "Id" FROM "Users" WHERE "Id" = @p0</c>.
    /// </summary>
    string Sql { get; }

    /// <summary>
    /// Gets the parameters referenced by <see cref="Sql"/>.
    /// </summary>
    IReadOnlyList<IQueryParameter> Parameters { get; }

    /// <summary>
    /// Returns a diagnostic SQL preview with substituted values; do not execute this preview.
    /// </summary>
    /// <param name="formatted">Whether to indent the preview as multiline SQL.</param>
    /// <returns>The diagnostic SQL preview.</returns>
    string ToString(bool formatted);
}
