using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Core.Analyzers;

public sealed partial class QueryAnalyzer
{
    private static void AnalyzeProjection(SyntaxNodeAnalysisContext context, InvocationExpressionSyntax syntax, IMethodSymbol method)
    {
        if (method.Name != "Select" || method.ContainingType.Name != "ISelectQueryBuilder")
        {
            return;
        }

        foreach (var (lambda, parameter) in Lambdas(context, syntax))
        {
            if (parameter.Name is not ("projection" or "expression") || lambda.Body is not ExpressionSyntax body)
            {
                continue;
            }

            var input = LambdaSymbol(context, lambda)?.Parameters.FirstOrDefault();
            if (input is null)
            {
                continue;
            }

            if (parameter.Name == "expression")
            {
                CheckExpression(context, body, input);
                continue;
            }

            if (body is AnonymousObjectCreationExpressionSyntax anonymous)
            {
                var aliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var item in anonymous.Initializers)
                {
                    var alias = item.NameEquals?.Name.Identifier.ValueText
                        ?? (item.Expression as MemberAccessExpressionSyntax)?.Name.Identifier.ValueText;
                    if (alias is not null && !aliases.Add(alias))
                    {
                        Report(context, Projection, item.GetLocation(), $"Duplicate projection alias '{alias}'");
                    }

                    CheckExpression(context, item.Expression, input);
                }
                if (anonymous.Initializers.Count == 0)
                {
                    Report(context, Projection, body.GetLocation(), "A projection must contain at least one property");
                }
            }
            else if (body is ObjectCreationExpressionSyntax { Initializer: { } initializer })
            {
                foreach (var assignment in initializer.Expressions.OfType<AssignmentExpressionSyntax>())
                    CheckExpression(context, assignment.Right, input);
            }
            else
            {
                Report(context, Projection, body.GetLocation(), "Use an anonymous object or object initializer for a typed projection");
            }
        }
    }

    private static void CheckExpression(SyntaxNodeAnalysisContext context, ExpressionSyntax expression, IParameterSymbol input)
    {
        var error = ProjectionError(expression, input, context.SemanticModel, false, context.CancellationToken);
        if (error is not null)
        {
            Report(context, Projection, expression.GetLocation(), error);
        }
    }

    private static string? ProjectionError(ExpressionSyntax expression, IParameterSymbol input, SemanticModel model,
        bool safe, CancellationToken cancellationToken)
    {
        while (expression is ParenthesizedExpressionSyntax parenthesized) expression = parenthesized.Expression;
        var type = model.GetTypeInfo(expression, cancellationToken).Type;
        if (type is null || type.TypeKind == TypeKind.Error)
        {
            return null;
        }

        if (model.GetConstantValue(expression, cancellationToken).HasValue)
        {
            return null;
        }

        if (expression is MemberAccessExpressionSyntax member)
        {
            var property = model.GetSymbolInfo(member, cancellationToken).Symbol as IPropertySymbol;
            var owner = model.GetSymbolInfo(member.Expression, cancellationToken).Symbol;
            return property is not null && SymbolEqualityComparer.Default.Equals(owner, input)
                ? null : "Select a direct model property; nested or captured values are not supported";
        }

        if (expression is BinaryExpressionSyntax binary)
        {
            if (binary.IsKind(SyntaxKind.ModuloExpression))
            {
                if (!IsSignedInteger(type) || !IsSimpleInteger(binary.Left, input, model, cancellationToken)
                    || !IsPositiveConstant(binary.Right, model, cancellationToken))
                {
                    return "Modulo requires an int or long property or literal and a positive literal divisor";
                }

                return null;
            }

            if (binary.IsKind(SyntaxKind.CoalesceExpression))
            {
                return ProjectionError(binary.Left, input, model, true, cancellationToken)
                       ?? ProjectionError(binary.Right, input, model, true, cancellationToken);
            }

            if (!safe && (binary.IsKind(SyntaxKind.AddExpression) || binary.IsKind(SyntaxKind.SubtractExpression)
                                                                  || binary.IsKind(SyntaxKind.MultiplyExpression) || binary.IsKind(SyntaxKind.DivideExpression))
                      && IsNumeric(type))
            {
                return ProjectionError(binary.Left, input, model, false, cancellationToken)
                       ?? ProjectionError(binary.Right, input, model, false, cancellationToken);
            }

            return "This binary expression is not supported in a projection";
        }

        if (expression is CastExpressionSyntax cast)
        {
            var sourceType = model.GetTypeInfo(cast.Expression, cancellationToken).Type;
            if (type.SpecialType == SpecialType.System_Object
                || type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable
                    && SymbolEqualityComparer.Default.Equals(nullable.TypeArguments[0], sourceType))
            {
                if (cast.Expression is MemberAccessExpressionSyntax)
                {
                    return ProjectionError(cast.Expression, input, model, safe, cancellationToken);
                }

                return "This conversion requires a direct model property";
            }
            if (!IsWidening(cast, model, cancellationToken))
            {
                return "This cast is not a supported widening integer conversion";
            }

            return ProjectionError(cast.Expression, input, model, true, cancellationToken);
        }

        if (expression is PrefixUnaryExpressionSyntax unary && unary.IsKind(SyntaxKind.UnaryMinusExpression))
        {
            if (!SafeToNegate(unary.Operand, type, input, model, cancellationToken))
            {
                return "Negation may overflow; consider widening the operand first";
            }

            return ProjectionError(unary.Operand, input, model, true, cancellationToken);
        }

        if (expression is InvocationExpressionSyntax call)
        {
            var method = model.GetSymbolInfo(call, cancellationToken).Symbol as IMethodSymbol;
            if (method?.ContainingType.ToDisplayString() != "System.Math" || method.Name != "Abs"
                || call.ArgumentList.Arguments.Count != 1 || !IsSignedInteger(type))
            {
                return "This method call is not supported in a projection";
            }

            var operand = call.ArgumentList.Arguments[0].Expression;
            if (!SafeToNegate(operand, method.Parameters[0].Type, input, model, cancellationToken))
            {
                return "Math.Abs may overflow; consider widening the operand first";
            }

            return ProjectionError(operand, input, model, true, cancellationToken);
        }

        if (expression is ConditionalExpressionSyntax conditional)
        {
            if (conditional.Condition is not BinaryExpressionSyntax test
                || test.Kind() is not (SyntaxKind.EqualsExpression or SyntaxKind.NotEqualsExpression
                    or SyntaxKind.GreaterThanExpression or SyntaxKind.GreaterThanOrEqualExpression
                    or SyntaxKind.LessThanExpression or SyntaxKind.LessThanOrEqualExpression)
                || !IsSimpleInteger(test.Left, input, model, cancellationToken)
                || !IsSimpleInteger(test.Right, input, model, cancellationToken)
                || !SymbolEqualityComparer.Default.Equals(model.GetTypeInfo(test.Left, cancellationToken).Type,
                    model.GetTypeInfo(test.Right, cancellationToken).Type))
            {
                return "Conditional tests require a comparison of non-nullable int or long properties or literals";
            }

            return ProjectionError(conditional.WhenTrue, input, model, true, cancellationToken)
                   ?? ProjectionError(conditional.WhenFalse, input, model, true, cancellationToken);
        }

        return "This expression is not supported in a projection";
    }

    private static bool IsSimpleInteger(ExpressionSyntax expression, IParameterSymbol input, SemanticModel model, CancellationToken token)
    {
        while (expression is ParenthesizedExpressionSyntax parenthesized) expression = parenthesized.Expression;
        if (!IsSignedInteger(model.GetTypeInfo(expression, token).Type))
        {
            return false;
        }

        if (model.GetConstantValue(expression, token).HasValue)
        {
            return true;
        }

        return expression is MemberAccessExpressionSyntax member
               && model.GetSymbolInfo(member, token).Symbol is IPropertySymbol
               && SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(member.Expression, token).Symbol, input);
    }

    private static bool IsPositiveConstant(ExpressionSyntax expression, SemanticModel model, CancellationToken token)
    {
        var value = model.GetConstantValue(expression, token);
        return value.HasValue && (value.Value is int and > 0 || value.Value is long and > 0);
    }

    private static bool SafeToNegate(ExpressionSyntax expression, ITypeSymbol? targetType, IParameterSymbol input,
        SemanticModel model, CancellationToken token)
    {
        while (expression is ParenthesizedExpressionSyntax parenthesized) expression = parenthesized.Expression;
        if (expression is CastExpressionSyntax cast && IsWidening(cast, model, token))
        {
            return true;
        }

        if (IsWideningTypes(model.GetTypeInfo(expression, token).Type, targetType))
        {
            return true;
        }

        if (expression is BinaryExpressionSyntax binary && binary.IsKind(SyntaxKind.ModuloExpression))
        {
            return IsSignedInteger(model.GetTypeInfo(binary, token).Type)
                   && IsSimpleInteger(binary.Left, input, model, token) && IsPositiveConstant(binary.Right, model, token);
        }

        var value = model.GetConstantValue(expression, token);
        return value.HasValue && (value.Value is int i && i != int.MinValue || value.Value is long l && l != long.MinValue);
    }

    private static bool IsWidening(CastExpressionSyntax cast, SemanticModel model, CancellationToken token)
        => IsWideningTypes(model.GetTypeInfo(cast.Expression, token).Type, model.GetTypeInfo(cast, token).Type);

    private static bool IsWideningTypes(ITypeSymbol? sourceType, ITypeSymbol? targetType)
    {
        var source = sourceType?.SpecialType;
        var target = targetType?.SpecialType;
        return target == SpecialType.System_Int32 && source is SpecialType.System_Byte or SpecialType.System_SByte
                or SpecialType.System_Int16 or SpecialType.System_UInt16
            || target == SpecialType.System_Int64 && source is SpecialType.System_Byte or SpecialType.System_SByte
                or SpecialType.System_Int16 or SpecialType.System_UInt16 or SpecialType.System_Int32 or SpecialType.System_UInt32;
    }

    private static bool IsSignedInteger(ITypeSymbol? type) =>
        type?.SpecialType is SpecialType.System_Int32 or SpecialType.System_Int64;

    private static bool IsNumeric(ITypeSymbol type)
    {
        if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable)
        {
            type = nullable.TypeArguments[0];
        }

        return type.SpecialType is SpecialType.System_Byte or SpecialType.System_SByte
            or SpecialType.System_Int16 or SpecialType.System_UInt16 or SpecialType.System_Int32 or SpecialType.System_UInt32
            or SpecialType.System_Int64 or SpecialType.System_UInt64 or SpecialType.System_Single or SpecialType.System_Double
            or SpecialType.System_Decimal;
    }
}
