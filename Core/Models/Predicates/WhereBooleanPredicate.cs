// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Models.Predicates;

/// <summary>Represents a predicate proven to be constantly true or false.</summary>
/// <param name="Value">The constant truth value.</param>
internal sealed record WhereBooleanPredicate(bool Value) : WherePredicate;
