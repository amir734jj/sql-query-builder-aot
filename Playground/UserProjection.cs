// This file is part of SqlQueryBuilderAot.

namespace Playground;

/// <summary>
/// Represents a sample projection of a user's name and incremented identifier.
/// </summary>
public sealed class UserProjection
{
    /// <summary>
    /// Gets or sets the projected user name.
    /// </summary>
    public string Taha { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the incremented user identifier.
    /// </summary>
    public int NextId { get; set; }
}
