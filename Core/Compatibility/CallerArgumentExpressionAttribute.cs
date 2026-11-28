// This file is part of SqlQueryBuilderAot.

// ReSharper disable once CheckNamespace
namespace System.Runtime.CompilerServices;

/// <summary>Gets or sets the CallerArgumentExpressionAttribute value.</summary>
/// <param name="parameterName">The parameter name whose expression is reported.</param>
[AttributeUsage(AttributeTargets.Parameter, Inherited = false)]
internal sealed class CallerArgumentExpressionAttribute(string parameterName) : Attribute
{
    /// <summary>Gets the ParameterName value.</summary>
    public string ParameterName { get; } = parameterName;
}
