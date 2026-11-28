// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Compatibility;

/// <summary>Gets or sets the DynamicallyAccessedMembersAttribute value.</summary>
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
