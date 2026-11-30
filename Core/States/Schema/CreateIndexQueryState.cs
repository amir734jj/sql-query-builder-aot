// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.States.Schema;

using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Models.Predicates;
using SqlQueryBuilderAot.Models.Schema;

/// <summary>Stores an explicit index definition.</summary>
/// <param name="name">The literal index name.</param>
internal sealed class CreateIndexQueryState(string name)
{
    /// <summary>Gets the index name.</summary>
    internal string Name { get; } = name;

    /// <summary>Gets or sets the target table.</summary>
    internal TableName? Table { get; set; }

    /// <summary>Gets or sets a value indicating whether the index is unique.</summary>
    internal bool Unique { get; set; }

    /// <summary>Gets or sets a value indicating whether creation is conditional.</summary>
    internal bool IfNotExists { get; set; }

    /// <summary>Gets the ordered index columns.</summary>
    internal List<(string Name, SortDirection Direction)> Columns { get; } = [];

    /// <summary>Gets the index predicate conditions.</summary>
    internal List<(bool Or, WhereCondition Condition)> Conditions { get; } = [];
}
