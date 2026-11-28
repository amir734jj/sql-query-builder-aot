// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Models;

using SqlQueryBuilderAot.Interfaces;
using SqlQueryBuilderAot.Rendering;

/// <summary>Gets or sets the QueryParameter value.</summary>
/// <param name="Name">The name value.</param>
/// <param name="Value">The value value.</param>
/// <param name="SqlOffset">The sql offset value.</param>
internal sealed record QueryParameter(string Name, object Value, int SqlOffset) : IQueryParameter;
