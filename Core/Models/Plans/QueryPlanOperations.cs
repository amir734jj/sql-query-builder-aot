// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Models.Plans;

#pragma warning disable SA1402, SA1600, SA1649

using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Models.Inserts;
using SqlQueryBuilderAot.Models.Predicates;
using SqlQueryBuilderAot.Models.Schema;
using SqlQueryBuilderAot.States.Queries;
using SqlQueryBuilderAot.States.Schema;

internal sealed record SelectQueryPlan(QueryState Query) : QueryPlan(QueryPlanKind.Select);

internal sealed record InsertQueryPlan(
    TableName Table,
    string[] Columns,
    object?[][] Rows,
    string[] Returning,
    InsertConflictClause? Conflict) : QueryPlan(QueryPlanKind.Insert);

internal sealed record UpdateQueryPlan(
    TableName Table,
    UpdateAssignmentPlan[] Assignments,
    WhereTerm[] Conditions,
    string[] Returning) : QueryPlan(QueryPlanKind.Update);

internal sealed record UpdateAssignmentPlan(string Column, object? Value);

internal sealed record DeleteQueryPlan(TableName Table, WhereTerm[] Conditions, string[] Returning) : QueryPlan(QueryPlanKind.Delete);

internal sealed record CreateTableQueryPlan(
    TableName Table,
    bool IfNotExists,
    ColumnDefinition[] Columns,
    string[] PrimaryKey,
    string? GeneratedKey,
    string[][] UniqueConstraints,
    ForeignKeyDefinition[] ForeignKeys) : QueryPlan(QueryPlanKind.CreateTable);

internal sealed record CreateIndexColumnPlan(string Name, SortDirection Direction);

internal sealed record CreateIndexConditionPlan(bool Or, WhereCondition Condition);

internal sealed record CreateIndexQueryPlan(
    string Name,
    TableName Table,
    bool Unique,
    bool IfNotExists,
    CreateIndexColumnPlan[] Columns,
    CreateIndexConditionPlan[] Conditions) : QueryPlan(QueryPlanKind.CreateIndex);

internal sealed record AlterTablePlan(TableName Table, AlterTableAction Action) : QueryPlan(QueryPlanKind.AlterTable);

internal sealed record DropTableQueryPlan(TableName Table, bool IfExists) : QueryPlan(QueryPlanKind.DropTable);

internal sealed record DropIndexQueryPlan(TableName Index, TableName? Table, bool IfExists) : QueryPlan(QueryPlanKind.DropIndex);

#pragma warning restore SA1402, SA1600, SA1649
