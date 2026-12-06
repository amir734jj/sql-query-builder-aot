// This file is part of SqlQueryBuilderAot.

namespace Core.Analyzers;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

public sealed partial class QueryAnalyzer
{
    private static void AnalyzeNestedMembers(
        SyntaxNodeAnalysisContext context, InvocationExpressionSyntax syntax, IMethodSymbol method)
    {
        var namedJoin = method.ContainingType.Name == "INamedJoinedSelectQueryBuilder";
        foreach (var (lambda, _) in Lambdas(context, syntax))
        {
            var parameters = LambdaSymbol(context, lambda)?.Parameters;
            if (parameters is not { Length: > 0 })
            {
                continue;
            }

            foreach (var access in lambda.DescendantNodes().OfType<MemberAccessExpressionSyntax>())
            {
                var operation = context.SemanticModel.GetOperation(access, context.CancellationToken);
                var instance = operation switch
                {
                    IPropertyReferenceOperation property => property.Instance,
                    IFieldReferenceOperation field => field.Instance,
                    _ => null,
                };
                if (instance is null)
                {
                    continue;
                }

                var receiver = Unwrap(instance);
                var owner = receiver switch
                {
                    IPropertyReferenceOperation property => property.Instance,
                    IFieldReferenceOperation field => field.Instance,
                    _ => null,
                };
                if (owner is null || receiver.Type is not { } receiverType
                    || receiverType.SpecialType != SpecialType.None
                    || receiverType is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T }
                    || receiverType.ContainingNamespace?.ToDisplayString() == "System")
                {
                    continue;
                }

                foreach (var parameter in parameters.Value)
                {
                    if (!IsModelPropertyOwner(owner, parameter, namedJoin))
                    {
                        continue;
                    }

                    if (owner is IParameterReferenceOperation
                        && parameter.Type is INamedTypeSymbol inputType
                        && (IsJoinedRow(inputType) || (namedJoin && inputType.IsAnonymousType)))
                    {
                        continue;
                    }

                    Report(
                        context,
                        NestedMember,
                        access.GetLocation(),
                        "Nested model members are not translated as joins; join the related model explicitly and select its direct property");
                    break;
                }
            }
        }
    }
}
