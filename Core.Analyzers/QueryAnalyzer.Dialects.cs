// This file is part of SqlQueryBuilderAot.

namespace Core.Analyzers;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using SqlQueryBuilderAot.Dialects;
using SqlQueryBuilderAot.Utilities;

public sealed partial class QueryAnalyzer
{
    private static bool IsFactoryMethod(IMethodSymbol method) =>
        method.ContainingAssembly.Name == "SqlQueryBuilderAot"
        && method.ContainingType.ToDisplayString() == "SqlQueryBuilderAot.SqlQueryBuilder"
        && method.Name.StartsWith("Create", StringComparison.Ordinal);

    private static IEnumerable<IInvocationOperation> BuilderCalls(IInvocationOperation invocation)
    {
        IOperation? current = invocation;
        while (current is not null && Unwrap(current) is IInvocationOperation call
            && (IsBuilderMethod(call.TargetMethod) || IsFactoryMethod(call.TargetMethod)))
        {
            yield return call;
            current = call.Instance;
        }
    }

    private static string? KnownDialect(SyntaxNodeAnalysisContext context, IInvocationOperation invocation)
    {
        var value = KnownDialectValue(context, invocation);
        return value?.Type?.ToDisplayString() switch
        {
            "SqlQueryBuilderAot.Dialects.SqliteDialect" => "SQLite",
            "SqlQueryBuilderAot.Dialects.PostgreSqlDialect" => "PostgreSQL",
            "SqlQueryBuilderAot.Dialects.MySqlDialect" => "MySQL",
            "SqlQueryBuilderAot.Dialects.MariaDbDialect" => "MariaDB",
            _ => value is IObjectCreationOperation ? "Custom" : null,
        };
    }

    private static BuiltInDialectCapabilities? Capabilities(string? database) => database switch
    {
        "SQLite" => BuiltInDialectCapabilities.Sqlite,
        "PostgreSQL" => BuiltInDialectCapabilities.PostgreSql,
        "MySQL" => BuiltInDialectCapabilities.MySql,
        "MariaDB" => BuiltInDialectCapabilities.MariaDb,
        _ => null,
    };

    private static IOperation? KnownDialectValue(SyntaxNodeAnalysisContext context, IInvocationOperation invocation)
    {
        var root = BuilderCalls(invocation).Last();
        var factory = root.Instance is null ? null : Unwrap(root.Instance);
        if (factory is ILocalReferenceOperation local
            && local.Local.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(context.CancellationToken) is VariableDeclaratorSyntax { Initializer: { } initializer })
        {
            var scope = (SyntaxNode?)initializer.FirstAncestorOrSelf<BaseMethodDeclarationSyntax>()
                ?? initializer.SyntaxTree.GetRoot(context.CancellationToken);
            if (scope.DescendantNodes().OfType<AssignmentExpressionSyntax>().Any(assignment =>
                assignment.Left.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().Any(identifier =>
                    SymbolEqualityComparer.Default.Equals(context.SemanticModel.GetSymbolInfo(identifier, context.CancellationToken).Symbol, local.Local)))
                || scope.DescendantNodes().OfType<ArgumentSyntax>().Any(argument => argument.RefOrOutKeyword.RawKind != 0
                    && SymbolEqualityComparer.Default.Equals(context.SemanticModel.GetSymbolInfo(argument.Expression, context.CancellationToken).Symbol, local.Local)))
            {
                return null;
            }

            factory = context.SemanticModel.GetOperation(initializer.Value, context.CancellationToken);
        }

        if (factory is not IObjectCreationOperation creation
            || creation.Type?.ToDisplayString() != "SqlQueryBuilderAot.SqlQueryBuilder")
        {
            return null;
        }

        var dialect = creation.Arguments.FirstOrDefault(argument => argument.Parameter?.Name == "dialect");
        return dialect is null ? null : Unwrap(dialect.Value);
    }

