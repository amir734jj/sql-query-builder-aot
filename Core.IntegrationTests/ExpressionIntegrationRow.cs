// This file is part of SqlQueryBuilderAot.

namespace Core.IntegrationTests;

/// <summary>Provides scalar types used by expression execution tests.</summary>
public sealed class ExpressionIntegrationRow
{
    /// <summary>Gets or sets the identifier.</summary>
    public int Id { get; set; }

    /// <summary>Gets or sets the nullable score.</summary>
    public int? Score { get; set; }

    /// <summary>Gets or sets a value indicating whether the row is active.</summary>
    public bool Active { get; set; }

    /// <summary>Gets or sets the decimal amount.</summary>
    public decimal Price { get; set; }

    /// <summary>Gets or sets the floating-point amount.</summary>
    public double Number { get; set; }

    /// <summary>Gets or sets signed 32-bit flags.</summary>
    public int Flags { get; set; }

    /// <summary>Gets or sets signed 64-bit flags.</summary>
    public long WideFlags { get; set; }

    /// <summary>Gets or sets the text value.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the timestamp.</summary>
    public DateTime CreatedAt { get; set; }
}
