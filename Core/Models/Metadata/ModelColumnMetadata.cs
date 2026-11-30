// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Models.Metadata;

using System.Collections.Concurrent;

/// <summary>Gets or sets the ModelColumnMetadata value.</summary>
/// <param name="Name">The name value.</param>
/// <param name="NotMapped">The not mapped value.</param>
internal sealed record ModelColumnMetadata(string Name, bool NotMapped);
