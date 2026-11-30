// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Models.Expressions;

using SqlQueryBuilderAot.Enums;

/// <summary>Gets or sets the ArithmeticCoalesce value.</summary>
/// <param name="Left">The left value.</param>
/// <param name="Right">The right value.</param>
internal sealed record ArithmeticCoalesce(ArithmeticExpression Left, ArithmeticExpression Right) : ArithmeticExpression;
