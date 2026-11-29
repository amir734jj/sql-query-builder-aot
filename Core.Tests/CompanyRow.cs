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

/// <summary>Gets or sets the CompanyRow value.</summary>
[Table("Companies")]
public sealed class CompanyRow
{
    /// <summary>Gets or sets the Id value.</summary>
    public int Id { get; set; }

    /// <summary>Gets or sets the Name value.</summary>
    public string Name { get; set; } = string.Empty;
}
