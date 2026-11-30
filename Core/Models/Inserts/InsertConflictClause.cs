// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Models.Inserts;

/// <summary>Stores a conflict target and its selected action.</summary>
/// <param name="Columns">The conflict target, or null for duplicate-key updates.</param>
/// <param name="Action">The conflict action.</param>
/// <param name="Assignments">The update assignments in SQL order.</param>
internal sealed record InsertConflictClause(string[]? Columns, InsertConflictAction Action, InsertUpdateAssignment[] Assignments);
