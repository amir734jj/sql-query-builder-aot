// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Models.Expressions;

using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Models.Schema;

/// <summary>Gets or sets the ArithmeticColumn value.</summary>
/// <param name="Column">The column value.</param>
internal sealed record ArithmeticColumn(ColumnReference Column) : ArithmeticExpression;
