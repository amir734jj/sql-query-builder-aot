// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Interfaces.Output;

/// <summary>
/// A named value used by a parameterized query.
/// </summary>
public interface IQueryParameter
{
    /// <summary>
    /// Gets the parameter name, including its SQL marker, for example <c>@p0</c>.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Gets the value to pass to the database provider.
    /// </summary>
    object Value { get; }
}
