// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Models.Expressions;

/// <summary>Represents parameterized JSON values and immutable, composable path updates.</summary>
internal abstract record JsonExpression
{
    /// <summary>A serialized JSON document, or SQL NULL.</summary>
    /// <param name="Text">The serialized JSON text.</param>
    internal sealed record Document(string? Text) : JsonExpression;

    /// <summary>Updates a path in a previous expression or the original column.</summary>
    /// <param name="Source">The previous update, or null to read the original column.</param>
    /// <param name="Path">The portable JSON path.</param>
    /// <param name="Text">The serialized JSON value; JSON null is the string "null".</param>
    internal sealed record SetPath(JsonExpression? Source, string Path, string Text) : JsonExpression;
}
