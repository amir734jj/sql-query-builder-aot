// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Models.Predicates;

using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.States.Queries;

/// <summary>Gets or sets the WhereExistsPredicate value.</summary>
/// <param name="Query">The query value.</param>
/// <param name="Negated">The negated value.</param>
/// <param name="Correlated">The correlated value.</param>
internal sealed record WhereExistsPredicate(QueryState Query, bool Negated, bool Correlated) : WherePredicate;
