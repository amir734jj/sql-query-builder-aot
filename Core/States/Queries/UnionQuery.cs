// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.States.Queries;

/// <summary>One SELECT branch in a UNION query.</summary>
/// <param name="Query">The branch query.</param>
/// <param name="All">Whether to preserve duplicate rows.</param>
internal sealed record UnionQuery(QueryState Query, bool All);
