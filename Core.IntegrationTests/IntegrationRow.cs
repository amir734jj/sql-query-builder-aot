// This file is part of SqlQueryBuilderAot.

namespace Core.IntegrationTests;

/// <summary>Represents a row used by database integration tests.</summary>
public sealed class IntegrationRow
{
    /// <summary>Gets or sets the row identifier.</summary>
    public int Id { get; set; }

    /// <summary>Gets or sets the row name.</summary>
    public string Name { get; set; } = string.Empty;
}
