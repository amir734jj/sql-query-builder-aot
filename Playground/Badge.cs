// This file is part of SqlQueryBuilderAot.

namespace Playground;

using System.ComponentModel.DataAnnotations.Schema;

/// <summary>
/// Represents a badge that can be assigned to multiple users.
/// </summary>
[Table("SampleBadges")]
public sealed class Badge
{
    /// <summary>
    /// Gets or sets the badge identifier.
    /// </summary>
    public int Id { get; set; }

    /// <summary>
    /// Gets or sets the badge label.
    /// </summary>
    public string Label { get; set; } = string.Empty;

    /// <summary>Gets or sets the users assigned this badge.</summary>
    [NotMapped]
    public List<User> Users { get; set; } = [];
}