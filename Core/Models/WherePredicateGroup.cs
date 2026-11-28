// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Models;

using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.States;

/// <summary>Gets or sets the WherePredicateGroup value.</summary>
/// <param name="Terms">The terms value.</param>
internal sealed record WherePredicateGroup(WhereTerm[] Terms) : WherePredicate;
