// This file is part of SqlQueryBuilderAot.

namespace Core.Analyzers;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

public sealed partial class QueryAnalyzer
{
    /// <summary>Gets or sets the AnalyzeProjection value.</summary>
    /// <param name="context">The context value.</param>
    /// <param name="syntax">The syntax value.</param>
    /// <param name="method">The method value.</param>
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

            body = StripExpressionAnnotations(body);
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
                {
                    CheckExpression(context, assignment.Right, input);
                }
            }
            else
            {
                Report(context, Projection, body.GetLocation(), "Use an anonymous object or object initializer for a typed projection; for a single source column, use Select([x => x.Property])");
            }
        }
    }

    /// <summary>Gets or sets the CheckExpression value.</summary>
    /// <param name="context">The context value.</param>
    /// <param name="expression">The expression value.</param>
    /// <param name="input">The input value.</param>
    private static void CheckExpression(SyntaxNodeAnalysisContext context, ExpressionSyntax expression, IParameterSymbol input)
    {
        var error = ProjectionError(expression, input, context.SemanticModel, context.CancellationToken);
        if (error is not null)
        {
            Report(context, Projection, expression.GetLocation(), error);
        }
    }

    /// <summary>Gets or sets the ProjectionError value.</summary>
    /// <param name="expression">The expression value.</param>
    /// <param name="input">The input value.</param>
    /// <param name="model">The model value.</param>
    /// <param name="cancellationToken">The cancellation token value.</param>
    /// <returns>The operation result.</returns>
    private static string? ProjectionError(
        ExpressionSyntax expression,
        IParameterSymbol input,
        SemanticModel model,
        CancellationToken cancellationToken)
    {
        expression = StripExpressionAnnotations(expression);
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
            var owner = model.GetSymbolInfo(StripExpressionAnnotations(member.Expression), cancellationToken).Symbol;
            if (property is not null && SymbolEqualityComparer.Default.Equals(owner, input))
            {
                return null;
            }

            var declaringType = property?.ContainingType;
            if (property?.Name == "Length" && declaringType?.SpecialType == SpecialType.System_String)
            {
                return ProjectionError(member.Expression, input, model, cancellationToken);
            }

            if (property?.Name is "Year" or "Month" or "Day" or "Hour" or "Minute" or "Second"
                && declaringType is not null && IsDateType(declaringType))
            {
                return ProjectionError(member.Expression, input, model, cancellationToken);
            }

            return "Select a direct model property; nested or captured values are not supported";
        }

        if (expression is BinaryExpressionSyntax binary)
        {
            if (binary.IsKind(SyntaxKind.AddExpression) && type.SpecialType == SpecialType.System_String)
            {
                return StringProjectionOperandError(binary.Left, input, model, cancellationToken)
                       ?? StringProjectionOperandError(binary.Right, input, model, cancellationToken);
            }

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
                return ProjectionError(binary.Left, input, model, cancellationToken)
                       ?? ProjectionError(binary.Right, input, model, cancellationToken);
            }

            if ((binary.IsKind(SyntaxKind.AddExpression) || binary.IsKind(SyntaxKind.SubtractExpression)
                || binary.IsKind(SyntaxKind.MultiplyExpression) || binary.IsKind(SyntaxKind.DivideExpression))
                      && IsNumeric(type))
            {
                return ProjectionError(binary.Left, input, model, cancellationToken)
                       ?? ProjectionError(binary.Right, input, model, cancellationToken);
            }

            return "This binary expression is not supported in a projection";
        }

        if (expression is CastExpressionSyntax cast)
        {
            var sourceType = model.GetTypeInfo(cast.Expression, cancellationToken).Type;
            if (type.SpecialType == SpecialType.System_Object
                || (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable
                    && SymbolEqualityComparer.Default.Equals(nullable.TypeArguments[0], sourceType)))
            {
                if (StripExpressionAnnotations(cast.Expression) is MemberAccessExpressionSyntax)
                {
                    return ProjectionError(cast.Expression, input, model, cancellationToken);
                }

                return "This conversion requires a direct model property";
            }

            if (!IsWidening(cast, model, cancellationToken))
            {
                return "This cast is not a supported widening integer conversion";
            }

            return ProjectionError(cast.Expression, input, model, cancellationToken);
        }

        if (expression is PrefixUnaryExpressionSyntax unary && unary.IsKind(SyntaxKind.UnaryMinusExpression))
        {
            if (!SafeToNegate(unary.Operand, type, input, model, cancellationToken))
            {
                return "Negation may overflow; consider widening the operand first";
            }

            return ProjectionError(unary.Operand, input, model, cancellationToken);
        }

        if (expression is InvocationExpressionSyntax call)
        {
            var method = model.GetSymbolInfo(call, cancellationToken).Symbol as IMethodSymbol;
            if (method?.ContainingType.ToDisplayString() == "System.Math" && method.Name == "Abs"
                && call.ArgumentList.Arguments.Count == 1 && IsSignedInteger(type))
            {
                var operand = call.ArgumentList.Arguments[0].Expression;
                if (!SafeToNegate(operand, method.Parameters[0].Type, input, model, cancellationToken))
                {
                    return "Math.Abs may overflow; consider widening the operand first";
                }

                return ProjectionError(operand, input, model, cancellationToken);
            }

            if (method is { IsStatic: true, Name: "Concat", ContainingType.SpecialType: SpecialType.System_String })
            {
                IEnumerable<ExpressionSyntax> operands = call.ArgumentList.Arguments.Select(argument => argument.Expression);
                if (call.ArgumentList.Arguments.Count == 1)
                {
                    var argument = StripExpressionAnnotations(call.ArgumentList.Arguments[0].Expression);
                    var initializer = argument switch
                    {
                        ArrayCreationExpressionSyntax array => array.Initializer,
                        ImplicitArrayCreationExpressionSyntax array => array.Initializer,
                        _ => null,
                    };
                    if (initializer is null
                        || model.GetTypeInfo(argument, cancellationToken).Type is not IArrayTypeSymbol { ElementType.SpecialType: SpecialType.System_String })
                    {
                        return "Concatenation requires string operands or an inline string array";
                    }

                    operands = initializer.Expressions;
                }

                foreach (var operand in operands)
                {
                    if (StringProjectionOperandError(operand, input, model, cancellationToken) is { } error)
                    {
                        return error;
                    }
                }

                return null;
            }

            if (method?.ContainingType.SpecialType == SpecialType.System_String
                && IsSupportedStringMethod(method, call, model, cancellationToken)
                && call.Expression is MemberAccessExpressionSyntax { Expression: var receiver })
            {
                return ProjectionError(receiver, input, model, cancellationToken);
            }

            if (method is not null && IsDateType(method.ContainingType)
                && method.Name is "AddDays" or "AddMonths" or "AddYears"
                && call.ArgumentList.Arguments.Count == 1
                && IsCapturedValue(call.ArgumentList.Arguments[0].Expression, model, cancellationToken)
                && call.Expression is MemberAccessExpressionSyntax { Expression: var dateReceiver })
            {
                return ProjectionError(dateReceiver, input, model, cancellationToken);
            }

            return "This method call is not supported in a projection";
        }

        if (expression is ConditionalExpressionSyntax conditional)
        {
            if (conditional.Condition is not BinaryExpressionSyntax test
                || test.Kind() is not (SyntaxKind.EqualsExpression or SyntaxKind.NotEqualsExpression
                    or SyntaxKind.GreaterThanExpression or SyntaxKind.GreaterThanOrEqualExpression
                    or SyntaxKind.LessThanExpression or SyntaxKind.LessThanOrEqualExpression)
                || !IsSimpleInteger(test.Left, input, model, cancellationToken)
                || !IsSimpleInteger(test.Right, input, model, cancellationToken)
                || !SymbolEqualityComparer.Default.Equals(
                    model.GetTypeInfo(test.Left, cancellationToken).Type,
                    model.GetTypeInfo(test.Right, cancellationToken).Type))
            {
                return "Conditional tests require a comparison of non-nullable int or long properties or literals";
            }

            return ProjectionError(conditional.WhenTrue, input, model, cancellationToken)
                   ?? ProjectionError(conditional.WhenFalse, input, model, cancellationToken);
        }

        return "This expression is not supported in a projection";
    }

    private static string? StringProjectionOperandError(
        ExpressionSyntax expression,
        IParameterSymbol input,
        SemanticModel model,
        CancellationToken cancellationToken)
    {
        expression = StripExpressionAnnotations(expression);
        var type = model.GetTypeInfo(expression, cancellationToken);
        if ((type.Type ?? type.ConvertedType)?.SpecialType != SpecialType.System_String)
        {
            return "Concatenation requires string operands";
        }

        return IsCapturedValue(expression, model, cancellationToken)
            ? null
            : ProjectionError(expression, input, model, cancellationToken);
    }

    private static bool IsDateType(ITypeSymbol type) =>
        type.SpecialType == SpecialType.System_DateTime
        || type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) is "global::System.DateOnly" or "global::System.DateTimeOffset";

    private static bool IsSupportedStringMethod(
        IMethodSymbol method, InvocationExpressionSyntax call, SemanticModel model, CancellationToken token)
    {
        var arguments = call.ArgumentList.Arguments;
        if (method.Name is "ToUpper" or "ToLower" or "Trim")
        {
            return arguments.Count == 0;
        }

        if (method.Name == "Substring" && arguments.Count is 1 or 2)
        {
            return arguments.All(argument => IsCapturedNonNegativeInt(argument.Expression, model, token));
        }

        return method.Name is "Contains" or "StartsWith" or "EndsWith"
            && arguments.Count == 1
            && method.Parameters[0].Type.SpecialType == SpecialType.System_String
            && IsCapturedValue(arguments[0].Expression, model, token);
    }

    private static bool IsCapturedNonNegativeInt(ExpressionSyntax expression, SemanticModel model, CancellationToken token)
    {
        expression = StripExpressionAnnotations(expression);
        var type = model.GetTypeInfo(expression, token).Type;
        if (type?.SpecialType != SpecialType.System_Int32 || !IsCapturedValue(expression, model, token))
        {
            return false;
        }

        return !model.GetConstantValue(expression, token).HasValue
            || (model.GetConstantValue(expression, token).Value is int value && value >= 0);
    }

    private static bool IsCapturedValue(ExpressionSyntax expression, SemanticModel model, CancellationToken token)
    {
        expression = StripExpressionAnnotations(expression);
        if (model.GetConstantValue(expression, token).HasValue)
        {
            return true;
        }

        return expression switch
        {
            IdentifierNameSyntax => model.GetSymbolInfo(expression, token).Symbol is ILocalSymbol or IFieldSymbol { IsStatic: false },
            MemberAccessExpressionSyntax member =>
                model.GetSymbolInfo(member, token).Symbol is IFieldSymbol { IsStatic: false }
                && IsCapturedValue(member.Expression, model, token),
            _ => false,
        };
    }

    /// <summary>Gets or sets the IsSimpleInteger value.</summary>
    /// <param name="expression">The expression value.</param>
    /// <param name="input">The input value.</param>
    /// <param name="model">The model value.</param>
    /// <param name="token">The token value.</param>
    /// <returns>The operation result.</returns>
    private static bool IsSimpleInteger(ExpressionSyntax expression, IParameterSymbol input, SemanticModel model, CancellationToken token)
    {
        expression = StripExpressionAnnotations(expression);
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
               && SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(StripExpressionAnnotations(member.Expression), token).Symbol, input);
    }

    /// <summary>Gets or sets the IsPositiveConstant value.</summary>
    /// <param name="expression">The expression value.</param>
    /// <param name="model">The model value.</param>
    /// <param name="token">The token value.</param>
    /// <returns>The operation result.</returns>
    private static bool IsPositiveConstant(ExpressionSyntax expression, SemanticModel model, CancellationToken token)
    {
        expression = StripExpressionAnnotations(expression);
        var value = model.GetConstantValue(expression, token);
        return value.HasValue && (value.Value is int and > 0 || value.Value is long and > 0);
    }

    /// <summary>Gets or sets the SafeToNegate value.</summary>
    /// <param name="expression">The expression value.</param>
    /// <param name="targetType">The target type value.</param>
    /// <param name="input">The input value.</param>
    /// <param name="model">The model value.</param>
    /// <param name="token">The token value.</param>
    /// <returns>The operation result.</returns>
    private static bool SafeToNegate(
        ExpressionSyntax expression,
        ITypeSymbol? targetType,
        IParameterSymbol input,
        SemanticModel model,
        CancellationToken token)
    {
        expression = StripExpressionAnnotations(expression);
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
        return value.HasValue && ((value.Value is int i && i != int.MinValue) || (value.Value is long l && l != long.MinValue));
    }

    /// <summary>Gets or sets the IsWidening value.</summary>
    /// <param name="cast">The cast value.</param>
    /// <param name="model">The model value.</param>
    /// <param name="token">The token value.</param>
    /// <returns>The operation result.</returns>
    private static bool IsWidening(CastExpressionSyntax cast, SemanticModel model, CancellationToken token)
        => IsWideningTypes(model.GetTypeInfo(cast.Expression, token).Type, model.GetTypeInfo(cast, token).Type);

    /// <summary>Gets or sets the IsWideningTypes value.</summary>
    /// <param name="sourceType">The source type value.</param>
    /// <param name="targetType">The target type value.</param>
    /// <returns>The operation result.</returns>
    private static bool IsWideningTypes(ITypeSymbol? sourceType, ITypeSymbol? targetType)
    {
        var source = sourceType?.SpecialType;
        var target = targetType?.SpecialType;
        return (target == SpecialType.System_Int32 && source is SpecialType.System_Byte or SpecialType.System_SByte
                or SpecialType.System_Int16 or SpecialType.System_UInt16)
            || (target == SpecialType.System_Int64 && source is SpecialType.System_Byte or SpecialType.System_SByte
                or SpecialType.System_Int16 or SpecialType.System_UInt16 or SpecialType.System_Int32 or SpecialType.System_UInt32);
    }

    /// <summary>Gets or sets the IsSignedInteger value.</summary>
    /// <param name="type">The type value.</param>
    /// <returns>The operation result.</returns>
    private static bool IsSignedInteger(ITypeSymbol? type) =>
        type?.SpecialType is SpecialType.System_Int32 or SpecialType.System_Int64;

    /// <summary>Gets or sets the IsNumeric value.</summary>
    /// <param name="type">The type value.</param>
    /// <returns>The operation result.</returns>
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
