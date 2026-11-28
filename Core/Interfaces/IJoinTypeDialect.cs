using SqlQueryBuilderAot.Enums;

namespace SqlQueryBuilderAot.Interfaces;

/// <summary>
/// Allows a dialect to reject unsupported join types.
/// </summary>
public interface IJoinTypeDialect : ISqlDialect
{
    /// <summary>
    /// Returns whether the dialect supports the specified join type, for example <c>FULL JOIN</c>.
    /// </summary>
    bool SupportsJoin(JoinType joinType);
}
