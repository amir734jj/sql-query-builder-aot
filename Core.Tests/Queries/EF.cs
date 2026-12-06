// This file is part of SqlQueryBuilderAot.
#pragma warning disable SA1402

namespace Microsoft.EntityFrameworkCore;

/// <summary>Exposes the EF-style database function receiver.</summary>
internal static class EF
{
    /// <summary>Gets the database function receiver.</summary>
    internal static DbFunctions Functions { get; } = new();
}

/// <summary>Provides expression-only stand-ins for EF Core's Like extension methods.</summary>
internal static class DbFunctionsExtensions
{
    /// <summary>Creates a Like call for expression translation tests.</summary>
    /// <param name="dbFunctions">The database function receiver.</param>
    /// <param name="matchExpression">The value being matched.</param>
    /// <param name="pattern">The pattern.</param>
    /// <returns>This method is never executed by the tests.</returns>
    public static bool Like(this DbFunctions dbFunctions, string matchExpression, string pattern) =>
        throw new NotSupportedException("This method is intended for expression-tree translation tests.");

    /// <summary>Creates an escaped Like call for expression translation tests.</summary>
    /// <param name="dbFunctions">The database function receiver.</param>
    /// <param name="matchExpression">The value being matched.</param>
    /// <param name="pattern">The pattern.</param>
    /// <param name="escapeCharacter">The escape character.</param>
    /// <returns>This method is never executed by the tests.</returns>
    public static bool Like(this DbFunctions dbFunctions, string matchExpression, string pattern, string escapeCharacter) =>
        throw new NotSupportedException("This method is intended for expression-tree translation tests.");
}

/// <summary>Provides the receiver type used by EF Core's Like expression calls.</summary>
internal sealed class DbFunctions
{
}
