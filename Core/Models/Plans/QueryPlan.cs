// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Models.Plans;

/// <summary>
/// An immutable, dialect-neutral statement description produced by a fluent builder.
/// Pass this value to <see cref="Rendering.Plans.SqlQueryRenderer"/>.
/// Optimizers preserve this contract by returning new plans rather than mutating an input.
/// </summary>
public abstract record QueryPlan
{
    /// <summary>Initializes a new instance of the <see cref="QueryPlan"/> class.</summary>
    /// <param name="kind">The statement kind.</param>
    private protected QueryPlan(QueryPlanKind kind)
    {
        this.Kind = kind;
    }

    /// <summary>Gets the statement kind.</summary>
    public QueryPlanKind Kind { get; }
}
