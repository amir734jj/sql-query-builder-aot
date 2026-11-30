// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Models.Expressions;

using SqlQueryBuilderAot.Enums;

/// <summary>Gets or sets the ArithmeticBinary value.</summary>
/// <param name="Operator">The operator value.</param>
/// <param name="Left">The left value.</param>
/// <param name="Right">The right value.</param>
internal sealed record ArithmeticBinary(string Operator, ArithmeticExpression Left, ArithmeticExpression Right) : ArithmeticExpression;
