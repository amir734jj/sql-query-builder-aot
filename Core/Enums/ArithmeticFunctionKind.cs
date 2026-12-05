// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Enums;

/// <summary>Identifies arithmetic functions eligible for conservative predicate deduplication.</summary>
internal enum ArithmeticFunctionKind
{
    /// <summary>A function that is not eligible for deduplication.</summary>
    Other,

    /// <summary>A string containment predicate.</summary>
    StringContains,

    /// <summary>A string prefix predicate.</summary>
    StringStartsWith,

    /// <summary>A string suffix predicate.</summary>
    StringEndsWith,

    /// <summary>A string replacement function.</summary>
    StringReplace,

    /// <summary>The floor function.</summary>
    Floor,

    /// <summary>The ceiling function.</summary>
    Ceiling,

    /// <summary>The truncation function.</summary>
    Truncate,
}
