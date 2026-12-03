// This file is part of SqlQueryBuilderAot.

namespace Core.Tests.Models;

using System.ComponentModel.DataAnnotations.Schema;

/// <summary>Maps daily sales rows for consecutive-date join tests.</summary>
[Table("DailySales")]
public sealed class DailySalesJoinRow
{
    /// <summary>Gets or sets the event date.</summary>
    [Column("event_date")]
    public DateTime EventDate { get; set; }

    /// <summary>Gets or sets the sales amount.</summary>
    public int Sales { get; set; }
}
