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

/// <summary>Gets or sets the DepartmentRow value.</summary>
[Table("Departments")]
public sealed class DepartmentRow
{
    /// <summary>Gets or sets the Id value.</summary>
    [Column("department_key")]
    public int Id { get; set; }

    /// <summary>Gets or sets the Name value.</summary>
    [Column("label")]
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the CompanyId value.</summary>
    public int CompanyId { get; set; }
}
