// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.States.Queries;

/// <summary>One common table expression attached to a SELECT query.</summary>
/// <param name="Name">The CTE name.</param>
/// <param name="Query">The query defining the CTE.</param>
/// <param name="Recursive">Whether to emit WITH RECURSIVE.</param>
internal sealed record CteClause(string Name, QueryState Query, bool Recursive);
