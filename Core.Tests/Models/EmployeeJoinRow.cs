// This file is part of SqlQueryBuilderAot.

namespace Core.Tests.Models;

using System.ComponentModel.DataAnnotations.Schema;

/// <summary>Maps the employee table for self-join tests.</summary>
[Table("Employees")]
public sealed class EmployeeJoinRow
{
    /// <summary>Gets or sets the employee identifier.</summary>
    [Column("employee_id")]
    public int Id { get; set; }

    /// <summary>Gets or sets the employee name.</summary>
    [Column("name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the manager identifier.</summary>
    [Column("manager_id")]
    public int? ManagerId { get; set; }
}
