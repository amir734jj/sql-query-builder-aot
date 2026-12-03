// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Interfaces.Builders.Writes;

using System.Linq.Expressions;
using SqlQueryBuilderAot.Compatibility;
using SqlQueryBuilderAot.Interfaces.Output;
using SqlQueryBuilderAot.Interfaces.Plans;
using SqlQueryBuilderAot.Models.Plans;

/// <summary>Selects the action for a PostgreSQL or SQLite conflict target.</summary>
public interface IInsertConflictQueryBuilder
{
    /// <summary>Skips rows that conflict with the target, or any unique key when no target was supplied.</summary>
    /// <returns>A completed insert builder.</returns>
    IInsertReturningQueryBuilder DoNothing();

    /// <summary>Updates conflicting rows; requires a nonempty conflict target.</summary>
    /// <returns>A builder for the first update assignment.</returns>
    IUpsertSetQueryBuilder DoUpdate();
}

/// <summary>Selects the first update assignment for conflicting rows.</summary>
public interface IUpsertSetQueryBuilder
{
    /// <summary>Assigns a parameterized value to a column on conflict.</summary>
    /// <param name="column">The destination column.</param>
    /// <param name="value">The update value.</param>
    /// <returns>The update builder.</returns>
    IUpsertUpdateQueryBuilder Set(string column, object? value);

    /// <summary>Copies selected columns from the incoming INSERT row on conflict.</summary>
    /// <param name="columns">The columns, each of which must appear in the INSERT list.</param>
    /// <returns>The update builder.</returns>
    IUpsertUpdateQueryBuilder SetFromInserted(params string[] columns);
}

/// <summary>Completes an insert that updates conflicting rows.</summary>
public interface IUpsertUpdateQueryBuilder : IQueryPlanBuilder, IUpsertSetQueryBuilder
{
    /// <summary>Adds a RETURNING column list when the dialect supports it.</summary>
    /// <param name="columns">The returned columns.</param>
    /// <returns>The returning builder.</returns>
    IInsertReturningQueryBuilder Returning(params string[] columns);

    /// <summary>Renders the insert, conflict action, and parameters.</summary>
    /// <returns>The built query.</returns>
    IBuiltQuery Build();
}

/// <summary>Selects the conflict action for a mapped PostgreSQL or SQLite table.</summary>
/// <typeparam name="T">The inserted model.</typeparam>
public interface IInsertConflictQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>
{
    /// <summary>Skips conflicting rows, using any unique key when no target was supplied.</summary>
    /// <returns>A completed insert builder.</returns>
    IInsertReturningQueryBuilder<T> DoNothing();

    /// <summary>Updates conflicting rows; requires a nonempty conflict target.</summary>
    /// <returns>A builder for the first update assignment.</returns>
    IUpsertSetQueryBuilder<T> DoUpdate();
}

/// <summary>Selects the first mapped update assignment for conflicting rows.</summary>
/// <typeparam name="T">The inserted model.</typeparam>
public interface IUpsertSetQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>
{
    /// <summary>Assigns a parameterized value to a mapped column on conflict.</summary>
    /// <typeparam name="TValue">The property type.</typeparam>
    /// <param name="property">The destination property.</param>
    /// <param name="value">The update value.</param>
    /// <returns>The update builder.</returns>
    IUpsertUpdateQueryBuilder<T> Set<TValue>(Expression<Func<T, TValue>> property, TValue value);

    /// <summary>Copies selected mapped columns from the incoming INSERT row on conflict.</summary>
    /// <param name="properties">The properties, each of which must appear in the INSERT list.</param>
    /// <returns>The update builder.</returns>
    IUpsertUpdateQueryBuilder<T> SetFromInserted(params Expression<Func<T, object?>>[] properties);
}

/// <summary>Completes a mapped insert that updates conflicting rows.</summary>
/// <typeparam name="T">The inserted model.</typeparam>
public interface IUpsertUpdateQueryBuilder<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T> : IQueryPlanBuilder, IUpsertSetQueryBuilder<T>
{
    /// <summary>Adds a RETURNING property list when the dialect supports it.</summary>
    /// <param name="properties">The returned properties.</param>
    /// <returns>The returning builder.</returns>
    IInsertReturningQueryBuilder<T> Returning(params Expression<Func<T, object?>>[] properties);

    /// <summary>Renders the insert, conflict action, and parameters.</summary>
    /// <returns>The built query.</returns>
    IBuiltQuery Build();
}
