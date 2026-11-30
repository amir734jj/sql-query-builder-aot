// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Models.Expressions;

using SqlQueryBuilderAot.Enums;

/// <summary>Gets or sets the ArithmeticValue value.</summary>
/// <param name="Value">The value value.</param>
internal sealed record ArithmeticValue(object? Value) : ArithmeticExpression;
