// This file is part of SqlQueryBuilderAot.

namespace Core.Analyzers;

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Reports query-builder inputs that can be proven invalid at compile time.
/// </content>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed partial class QueryAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor Unmapped = Rule("SQLAOT001", "Unmapped property", "Property '{0}' is marked NotMapped");

    private static readonly DiagnosticDescriptor Condition = Rule("SQLAOT002", "Invalid condition", "{0}");

    private static readonly DiagnosticDescriptor Projection = Rule("SQLAOT003", "Unsupported projection", "{0}");

    private static readonly DiagnosticDescriptor Subquery = Rule("SQLAOT004", "Invalid subquery projection", "Subquery must select exactly one column, but this selects {0}");

    private static readonly DiagnosticDescriptor Grouping = Rule("SQLAOT005", "Invalid grouped query", "Column '{0}' must appear in GROUP BY");

    private static readonly DiagnosticDescriptor Join = Rule("SQLAOT006", "Invalid join or correlation", "{0}");

    private static readonly DiagnosticDescriptor Returning = Rule("SQLAOT007", "Invalid RETURNING clause", "{0}");

    private static readonly DiagnosticDescriptor Ordering = Rule("SQLAOT008", "Invalid sort direction", "Unknown sort direction; use Ascending or Descending");

    private static readonly DiagnosticDescriptor Input = Rule("SQLAOT009", "Invalid query input", "{0}");

    private static readonly DiagnosticDescriptor Shape = Rule("SQLAOT010", "Invalid query structure", "{0}");

    private static readonly DiagnosticDescriptor Dialect = Rule("SQLAOT011", "Unsupported dialect operation", "{0}");

    private static readonly DiagnosticDescriptor Schema = Rule("SQLAOT012", "Invalid column definition", "{0}");

    private static readonly DiagnosticDescriptor Predicate = Rule("SQLAOT013", "Unsupported SQL predicate", "{0}");

    private static readonly DiagnosticDescriptor FilterOrder = new(
        "SQLAOT014", "Ambiguous filter order", "{0}", "SqlQueryBuilderAot", DiagnosticSeverity.Warning, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor MixedFilterPrecedence = new(
        "SQLAOT015", "Mixed AND and OR filters", "{0}", "SqlQueryBuilderAot", DiagnosticSeverity.Warning, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor LiteralWildcard = new(
        "SQLAOT016", "Literal wildcard in string predicate", "{0}", "SqlQueryBuilderAot", DiagnosticSeverity.Warning, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor UnorderedLimit = new(
        "SQLAOT017", "Limit without ordering", "{0}", "SqlQueryBuilderAot", DiagnosticSeverity.Warning, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor NestedMember = new(
        "SQLAOT018", "Nested model member access", "{0}", "SqlQueryBuilderAot", DiagnosticSeverity.Warning, isEnabledByDefault: true);

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(Unmapped, Condition, Projection, Subquery, Grouping, Join, Returning, Ordering, Input, Shape, Dialect, Schema, Predicate, FilterOrder, MixedFilterPrecedence, LiteralWildcard, UnorderedLimit, NestedMember);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(AnalyzeInvocation, SyntaxKind.InvocationExpression);
        context.RegisterSyntaxNodeAction(AnalyzeFactoryCreation, SyntaxKind.ObjectCreationExpression, SyntaxKind.ImplicitObjectCreationExpression);
    }

    /// <summary>Gets or sets the Rule value.</summary>
    /// <param name="id">The id value.</param>
    /// <param name="title">The title value.</param>
    /// <param name="message">The message value.</param>
    /// <returns>The operation result.</returns>
    private static DiagnosticDescriptor Rule(string id, string title, string message) =>
        new(id, title, message, "SqlQueryBuilderAot", DiagnosticSeverity.Error, isEnabledByDefault: true);

    /// <summary>Gets or sets the AnalyzeInvocation value.</summary>
    /// <param name="context">The context value.</param>
    private static void AnalyzeInvocation(SyntaxNodeAnalysisContext context)
    {
        var syntax = (InvocationExpressionSyntax)context.Node;
        if (context.SemanticModel.GetOperation(syntax, context.CancellationToken) is not IInvocationOperation invocation)
        {
            return;
        }

        if (invocation.TargetMethod is { Name: "Build", ContainingAssembly.Name: "SqlQueryBuilderAot" }
            && invocation.TargetMethod.ContainingType.ToDisplayString() == "SqlQueryBuilderAot.Rendering.Plans.SqlQueryPipeline")
        {
            AnalyzePipelineBuild(context, invocation);
            return;
        }

        if (!IsBuilderMethod(invocation.TargetMethod) && !IsFactoryMethod(invocation.TargetMethod))
        {
            return;
        }

        AnalyzeMapping(context, syntax, invocation.TargetMethod);
        AnalyzeNestedMembers(context, syntax, invocation.TargetMethod);
        AnalyzeCondition(context, invocation);
        AnalyzeProjection(context, syntax, invocation.TargetMethod);
        AnalyzePredicates(context, invocation);
        AnalyzeLiteralWildcards(context, invocation);
        AnalyzeSubquery(context, invocation);
        AnalyzeJoin(context, syntax, invocation);
        AnalyzeReturning(context, invocation);
        AnalyzeOrdering(context, invocation);
        AnalyzeInputs(context, invocation);
        AnalyzeShape(context, invocation);
        AnalyzeFilterOrder(context, invocation);
        AnalyzeMixedFilterPrecedence(context, invocation);
        AnalyzeUnorderedLimit(context, invocation);
        AnalyzeDialect(context, invocation);
        AnalyzeSchema(context, invocation);
        if ((invocation.TargetMethod.Name == "Build" && invocation.TargetMethod.ContainingType.Name != "IProjectedSelectQueryBuilder")
            || (invocation.TargetMethod.Name == "Select"
                && invocation.TargetMethod.Parameters.Any(parameter => parameter.Name == "projection")))
        {
            AnalyzeGrouping(context, syntax);
        }
    }

    /// <summary>Gets or sets the IsBuilderMethod value.</summary>
    /// <param name="method">The method value.</param>
    /// <returns>The operation result.</returns>
    private static bool IsBuilderMethod(IMethodSymbol method) =>
        method.ContainingType.TypeKind == TypeKind.Interface
        && method.ContainingAssembly.Name == "SqlQueryBuilderAot"
        && method.ContainingNamespace.ToDisplayString().StartsWith("SqlQueryBuilderAot.Interfaces.Builders.", StringComparison.Ordinal);

    /// <summary>Gets or sets the IsExpressionParameter value.</summary>
    /// <param name="type">The type value.</param>
    /// <returns>The operation result.</returns>
    private static bool IsExpressionParameter(ITypeSymbol type)
    {
        if (type is IArrayTypeSymbol array)
        {
            type = array.ElementType;
        }

        return type is INamedTypeSymbol { Name: "Expression" } named
               && named.ContainingNamespace.ToDisplayString() == "System.Linq.Expressions";
    }

    /// <summary>Gets or sets the Lambdas value.</summary>
    /// <param name="context">The context value.</param>
    /// <param name="syntax">The syntax value.</param>
    /// <returns>The operation result.</returns>
    private static IEnumerable<(LambdaExpressionSyntax Lambda, IParameterSymbol Parameter)> Lambdas(
        SyntaxNodeAnalysisContext context, InvocationExpressionSyntax syntax)
    {
        foreach (var argument in syntax.ArgumentList.Arguments)
        {
            var parameter = (context.SemanticModel.GetOperation(argument, context.CancellationToken) as IArgumentOperation)?.Parameter;
            if (parameter is null
                && context.SemanticModel.GetSymbolInfo(syntax, context.CancellationToken).Symbol is IMethodSymbol method)
            {
                parameter = method.Parameters.LastOrDefault(candidate => candidate.IsParams && IsExpressionParameter(candidate.Type));
            }

            if (parameter is null || !IsExpressionParameter(parameter.Type))
            {
                continue;
            }

            foreach (var lambda in DirectLambdas(argument.Expression))
            {
                yield return (lambda, parameter);
            }
        }
    }

    /// <summary>Gets or sets the DirectLambdas value.</summary>
    /// <param name="expression">The expression value.</param>
    /// <returns>The operation result.</returns>
    private static IEnumerable<LambdaExpressionSyntax> DirectLambdas(ExpressionSyntax expression)
    {
        if (expression is LambdaExpressionSyntax lambda)
        {
            yield return lambda;
            yield break;
        }

        IEnumerable<SyntaxNode> elements;
        if (expression is ArrayCreationExpressionSyntax { Initializer: { } array })
        {
            elements = array.Expressions;
        }
        else if (expression is ImplicitArrayCreationExpressionSyntax { Initializer: { } implicitArray })
        {
            elements = implicitArray.Expressions;
        }
        else if (expression.Kind().ToString() == "CollectionExpression")
        {
            elements = expression.ChildNodes().Where(node => node.Kind().ToString() == "ExpressionElement")
                .SelectMany(node => node.ChildNodes());
        }
        else
        {
            yield break;
        }

        foreach (var item in elements.OfType<LambdaExpressionSyntax>())
        {
            yield return item;
        }
    }

    /// <summary>Gets or sets the AnalyzeMapping value.</summary>
    /// <param name="context">The context value.</param>
    /// <param name="syntax">The syntax value.</param>
    /// <param name="method">The method value.</param>
    private static void AnalyzeMapping(SyntaxNodeAnalysisContext context, InvocationExpressionSyntax syntax, IMethodSymbol method)
    {
        if (method.ContainingType.Name == "IProjectedSelectQueryBuilder")
        {
            return;
        }

        foreach (var (lambda, _) in Lambdas(context, syntax))
        {
            foreach (var access in lambda.DescendantNodes().OfType<MemberAccessExpressionSyntax>())
            {
                if (context.SemanticModel.GetSymbolInfo(access, context.CancellationToken).Symbol is IPropertySymbol property
                    && property.GetAttributes().Any(attribute => attribute.AttributeClass?.ToDisplayString()
                        == "System.ComponentModel.DataAnnotations.Schema.NotMappedAttribute"))
                {
                    context.ReportDiagnostic(Diagnostic.Create(Unmapped, access.GetLocation(), property.Name));
                }
            }
        }
    }

    /// <summary>Gets or sets the Argument value.</summary>
    /// <param name="invocation">The invocation value.</param>
    /// <param name="name">The name value.</param>
    /// <returns>The operation result.</returns>
    private static IArgumentOperation? Argument(IInvocationOperation invocation, string name) =>
        invocation.Arguments.FirstOrDefault(argument => argument.Parameter?.Name == name);

    /// <summary>Gets or sets the LambdaSymbol value.</summary>
    /// <param name="context">The context value.</param>
    /// <param name="lambda">The lambda value.</param>
    /// <returns>The operation result.</returns>
    private static IMethodSymbol? LambdaSymbol(SyntaxNodeAnalysisContext context, LambdaExpressionSyntax lambda) =>
        (context.SemanticModel.GetOperation(lambda, context.CancellationToken) as IAnonymousFunctionOperation)?.Symbol;

    /// <summary>Removes syntax-only wrappers that do not appear in runtime expression trees.</summary>
    /// <param name="expression">The expression to inspect.</param>
    /// <returns>The expression without parentheses or null-forgiving annotations.</returns>
    private static ExpressionSyntax StripExpressionAnnotations(ExpressionSyntax expression)
    {
        while (true)
        {
            switch (expression)
            {
                case ParenthesizedExpressionSyntax parenthesized:
                    expression = parenthesized.Expression;
                    break;
                case PostfixUnaryExpressionSyntax suppressed when suppressed.IsKind(SyntaxKind.SuppressNullableWarningExpression):
                    expression = suppressed.Operand;
                    break;
                default:
                    return expression;
            }
        }
    }

    /// <summary>Gets or sets the Unwrap value.</summary>
    /// <param name="value">The value value.</param>
    /// <returns>The operation result.</returns>
    private static IOperation Unwrap(IOperation value)
    {
        while (value is IConversionOperation { OperatorMethod: null } conversion)
        {
            value = conversion.Operand;
        }

        return value;
    }

    /// <summary>Gets or sets the IsNull value.</summary>
    /// <param name="argument">The argument value.</param>
    /// <returns>The operation result.</returns>
    private static bool IsNull(IArgumentOperation? argument) =>
        argument is null || argument is { ArgumentKind: ArgumentKind.DefaultValue, Parameter: { HasExplicitDefaultValue: true, ExplicitDefaultValue: null } }
        || IsNullValue(argument.Value);

    private static bool IsNullValue(IOperation value)
    {
        value = Unwrap(value);
        return value.ConstantValue is { HasValue: true, Value: null }
            || (value is IDefaultValueOperation && (value.Type?.IsReferenceType == true
                || value.Type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T }))
            || IsDatabaseNullValue(value);
    }

    private static bool IsDatabaseNullValue(IOperation value) =>
        Unwrap(value) is IFieldReferenceOperation { Field.Name: "Value" } field
        && field.Field.ContainingType.ToDisplayString() == "System.DBNull";

    /// <summary>Gets or sets the ConstantInt value.</summary>
    /// <param name="value">The value value.</param>
    /// <returns>The operation result.</returns>
    private static int? ConstantInt(IOperation? value)
    {
        if (value is not null && !value.ConstantValue.HasValue)
        {
            value = Unwrap(value);
        }

        if (value?.ConstantValue is not { HasValue: true, Value: { } constant })
        {
            return null;
        }

        return constant is int number ? number : null;
    }

    /// <summary>Gets or sets the Report value.</summary>
    /// <param name="context">The context value.</param>
    /// <param name="rule">The rule value.</param>
    /// <param name="location">The location value.</param>
    /// <param name="message">The message value.</param>
    private static void Report(SyntaxNodeAnalysisContext context, DiagnosticDescriptor rule, Location location, string message) =>
        context.ReportDiagnostic(Diagnostic.Create(rule, location, message));
}
