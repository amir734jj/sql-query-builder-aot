// This file is part of SqlQueryBuilderAot.

namespace System.Diagnostics.CodeAnalysis;

/// <summary>Gets or sets the DynamicallyAccessedMemberTypes value.</summary>
[Flags]
internal enum DynamicallyAccessedMemberTypes
{
    /// <summary>
    /// No members need to be preserved.
    /// </summary>
    None = 0,

    /// <summary>
    /// Public properties must be preserved.
    /// </summary>
    PublicProperties = 0x0200,
}
