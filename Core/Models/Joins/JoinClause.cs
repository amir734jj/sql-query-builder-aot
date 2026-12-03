// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Models.Joins;

using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Models.Predicates;
using SqlQueryBuilderAot.Models.Schema;
using SqlQueryBuilderAot.States.Queries;

/// <summary>Gets or sets the JoinClause value.</summary>
/// <param name="Keyword">The keyword value.</param>
/// <param name="Table">The table value.</param>
/// <param name="Alias">The alias value.</param>
/// <param name="Left">The left value.</param>
/// <param name="Right">The right value.</param>
/// <param name="Exclusion">The exclusion value.</param>
/// <param name="Source">The source value.</param>
/// <param name="On">An optional full join predicate.</param>
internal sealed record JoinClause(
    string Keyword,
    TableName Table,
    string Alias,
    ColumnReference? Left,
    ColumnReference? Right,
    WherePredicate? Exclusion = null,
    QueryState? Source = null,
    WherePredicate? On = null);
