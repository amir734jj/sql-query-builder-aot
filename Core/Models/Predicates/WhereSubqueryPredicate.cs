// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Models.Predicates;

using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Models.Schema;
using SqlQueryBuilderAot.States.Queries;

/// <summary>Gets or sets the WhereSubqueryPredicate value.</summary>
/// <param name="Column">The column value.</param>
/// <param name="Keyword">The keyword value.</param>
/// <param name="Query">The query value.</param>
/// <param name="Correlated">The correlated value.</param>
internal sealed record WhereSubqueryPredicate(ColumnReference Column, string Keyword, QueryState Query, bool Correlated = false) : WherePredicate;
