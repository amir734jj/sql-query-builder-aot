// This file is part of SqlQueryBuilderAot.

namespace Playground;

using System.ComponentModel.DataAnnotations.Schema;

/// <summary>Associates a user with a badge.</summary>
[Table("UserBadges")]
public sealed class UserBadge
{
    /// <summary>Gets or sets the user identifier.</summary>
    public int UserId { get; set; }

    /// <summary>Gets or sets the badge identifier.</summary>
    public int BadgeId { get; set; }
}
