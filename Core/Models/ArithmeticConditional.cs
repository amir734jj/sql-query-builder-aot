// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Models;

using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.States;

/// <summary>Gets or sets the ArithmeticConditional value.</summary>
/// <param name="Test">The test value.</param>
/// <param name="IfTrue">The if true value.</param>
/// <param name="IfFalse">The if false value.</param>
internal sealed record ArithmeticConditional(ArithmeticExpression Test, ArithmeticExpression IfTrue, ArithmeticExpression IfFalse) : ArithmeticExpression;
