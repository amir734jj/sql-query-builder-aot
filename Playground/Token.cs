// This file is part of SqlQueryBuilderAot.

namespace Playground;

using System.ComponentModel.DataAnnotations.Schema;

/// <summary>Represents a token belonging to one user.</summary>
[Table("Tokens")]
public sealed class Token
{
    /// <summary>Gets or sets the token identifier.</summary>
    public int Id { get; set; }

    /// <summary>Gets or sets the owning user identifier.</summary>
    public int UserId { get; set; }

    /// <summary>Gets or sets the token value.</summary>
    public string Value { get; set; } = string.Empty;

    /// <summary>Gets or sets the owning user.</summary>
    [NotMapped]
    public User? User { get; set; }
}