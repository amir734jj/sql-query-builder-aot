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

    /// <summary>Gets a value indicating whether this function renders a boolean expression.</summary>
    internal bool IsBoolean => this.Name is
        "STR_CONTAINS" or "STR_STARTS_WITH" or "STR_ENDS_WITH"
        or "STR_CONTAINS_ORDINAL_IGNORE_CASE" or "STR_STARTS_WITH_ORDINAL_IGNORE_CASE"
        or "STR_ENDS_WITH_ORDINAL_IGNORE_CASE" or "STR_IS_NULL_OR_EMPTY" or "STR_IS_NULL_OR_WHITESPACE"
        or "STR_LIKE" or "STR_EQUALS" or "STR_EQUALS_ORDINAL_IGNORE_CASE"
        or "STR_EQUALS_NULL_SAFE" or "STR_EQUALS_NULL_SAFE_ORDINAL_IGNORE_CASE";
}
