// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Models;

using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.States;

/// <summary>Gets or sets the ArithmeticUnary value.</summary>
/// <param name="Operator">The operator value.</param>
/// <param name="Operand">The operand value.</param>
internal sealed record ArithmeticUnary(string Operator, ArithmeticExpression Operand) : ArithmeticExpression;