    private static void AnalyzeDialect(SyntaxNodeAnalysisContext context, IInvocationOperation invocation)
    {
        var database = KnownDialect(context, invocation);
        var capabilities = Capabilities(database);
        var method = invocation.TargetMethod;
        var name = method.Name;
        var family = method.ContainingType.Name;
        string? error = null;
        if (name == "OnConflict" && (database == "Custom" || capabilities is { SupportsOnConflict: false }))
        {
            error = "ON CONFLICT requires the built-in PostgreSQL or SQLite dialect";
        }
        else if (name == "OnDuplicateKeyUpdate" && (database == "Custom" || capabilities is { SupportsOnDuplicateKeyUpdate: false }))
        {
            error = "ON DUPLICATE KEY UPDATE requires the built-in MySQL or MariaDB dialect";
        }
        else if (family.StartsWith("ICreateIndex", StringComparison.Ordinal))
        {
            if (name == "IfNotExists" && capabilities is { SupportsCreateIndexIfNotExists: false })
            {
                error = $"{database} does not support CREATE INDEX IF NOT EXISTS";
            }
            else if (name is "Where" or "OrWhere" && capabilities is { SupportsPartialIndexes: false })
            {
                error = $"{database} does not support partial indexes";
            }
        }
        else if (family == "IDropIndexQueryBuilder" && name == "IfExists" && capabilities is { SupportsDropIndexIfNotExists: false })
        {
            error = $"{database} does not support DROP INDEX IF EXISTS";
        }
        else if (family.StartsWith("IAlterTable", StringComparison.Ordinal))
        {
            if (capabilities is { RequiresFullTableRebuildForAlterations: true }
                && name is "ChangeColumn" or "ChangeColumnType" or "AddPrimaryKey" or "AddUnique" or "AddForeignKey" or "AddConstraint" or "DropConstraint")
            {
                error = $"{database} does not support {name} without rebuilding the table";
            }
            else if (capabilities is { SupportsPartialColumnChanges: false } && name is "ChangeColumnType" or "SetNullable")
            {
                error = $"{database} requires ChangeColumn with a complete column definition";
            }
        }

        if (error is null && database == "Custom" && name == "Build"
            && (family.StartsWith("IAlterTable", StringComparison.Ordinal) || family.StartsWith("ICreateIndex", StringComparison.Ordinal)
                || family.StartsWith("IDrop", StringComparison.Ordinal)))
        {
            error = "Schema statements require a built-in dialect";
        }

        if (error is null && capabilities is { SupportsDateTimeOffsetArithmetic: false }
            && UnsupportedDateTimeOffsetOperation(context, invocation) is { } unsupportedDateOperation)
        {
            Report(
                context,
                Dialect,
                unsupportedDateOperation.GetLocation(),
                $"{database} does not support DateTimeOffset date operations with UTC semantics");
            return;
        }

        if (error is not null)
        {
            Report(context, Dialect, invocation.Syntax.GetLocation(), error);
        }
    }

    private static SyntaxNode? UnsupportedDateTimeOffsetOperation(
        SyntaxNodeAnalysisContext context, IInvocationOperation invocation)
    {
        foreach (var argument in invocation.Arguments)
        {
            if (argument.Parameter is not { } parameter || !IsExpressionParameter(parameter.Type))
            {
                continue;
            }

            foreach (var syntax in argument.Syntax.DescendantNodesAndSelf())
            {
                if (syntax is InvocationExpressionSyntax methodCall
                    && context.SemanticModel.GetSymbolInfo(methodCall, context.CancellationToken).Symbol is IMethodSymbol
                        { Name: "AddDays" or "AddMonths" or "AddYears" or "AddHours" or "AddMinutes" or "AddSeconds", ContainingType: { } methodType }
                    && methodType.ToDisplayString() == "System.DateTimeOffset")
                {
                    return methodCall;
                }

                if (invocation.TargetMethod.Name is "Select" or "OrderBy" or "OrderByDescending"
                    && syntax is MemberAccessExpressionSyntax propertyAccess
                    && context.SemanticModel.GetSymbolInfo(propertyAccess, context.CancellationToken).Symbol is IPropertySymbol property
                    && property.ContainingType.ToDisplayString() == "System.DateTimeOffset"
                    && property.Name is "Year" or "Month" or "Day" or "Hour" or "Minute" or "Second")
                {
                    return propertyAccess;
                }
            }
        }

        return null;
    }

    private static bool SameColumn(string left, string right, string? database)
    {
        if (database is "MySQL" or "MariaDB")
        {
            return StringComparer.OrdinalIgnoreCase.Equals(left, right);
        }

        if (database != "SQLite")
        {
            return StringComparer.Ordinal.Equals(left, right);
        }

        return AsciiIdentifier.Equals(left, right);
    }
}
