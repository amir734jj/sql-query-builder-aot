// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Interfaces.Dialects;

using System.Text;
using SqlQueryBuilderAot.Enums;

/// <summary>Provides dialect-specific SQL for portable arithmetic projections.</summary>
public interface IArithmeticProjectionDialect : ISqlDialect
{
    /// <summary>
    /// Gets a value indicating whether DateTimeOffset date parts and arithmetic preserve
    /// their instant by converting operands to UTC.
    /// </summary>
    bool SupportsDateTimeOffsetArithmetic { get; }

    /// <summary>Gets whether the dialect supports a portable binary arithmetic operator.</summary>
    /// <param name="operatorText">The binary operator (+, -, *, /, %, or DIV).</param>
    /// <returns><see langword="true"/> when the operator is supported.</returns>
    bool SupportsArithmeticBinaryOperator(string operatorText);

    /// <summary>Gets whether the dialect supports a portable unary arithmetic operator.</summary>
    /// <param name="operatorText">The unary operator (-).</param>
    /// <returns><see langword="true"/> when the operator is supported.</returns>
    bool SupportsArithmeticUnaryOperator(string operatorText);

    /// <summary>Returns dialect SQL for a portable arithmetic operator.</summary>
    /// <param name="operatorText">The portable operator.</param>
    /// <returns>The SQL operator.</returns>
    string GetArithmeticBinaryOperator(string operatorText) => operatorText == "DIV" ? "/" : operatorText;

    /// <summary>Returns the dialect SQL type used for an arithmetic cast.</summary>
    /// <param name="type">The portable column type.</param>
    /// <returns>The SQL type used by the cast.</returns>
    string GetArithmeticCastType(ColumnType type);

    /// <summary>Appends a portable arithmetic function using already-ordered argument renderers.</summary>
    /// <param name="sql">The SQL destination.</param>
    /// <param name="function">The portable function name.</param>
    /// <param name="appendArguments">Callbacks that append each function argument.</param>
    void AppendArithmeticFunction(StringBuilder sql, string function, IReadOnlyList<Action> appendArguments);
}
