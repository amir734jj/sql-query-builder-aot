// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Models.Inserts;

/// <summary>Identifies the selected conflict action.</summary>
internal enum InsertConflictAction
{
    /// <summary>No action has been selected yet.</summary>
    Pending,

    /// <summary>Skip the conflicting row.</summary>
    Nothing,

    /// <summary>Update the conflicting row.</summary>
    Update,
}
