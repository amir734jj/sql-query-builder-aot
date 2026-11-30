// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Models.Predicates;

/// <summary>Negates a complete predicate using SQL three-valued logic.</summary>
/// <param name="Predicate">The predicate to negate.</param>
internal sealed record WhereNegatedPredicate(WherePredicate Predicate) : WherePredicate;
