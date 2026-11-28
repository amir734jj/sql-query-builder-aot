// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Models;

using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.States;

/// <summary>Gets or sets the ArithmeticFunction value.</summary>
/// <param name="Name">The name value.</param>
/// <param name="Operand">The operand value.</param>
internal sealed record ArithmeticFunction(string Name, ArithmeticExpression Operand) : ArithmeticExpression;
