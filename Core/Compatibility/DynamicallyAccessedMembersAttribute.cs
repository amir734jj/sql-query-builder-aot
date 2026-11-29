// This file is part of SqlQueryBuilderAot.

namespace System.Diagnostics.CodeAnalysis;

/// <summary>Provides the trimming annotation missing from .NET Standard 2.1.</summary>
/// <remarks>The namespace must match the framework attribute for the linker to recognize it.</remarks>
/// <param name="memberTypes">The member types that must be preserved.</param>
[AttributeUsage(
    AttributeTargets.Field | AttributeTargets.ReturnValue | AttributeTargets.GenericParameter
        | AttributeTargets.Parameter | AttributeTargets.Property | AttributeTargets.Method
        | AttributeTargets.Class | AttributeTargets.Interface | AttributeTargets.Struct,
    Inherited = false)]
internal sealed class DynamicallyAccessedMembersAttribute(DynamicallyAccessedMemberTypes memberTypes) : Attribute
{
    /// <summary>Gets the MemberTypes value.</summary>
    public DynamicallyAccessedMemberTypes MemberTypes { get; } = memberTypes;
}
