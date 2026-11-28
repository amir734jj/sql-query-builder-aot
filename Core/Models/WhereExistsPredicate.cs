// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Models;

using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.States;

/// <summary>Gets or sets the WhereExistsPredicate value.</summary>
/// <param name="Query">The query value.</param>
/// <param name="Negated">The negated value.</param>
/// <param name="Correlated">The correlated value.</param>
internal sealed record WhereExistsPredicate(QueryState Query, bool Negated, bool Correlated) : WherePredicate;
