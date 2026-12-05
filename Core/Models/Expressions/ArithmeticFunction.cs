// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Models.Expressions;

using SqlQueryBuilderAot.Enums;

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

    /// <summary>Gets the function kind used for conservative predicate deduplication.</summary>
    internal ArithmeticFunctionKind Kind => this.Name switch
    {
        "STR_CONTAINS" => ArithmeticFunctionKind.StringContains,
        "STR_STARTS_WITH" => ArithmeticFunctionKind.StringStartsWith,
        "STR_ENDS_WITH" => ArithmeticFunctionKind.StringEndsWith,
        "STR_REPLACE" => ArithmeticFunctionKind.StringReplace,
        "NUM_FLOOR" => ArithmeticFunctionKind.Floor,
        "NUM_CEILING" => ArithmeticFunctionKind.Ceiling,
        "NUM_TRUNCATE" => ArithmeticFunctionKind.Truncate,
        _ => ArithmeticFunctionKind.Other,
    };
}
