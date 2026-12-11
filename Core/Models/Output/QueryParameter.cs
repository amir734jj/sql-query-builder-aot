// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Models.Output;

using SqlQueryBuilderAot.Interfaces.Output;

/// <summary>Represents a normalized named database parameter.</summary>
internal sealed record QueryParameter : IQueryParameter
{
    /// <summary>Initializes a new instance of the <see cref="QueryParameter"/> class.</summary>
    /// <param name="name">The parameter name.</param>
    /// <param name="value">The provider-ready value.</param>
    /// <param name="sqlOffset">The parameter offset in the generated SQL.</param>
    internal QueryParameter(string name, object? value, int sqlOffset)
    {
        this.Name = name;
        this.Value = Normalize(value);
        this.SqlOffset = sqlOffset;
    }

    /// <inheritdoc />
    public string Name { get; }

    /// <inheritdoc />
    public object Value { get; }

    /// <summary>Gets the parameter offset in the generated SQL.</summary>
    internal int SqlOffset { get; }

    private static object Normalize(object? value)
    {
        return value switch
        {
            null => DBNull.Value,
            Enum enumValue => Convert.ChangeType(enumValue, Enum.GetUnderlyingType(enumValue.GetType())),
            _ => value,
        };
    }
}
