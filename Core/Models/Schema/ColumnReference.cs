// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Models.Schema;

using SqlQueryBuilderAot.Enums;

/// <summary>Gets or sets the ColumnReference value.</summary>
/// <param name="Name">The name value.</param>
/// <param name="Alias">The alias value.</param>
/// <param name="ProjectionSource">The projection source value.</param>
internal sealed record ColumnReference(string Name, string? Alias = null, Type? ProjectionSource = null);
