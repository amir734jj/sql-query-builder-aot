// This file is part of SqlQueryBuilderAot.

namespace Sample;

using System.ComponentModel.DataAnnotations.Schema;

/// <summary>
/// Represents a user stored by the sample.
/// </summary>
[Table("Users")]
public class User
{
    /// <summary>
    /// Gets or sets the user identifier.
    /// </summary>
    public int Id { get; set; }

    /// <summary>
    /// Gets or sets the user's name.
    /// </summary>
    public string Name { get; set; } = string.Empty;
}