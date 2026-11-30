// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Models.Predicates;

using SqlQueryBuilderAot.Models.Expressions;

/// <summary>Compares two translated scalar expressions.</summary>
/// <param name="Left">The left operand.</param>
/// <param name="Keyword">The comparison operator.</param>
/// <param name="Right">The right operand.</param>
internal sealed record WhereExpressionComparison(ArithmeticExpression Left, string Keyword, ArithmeticExpression Right) : WherePredicate;
