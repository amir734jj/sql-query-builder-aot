// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Models;

using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.States;

/// <summary>Gets or sets the WhereTerm value.</summary>
/// <param name="IsOr">The is or value.</param>
/// <param name="Predicate">The predicate value.</param>
internal sealed record WhereTerm(bool IsOr, WherePredicate Predicate);
