// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Dialects;

using System.Text;
using SqlQueryBuilderAot.Enums;
using SqlQueryBuilderAot.Interfaces.Dialects;
using SqlQueryBuilderAot.Interfaces.Dialects.Json;
using SqlQueryBuilderAot.Interfaces.Dialects.Syntax;

/// <summary>Permissive dialect facade used only while resolving dialect-neutral plans.</summary>
internal sealed class QueryPlanningDialect :
    IJoinTypeDialect,
    IJsonTextDialect,
    IJsonWriteDialect,
    IArithmeticProjectionDialect,
    IDialectCapabilities
{
    /// <inheritdoc />
    public string? CacheKey => null;

    /// <inheritdoc />
    public string DisplayName => "A query-planning context";

    /// <inheritdoc />
    public InsertConflictSyntax InsertConflictSyntax => InsertConflictSyntax.OnConflict;

    /// <inheritdoc />
    public bool SupportsCommonTableExpressions => true;

    /// <inheritdoc />
    public bool SupportsRecursiveCommonTableExpressions => true;

    /// <inheritdoc />
    public bool SupportsUnion => true;

    /// <inheritdoc />
    public bool SupportsAlterTable => true;

    /// <inheritdoc />
    public bool SupportsCreateIndex => true;

    /// <inheritdoc />
    public bool SupportsDropTable => true;

    /// <inheritdoc />
    public bool SupportsDropIndex => true;

    /// <inheritdoc />
    public bool SupportsDateTimeOffsetArithmetic => true;

    /// <inheritdoc />
    public string AutoIncrementClause => throw RenderingUnsupported();

    /// <inheritdoc />
    public bool AutoIncrementIncludesPrimaryKey => throw RenderingUnsupported();

    /// <inheritdoc />
    public bool SupportsArithmeticBinaryOperator(string operatorText) => true;

    /// <inheritdoc />
    public bool SupportsArithmeticUnaryOperator(string operatorText) => true;

    /// <inheritdoc />
    public bool SupportsJoin(JoinType joinType) => true;

    /// <inheritdoc />
    public string QuoteIdentifier(string identifier) => throw RenderingUnsupported();

    /// <inheritdoc />
    public string GetParameterName(int index) => throw RenderingUnsupported();

    /// <inheritdoc />
    public string GetColumnType(ColumnType type, int? length = null, int? precision = null, int? scale = null) =>
        throw RenderingUnsupported();

    /// <inheritdoc />
    public string FormatLiteral(object? value) => throw RenderingUnsupported();

    /// <inheritdoc />
    public string GetArithmeticCastType(ColumnType type) => throw RenderingUnsupported();

    /// <inheritdoc />
    public void AppendArithmeticFunction(StringBuilder sql, string function, IReadOnlyList<Action> appendArguments) =>
        throw RenderingUnsupported();

    /// <inheritdoc />
    public string FormatJsonText(string columnExpression, string path) => throw RenderingUnsupported();

    /// <inheritdoc />
    public void AppendJsonValue(StringBuilder sql, Action appendParameter) => throw RenderingUnsupported();

    /// <inheritdoc />
    public void AppendJsonSet(StringBuilder sql, string path, Action appendSource, Action appendValue) =>
        throw RenderingUnsupported();

    private static InvalidOperationException RenderingUnsupported() =>
        new("A dialect-neutral SqlQueryBuilder can create plans only. Pass the plan to a SqlQueryPipeline or renderer.");
}
