// This file is part of SqlQueryBuilderAot.

namespace Playground;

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

    /// <summary>Gets or sets the user's join date.</summary>
    public DateOnly JoinDate { get; set; }

    /// <summary>Gets or sets the user's tokens.</summary>
    [NotMapped]
    public List<Token> Tokens { get; set; } = [];

    /// <summary>Gets or sets the user's badges.</summary>
    [NotMapped]
    public List<Badge> Badges { get; set; } = [];
}