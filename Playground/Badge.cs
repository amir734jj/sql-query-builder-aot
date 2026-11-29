// This file is part of SqlQueryBuilderAot.

namespace Sample;

using System.ComponentModel.DataAnnotations.Schema;

/// <summary>
/// Represents a badge assigned to a sample user.
/// </summary>
[Table("SampleBadges")]
public sealed class Badge
{
    /// <summary>
    /// Gets or sets the badge identifier.
    /// </summary>
    public int Id { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the user who owns the badge.
    /// </summary>
    public int UserId { get; set; }

    /// <summary>
    /// Gets or sets the badge label.
    /// </summary>
    public string Label { get; set; } = string.Empty;
}