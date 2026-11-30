// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Models.Predicates;

using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Models.Schema;

/// <summary>Gets or sets the WhereColumnsPredicate value.</summary>
/// <param name="Left">The left value.</param>
/// <param name="Keyword">The keyword value.</param>
/// <param name="Right">The right value.</param>
internal sealed record WhereColumnsPredicate(ColumnReference Left, string Keyword, ColumnReference Right) : WherePredicate;
