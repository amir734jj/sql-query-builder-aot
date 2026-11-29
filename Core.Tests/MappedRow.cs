// This file is part of SqlQueryBuilderAot.

namespace Core.Tests;

using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.Data.Sqlite;
using SqlQueryBuilderAot;
using SqlQueryBuilderAot.Caching.Metadata;
using SqlQueryBuilderAot.Caching.Query;
using SqlQueryBuilderAot.Dialects;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces;

/// <summary>Gets or sets the MappedRow value.</summary>
[Table("mapped\"rows")]
public sealed class MappedRow
{
    /// <summary>Gets or sets the Id value.</summary>
    [Column("row_id")]
    public int Id { get; set; }

    /// <summary>Gets or sets the Name value.</summary>
    [Column("display\"name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the Ignored value.</summary>
    [NotMapped]
    public string Ignored { get; set; } = string.Empty;
}
