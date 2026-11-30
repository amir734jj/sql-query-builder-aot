// This file is part of SqlQueryBuilderAot.

namespace System.Diagnostics.CodeAnalysis;

/// <summary>Provides the dependency annotation missing from .NET Standard 2.1.</summary>
/// <remarks>The namespace must match the framework attribute for the linker to recognize it.</remarks>
/// <param name="memberSignature">The signature of the member to preserve.</param>
/// <param name="type">The type declaring the member.</param>
[AttributeUsage(AttributeTargets.Constructor | AttributeTargets.Field | AttributeTargets.Method, AllowMultiple = true, Inherited = false)]
internal sealed class DynamicDependencyAttribute(string memberSignature, Type type) : Attribute
{
    /// <summary>Gets the signature of the member to preserve.</summary>
    public string MemberSignature { get; } = memberSignature;

    /// <summary>Gets the type declaring the member.</summary>
    public Type Type { get; } = type;
}
