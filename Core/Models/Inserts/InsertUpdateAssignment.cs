// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Models.Inserts;

/// <summary>Stores an explicit value or a reference to the incoming column.</summary>
/// <param name="Column">The destination column.</param>
/// <param name="Value">The explicit value.</param>
/// <param name="FromInserted">Whether to use the incoming column instead of a parameter.</param>
internal sealed record InsertUpdateAssignment(string Column, object? Value, bool FromInserted);
