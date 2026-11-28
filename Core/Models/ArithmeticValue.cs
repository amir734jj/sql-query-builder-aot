// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Models;

using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.States;

/// <summary>Gets or sets the ArithmeticValue value.</summary>
/// <param name="Value">The value value.</param>
internal sealed record ArithmeticValue(object? Value) : ArithmeticExpression;
