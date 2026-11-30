// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Interfaces.Dialects;

using SqlQueryBuilderAot.Enums;

/// <summary>
/// Allows a dialect to reject unsupported join types.
/// </summary>
public interface IJoinTypeDialect : ISqlDialect
{
    /// <summary>
    /// Returns whether the dialect supports the specified join type, for example <c>FULL JOIN</c>.
    /// </summary>
    /// <param name="joinType">The join type to check.</param>
    /// <returns>Whether the join type is supported.</returns>
    bool SupportsJoin(JoinType joinType);
}
