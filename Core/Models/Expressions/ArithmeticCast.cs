// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Models.Expressions;

using SqlQueryBuilderAot.Enums;

/// <summary>Gets or sets the ArithmeticCast value.</summary>
/// <param name="Operand">The operand value.</param>
/// <param name="Type">The type value.</param>
internal sealed record ArithmeticCast(ArithmeticExpression Operand, ColumnType Type) : ArithmeticExpression;
