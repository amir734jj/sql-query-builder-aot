// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Models.Joins;

/// <summary>A typed expression shape for the two models participating in a join. It is not a result row.</summary>
/// <typeparam name="TLeft">The source model of the join.</typeparam>
/// <typeparam name="TRight">The newly joined model.</typeparam>
public sealed class JoinedRow<TLeft, TRight>
{
    private JoinedRow()
    {
    }

    /// <summary>Gets the source model of the join.</summary>
    public TLeft Left { get; } = default!;

    /// <summary>Gets the newly joined model.</summary>
    public TRight Right { get; } = default!;
}
