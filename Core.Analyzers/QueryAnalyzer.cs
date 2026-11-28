using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Core.Analyzers;

/// <summary>
/// Reports query-builder inputs that can be proven invalid at compile time.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed partial class QueryAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor Unmapped = Rule("SQLAOT001", "Unmapped property", "Property '{0}' is marked NotMapped");
    private static readonly DiagnosticDescriptor Condition = Rule("SQLAOT002", "Invalid condition", "{0}");
    private static readonly DiagnosticDescriptor Projection = Rule("SQLAOT003", "Unsupported projection", "{0}");
    private static readonly DiagnosticDescriptor Subquery = Rule("SQLAOT004", "Invalid subquery projection", "Subquery must select exactly one column, but this selects {0}");
    private static readonly DiagnosticDescriptor Grouping = Rule("SQLAOT005", "Invalid grouped query", "Column '{0}' must appear in GROUP BY");
    private static readonly DiagnosticDescriptor Join = Rule("SQLAOT006", "Invalid join or correlation", "{0}");

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(Unmapped, Condition, Projection, Subquery, Grouping, Join);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(AnalyzeInvocation, SyntaxKind.InvocationExpression);
    }

    private static DiagnosticDescriptor Rule(string id, string title, string message) =>
        new(id, title, message, "SqlQueryBuilderAot", DiagnosticSeverity.Warning, isEnabledByDefault: true);

    private static void AnalyzeInvocation(SyntaxNodeAnalysisContext context)
    {
        var syntax = (InvocationExpressionSyntax)context.Node;
        if (context.SemanticModel.GetOperation(syntax, context.CancellationToken) is not IInvocationOperation invocation
            || !IsBuilderMethod(invocation.TargetMethod))
        {
            return;
        }

        AnalyzeMapping(context, syntax, invocation.TargetMethod);
        AnalyzeCondition(context, invocation);
        AnalyzeProjection(context, syntax, invocation.TargetMethod);
        AnalyzeSubquery(context, invocation);
        AnalyzeJoin(context, syntax, invocation);
        if (invocation.TargetMethod.Name == "Build" && invocation.TargetMethod.ContainingType.Name != "IProjectedSelectQueryBuilder"
            || invocation.TargetMethod.Name == "Select"
                && invocation.TargetMethod.Parameters.Any(parameter => parameter.Name == "projection"))
        {
            AnalyzeGrouping(context, syntax);
        }
    }

    private static bool IsBuilderMethod(IMethodSymbol method) =>
        method.ContainingType.TypeKind == TypeKind.Interface
        && method.ContainingAssembly.Name == "SqlQueryBuilderAot"
        && method.ContainingNamespace.ToDisplayString() == "SqlQueryBuilderAot.Interfaces";

    private static bool IsExpressionParameter(ITypeSymbol type)
    {
        if (type is IArrayTypeSymbol array)
        {
            type = array.ElementType;
        }

        return type is INamedTypeSymbol { Name: "Expression" } named
               && named.ContainingNamespace.ToDisplayString() == "System.Linq.Expressions";
    }

    private static IEnumerable<(LambdaExpressionSyntax Lambda, IParameterSymbol Parameter)> Lambdas(
        SyntaxNodeAnalysisContext context, InvocationExpressionSyntax syntax)
    {
        foreach (var argument in syntax.ArgumentList.Arguments)
        {
            if (context.SemanticModel.GetOperation(argument, context.CancellationToken) is not IArgumentOperation { Parameter: { } parameter }
                || !IsExpressionParameter(parameter.Type))
            {
                continue;
            }

            foreach (var lambda in DirectLambdas(argument.Expression))
            {
                yield return (lambda, parameter);
            }
        }
    }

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
            yield return item;
    }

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

    private static IArgumentOperation? Argument(IInvocationOperation invocation, string name) =>
        invocation.Arguments.FirstOrDefault(argument => argument.Parameter?.Name == name);

    private static IMethodSymbol? LambdaSymbol(SyntaxNodeAnalysisContext context, LambdaExpressionSyntax lambda) =>
        (context.SemanticModel.GetOperation(lambda, context.CancellationToken) as IAnonymousFunctionOperation)?.Symbol;

    private static IOperation Unwrap(IOperation value)
    {
        while (value is IConversionOperation { OperatorMethod: null } conversion) value = conversion.Operand;
        return value;
    }

    private static bool IsNull(IArgumentOperation? argument) =>
        argument is null || Unwrap(argument.Value).ConstantValue is { HasValue: true, Value: null };

    private static int? ConstantInt(IOperation? value)
    {
        if (value?.ConstantValue is not { HasValue: true, Value: { } constant })
        {
            return null;
        }

        return constant is int number ? number : null;
    }

    private static void Report(SyntaxNodeAnalysisContext context, DiagnosticDescriptor rule, Location location, string message) =>
        context.ReportDiagnostic(Diagnostic.Create(rule, location, message));
}
