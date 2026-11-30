// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Models;

using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.States;

/// <summary>Gets or sets the ArithmeticFunction value.</summary>
/// <param name="Name">The name value.</param>
/// <param name="Arguments">The function arguments.</param>
internal sealed record ArithmeticFunction(string Name, ArithmeticExpression[] Arguments) : ArithmeticExpression
{
    /// <summary>Initializes a new instance of the <see cref="ArithmeticFunction"/> class.</summary>
    /// <param name="name">The function name.</param>
    /// <param name="operand">The function operand.</param>
    internal ArithmeticFunction(string name, ArithmeticExpression operand)
        : this(name, [operand])
    {
    }
}
