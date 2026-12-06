// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Models.Predicates;

using SqlQueryBuilderAot.Models.Expressions;

/// <summary>Represents an explicitly supplied SQL WHERE fragment.</summary>
/// <param name="Fragment">The SQL fragment and its parameter values.</param>
internal sealed record WhereRawPredicate(RawSqlFragment Fragment) : WherePredicate;
