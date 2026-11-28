// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Models;

using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.States;

/// <summary>Gets or sets the ArithmeticColumn value.</summary>
/// <param name="Column">The column value.</param>
internal sealed record ArithmeticColumn(ColumnReference Column) : ArithmeticExpression;
