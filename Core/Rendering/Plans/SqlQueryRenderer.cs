// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Rendering.Plans;

using SqlQueryBuilderAot.Interfaces.Dialects;
using SqlQueryBuilderAot.Interfaces.Output;
using SqlQueryBuilderAot.Models.Plans;
using SqlQueryBuilderAot.Rendering.Queries;
using SqlQueryBuilderAot.Rendering.Schema;
using SqlQueryBuilderAot.States.Schema;
using SqlQueryBuilderAot.Utilities.Queries;
using SqlQueryBuilderAot.Utilities.Validation;

/// <summary>Renders resolved query plans for one SQL dialect.</summary>
public sealed class SqlQueryRenderer
{
    /// <summary>Initializes a new instance of the <see cref="SqlQueryRenderer"/> class.</summary>
    /// <param name="dialect">The target SQL dialect.</param>
    public SqlQueryRenderer(ISqlDialect dialect)
    {
        Guard.NotNull(dialect);
        this.Dialect = dialect;
    }

    /// <summary>Gets the target SQL dialect.</summary>
    public ISqlDialect Dialect { get; }

    /// <summary>Renders a resolved query plan.</summary>
    /// <param name="plan">The plan to render.</param>
    /// <returns>The SQL statement and bound parameter values.</returns>
    public IBuiltQuery Render(QueryPlan plan)
    {
        Guard.NotNull(plan);
        return plan switch
        {
            SelectQueryPlan select => this.RenderSelect(select),
            InsertQueryPlan insert => this.RenderInsert(insert),
            UpdateQueryPlan update => this.RenderUpdate(update),
            DeleteQueryPlan delete => this.RenderDelete(delete),
            CreateTableQueryPlan createTable => this.RenderCreateTable(createTable),
            CreateIndexQueryPlan createIndex => this.RenderCreateIndex(createIndex),
            AlterTablePlan alterTable => this.RenderAlterTable(alterTable),
            DropTableQueryPlan dropTable => this.RenderDropTable(dropTable),
            DropIndexQueryPlan dropIndex => this.RenderDropIndex(dropIndex),
            _ => throw new InvalidOperationException($"Unsupported query plan type '{plan.GetType().Name}'."),
        };
    }

    private IBuiltQuery RenderSelect(SelectQueryPlan plan)
    {
        QueryStateValidator.Validate(plan.Query, forExists: false, this.Dialect);
        return QueryRenderer.Build(plan.Query, this.Dialect);
    }

    private IBuiltQuery RenderInsert(InsertQueryPlan plan)
    {
        return WriteQueryRenderer.Insert(plan.Table, plan.Columns, plan.Rows, plan.Returning, plan.Conflict, this.Dialect);
    }

    private IBuiltQuery RenderUpdate(UpdateQueryPlan plan)
    {
        var assignments = plan.Assignments.Select(assignment => (assignment.Column, assignment.Value)).ToArray();
        return WriteQueryRenderer.Update(plan.Table, assignments, plan.Conditions, plan.Returning, this.Dialect);
    }

    private IBuiltQuery RenderDelete(DeleteQueryPlan plan)
    {
        return WriteQueryRenderer.Delete(plan.Table, plan.Conditions, plan.Returning, this.Dialect);
    }

    private IBuiltQuery RenderCreateTable(CreateTableQueryPlan plan)
    {
        var state = new CreateTableQueryState
        {
            Table = plan.Table,
            IfNotExists = plan.IfNotExists,
            PrimaryKey = plan.PrimaryKey,
            GeneratedKey = plan.GeneratedKey,
        };
        state.Columns.AddRange(plan.Columns);
        state.UniqueConstraints.AddRange(plan.UniqueConstraints);
        state.ForeignKeys.AddRange(plan.ForeignKeys);
        CreateTableQueryRenderer.Validate(state, this.Dialect);
        return CreateTableQueryRenderer.Build(state, this.Dialect);
    }

    private IBuiltQuery RenderCreateIndex(CreateIndexQueryPlan plan)
    {
        var state = new CreateIndexQueryState(plan.Name)
        {
            Table = plan.Table,
            Unique = plan.Unique,
            IfNotExists = plan.IfNotExists,
        };
        state.Columns.AddRange(plan.Columns.Select(column => (column.Name, column.Direction)));
        state.Conditions.AddRange(plan.Conditions.Select(condition => (condition.Or, condition.Condition)));
        CreateIndexQueryRenderer.Validate(state, this.Dialect);
        return CreateIndexQueryRenderer.Build(state, this.Dialect);
    }

    private IBuiltQuery RenderAlterTable(AlterTablePlan plan)
    {
        var state = new AlterTableQueryState(plan.Table, plan.Action);
        AlterTableQueryRenderer.Validate(state, this.Dialect);
        return AlterTableQueryRenderer.Build(state, this.Dialect);
    }

    private IBuiltQuery RenderDropTable(DropTableQueryPlan plan)
    {
        DropQueryRenderer.ValidateTable(this.Dialect);
        return DropQueryRenderer.Table(plan.Table, plan.IfExists, this.Dialect);
    }

    private IBuiltQuery RenderDropIndex(DropIndexQueryPlan plan)
    {
        DropQueryRenderer.ValidateIndex(plan.Table, plan.IfExists, this.Dialect);
        return DropQueryRenderer.Index(plan.Index, plan.Table, plan.IfExists, this.Dialect);
    }
}
