// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Models.Schema;

using SqlQueryBuilderAot.Enums;

/// <summary>Gets or sets the ColumnDefinition value.</summary>
/// <param name="Name">The name value.</param>
/// <param name="Type">The type value.</param>
/// <param name="Nullable">The nullable value.</param>
/// <param name="Length">The length value.</param>
/// <param name="Precision">The precision value.</param>
/// <param name="Scale">The scale value.</param>
/// <param name="HasDefault">The has default value.</param>
/// <param name="DefaultValue">The default value value.</param>
internal sealed record ColumnDefinition(
    string Name,
    ColumnType Type,
    bool Nullable,
    int? Length,
    int? Precision,
    int? Scale,
    bool HasDefault = false,
    object? DefaultValue = null);
