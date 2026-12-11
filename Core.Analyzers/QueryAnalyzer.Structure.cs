// This file is part of SqlQueryBuilderAot.

namespace Core.Analyzers;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

public sealed partial class QueryAnalyzer
{
    /// <summary>Gets or sets the AnalyzeSubquery value.</summary>
    /// <param name="context">The context value.</param>
    /// <param name="invocation">The invocation value.</param>
    private static void AnalyzeSubquery(SyntaxNodeAnalysisContext context, IInvocationOperation invocation)
    {
        if (invocation.TargetMethod.Name is not ("SelectSubquery" or "WhereSubquery" or "WhereInSubquery"))
        {
            return;
        }

        var configure = Argument(invocation, "configure");
        var lambda = configure?.Syntax switch
        {
            ArgumentSyntax { Expression: LambdaExpressionSyntax direct } => direct,
            LambdaExpressionSyntax direct => direct,
            _ => null,
        };
        if (lambda?.Body is not InvocationExpressionSyntax body)
        {
            return;
        }

        var parameter = LambdaSymbol(context, lambda)?.Parameters.FirstOrDefault();
        if (parameter is null)
        {
            return;
        }

        var count = 0;
        var hasLimit = false;
        ExpressionSyntax current = body;
        while (current is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax access } call)
        {
            if (context.SemanticModel.GetSymbolInfo(call, context.CancellationToken).Symbol is not IMethodSymbol method
                || !IsBuilderMethod(method))
            {
                return;
            }

            if (method.Name == "Select")
            {
                if (!TryCountSelections(context, call, method, out var selected))
                {
                    return;
                }

                count += selected;
            }
            else if (method.Name is "SelectAll" or "SelectColumn" or "SelectSubquery" or "SelectJsonText")
            {
                count++;
            }

            hasLimit |= method.Name == "Limit";
            current = access.Expression;
        }

        if (!SymbolEqualityComparer.Default.Equals(context.SemanticModel.GetSymbolInfo(current, context.CancellationToken).Symbol, parameter))
        {
            return;
        }

        if (count != 1)
        {
            context.ReportDiagnostic(Diagnostic.Create(Subquery, lambda.GetLocation(), count));
        }
        else if (hasLimit && invocation.TargetMethod.Name == "WhereInSubquery"
            && KnownDialect(context, invocation) is { } database
            && Capabilities(database) is { SupportsLimitedInSubquery: false })
        {
            Report(context, Dialect, lambda.GetLocation(), $"{database} does not support LIMIT in IN or NOT IN subqueries");
        }
    }

    /// <summary>Gets or sets the TryCountSelections value.</summary>
    /// <param name="context">The context value.</param>
    /// <param name="call">The call value.</param>
    /// <param name="method">The method value.</param>
    /// <param name="count">The count value.</param>
    /// <returns>The operation result.</returns>
    private static bool TryCountSelections(SyntaxNodeAnalysisContext context, InvocationExpressionSyntax call, IMethodSymbol method, out int count)
    {
        count = 0;
        if (method.Parameters.Any(parameter => parameter.Name == "projection"))
        {
            return false;
        }

        if (method.Parameters.Any(parameter => parameter.Name == "function" || parameter.Name == "expression"))
        {
            count = 1;
            return true;
        }

        foreach (var argument in call.ArgumentList.Arguments)
        {
            if (argument.Expression is LambdaExpressionSyntax || argument.Expression is LiteralExpressionSyntax)
            {
                count++;
            }
            else if (argument.Expression is ArrayCreationExpressionSyntax { Initializer: { } array })
            {
                count += array.Expressions.Count;
            }
            else if (argument.Expression is ImplicitArrayCreationExpressionSyntax { Initializer: { } implicitArray })
            {
                count += implicitArray.Expressions.Count;
            }
            else if (argument.Expression.Kind().ToString() == "CollectionExpression")
            {
                var elements = argument.Expression.ChildNodes().ToArray();
                if (elements.Any(element => element.Kind().ToString() != "ExpressionElement"))
                {
                    return false;
                }

                count += elements.Length;
            }
            else
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Gets or sets the AnalyzeJoin value.</summary>
    /// <param name="context">The context value.</param>
    /// <param name="syntax">The syntax value.</param>
    /// <param name="invocation">The invocation value.</param>
    private static void AnalyzeJoin(SyntaxNodeAnalysisContext context, InvocationExpressionSyntax syntax, IInvocationOperation invocation)
    {
        var method = invocation.TargetMethod;
        var joinType = Argument(invocation, "joinType");
        var kind = ConstantInt(joinType?.Value);
        if (method.Name is "Join" or "JoinSubquery" && kind is { } join)
        {
            string? error = null;
            var on = Argument(invocation, "on");
            var inclusivity = ConstantInt(Argument(invocation, "inclusivity")?.Value);
            if (join is < 0 or > 4)
            {
                error = "Unknown join type";
            }
            else if (inclusivity is < 0 or > 1)
            {
                error = "Unknown join inclusivity";
            }
            else if (inclusivity == 1 && join is 0 or 4)
            {
                error = "Exclusive joins require LEFT, RIGHT, or FULL";
            }
            else if (on is not null && join == 4
                                    && (on.Syntax.DescendantNodesAndSelf().OfType<LambdaExpressionSyntax>().Any()
                                        || on.Value.ConstantValue is { HasValue: true, Value: not null }))
            {
                error = "CROSS JOIN cannot have an ON expression";
            }
            else if (on is not null && join != 4 && IsNull(on))
            {
                error = "This join requires an ON expression";
            }
            else if (on is null && method.Name == "JoinSubquery")
            {
                var left = Argument(invocation, "leftColumn");
                var right = Argument(invocation, "rightColumn");
                var alias = Argument(invocation, "leftAlias");
                if (join == 4 && new[] { left, right, alias }.Any(argument =>
                    argument is not null && Unwrap(argument.Value).ConstantValue is { HasValue: true, Value: not null }))
                {
                    error = "CROSS JOIN cannot have ON columns";
                }
                else if (join != 4 && (IsNull(left) || IsNull(right)))
                {
                    error = "This join requires both ON columns";
                }
            }

            var database = KnownDialect(context, invocation);
            if (error is null && join == 3 && Capabilities(database) is { SupportsFullJoin: false })
            {
                error = $"{database} does not support FULL JOIN";
            }

            var calls = BuilderCalls(invocation).ToArray();
            var root = calls[calls.Length - 1];
            if (error is null && method.Name == "JoinSubquery"
                && Argument(invocation, "alias")?.Value.ConstantValue is { HasValue: true, Value: string joinAlias }
                && calls.Skip(1).Any(call => call.TargetMethod.Name == "JoinSubquery"
                    && Argument(call, "alias")?.Value.ConstantValue is { HasValue: true, Value: string previous } && previous == joinAlias))
            {
                error = "Join aliases must be unique";
            }

            if (error is null && method.TypeArguments.Length == 1 && root.TargetMethod is { Name: "CreateSelect", TypeArguments.Length: 1 }
                && (SymbolEqualityComparer.Default.Equals(method.TypeArguments[0], root.TargetMethod.TypeArguments[0])
                    || calls.Skip(1).Any(call => call.TargetMethod is { Name: "Join", TypeArguments.Length: 1 }
                                                 && SymbolEqualityComparer.Default.Equals(method.TypeArguments[0], call.TargetMethod.TypeArguments[0]))))
            {
                error = "Each model type can appear only once in a query; self-joins are not supported";
            }

            if (error is not null)
            {
                Report(context, Join, syntax.GetLocation(), error);
            }
        }

        foreach (var (lambda, parameter) in Lambdas(context, syntax))
        {
            if (parameter.Name != "on" || lambda.Body is not ExpressionSyntax body)
            {
                continue;
            }

            var lambdaSymbol = LambdaSymbol(context, lambda);
            if (lambdaSymbol?.Parameters.Length != 2)
            {
                continue;
            }

            var allowComposite = method.Name is not ("Join" or "JoinSubquery")
                || ConstantInt(Argument(invocation, "inclusivity")?.Value) != 1;
            if (!ValidCorrelation(body, lambdaSymbol.Parameters[0], lambdaSymbol.Parameters[1], allowComposite, context))
            {
                var message = allowComposite
                    ? "Join or correlation conditions require equalities between direct properties of the two models, optionally combined with AND"
                    : "Correlation requires equality between direct properties of the two models";
                Report(context, Join, body.GetLocation(), message);
            }
        }
    }

    /// <summary>Checks direct-property equalities and, for inclusive joins and correlations, their conjunctions.</summary>
    /// <param name="expression">The correlation expression.</param>
    /// <param name="first">The first model parameter.</param>
    /// <param name="second">The second model parameter.</param>
    /// <param name="allowComposite">Whether AND combinations are supported.</param>
    /// <param name="context">The analysis context.</param>
    /// <returns>Whether the expression has a supported correlation shape.</returns>
    private static bool ValidCorrelation(
        ExpressionSyntax expression,
        IParameterSymbol first,
        IParameterSymbol second,
        bool allowComposite,
        SyntaxNodeAnalysisContext context)
    {
        if (StripExpressionAnnotations(expression) is not BinaryExpressionSyntax binary)
        {
            return false;
        }

        if (allowComposite && binary.IsKind(SyntaxKind.LogicalAndExpression))
        {
            return ValidCorrelation(binary.Left, first, second, allowComposite, context)
                && ValidCorrelation(binary.Right, first, second, allowComposite, context);
        }

        return binary.IsKind(SyntaxKind.EqualsExpression)
            && CorrelationProperty(binary.Left, first, second, context)
            && CorrelationProperty(binary.Right, first, second, context)
            && !SameCorrelationOwner(binary, context);
    }

    /// <summary>Gets or sets the CorrelationProperty value.</summary>
    /// <param name="expression">The expression value.</param>
    /// <param name="first">The first value.</param>
    /// <param name="second">The second value.</param>
    /// <param name="context">The context value.</param>
    /// <returns>The operation result.</returns>
    private static bool CorrelationProperty(
        ExpressionSyntax expression,
        IParameterSymbol first,
        IParameterSymbol second,
        SyntaxNodeAnalysisContext context)
    {
        expression = StripCorrelationConversion(expression, context);
        if (expression is not MemberAccessExpressionSyntax member
            || context.SemanticModel.GetSymbolInfo(member, context.CancellationToken).Symbol is not IPropertySymbol)
        {
            return false;
        }

        var owner = context.SemanticModel.GetSymbolInfo(StripExpressionAnnotations(member.Expression), context.CancellationToken).Symbol;
        return SymbolEqualityComparer.Default.Equals(owner, first) || SymbolEqualityComparer.Default.Equals(owner, second);
    }

    /// <summary>Gets or sets the SameCorrelationOwner value.</summary>
    /// <param name="binary">The binary value.</param>
    /// <param name="context">The context value.</param>
    /// <returns>The operation result.</returns>
    private static bool SameCorrelationOwner(BinaryExpressionSyntax binary, SyntaxNodeAnalysisContext context)
    {
        var left = (StripCorrelationConversion(binary.Left, context) as MemberAccessExpressionSyntax)?.Expression;
        var right = (StripCorrelationConversion(binary.Right, context) as MemberAccessExpressionSyntax)?.Expression;
        return left is not null && right is not null
            && SymbolEqualityComparer.Default.Equals(
                context.SemanticModel.GetSymbolInfo(StripExpressionAnnotations(left), context.CancellationToken).Symbol,
                context.SemanticModel.GetSymbolInfo(StripExpressionAnnotations(right), context.CancellationToken).Symbol);
    }

    /// <summary>Gets or sets the StripCorrelationConversion value.</summary>
    /// <param name="expression">The expression value.</param>
    /// <param name="context">The context value.</param>
    /// <returns>The operation result.</returns>
    private static ExpressionSyntax StripCorrelationConversion(ExpressionSyntax expression, SyntaxNodeAnalysisContext context)
    {
        expression = StripExpressionAnnotations(expression);
        if (expression is CastExpressionSyntax cast)
        {
            var source = context.SemanticModel.GetTypeInfo(cast.Expression, context.CancellationToken).Type;
            var target = context.SemanticModel.GetTypeInfo(cast, context.CancellationToken).Type;
            if (target?.SpecialType == SpecialType.System_Object
                || (target is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable
                    && SymbolEqualityComparer.Default.Equals(nullable.TypeArguments[0], source)))
            {
                expression = cast.Expression;
            }
        }

        return StripExpressionAnnotations(expression);
    }

    /// <summary>Gets or sets the AnalyzeGrouping value.</summary>
    /// <param name="context">The context value.</param>
    /// <param name="build">The build value.</param>
    private static void AnalyzeGrouping(SyntaxNodeAnalysisContext context, InvocationExpressionSyntax build)
    {
        var selected = new List<(string Name, Location Location)>();
        var ordered = new List<(string Name, Location Location)>();
        var grouped = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var aliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var hasGrouping = false;
        var aggregate = false;
        ExpressionSyntax current = build;
        while (current is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax access } call)
        {
            if (context.SemanticModel.GetSymbolInfo(call, context.CancellationToken).Symbol is not IMethodSymbol method)
            {
                return;
            }

            if (method.Name == "CreateSelect")
            {
                if (hasGrouping || aggregate)
                {
                    foreach (var (name, location) in selected)
                    {
                        if (!grouped.Contains(name))
                        {
                            Report(context, Grouping, location, name);
                        }
                    }

                    foreach (var (name, location) in ordered)
                    {
                        if (!aliases.Contains(name) && !grouped.Contains(name))
                        {
                            Report(context, Grouping, location, name);
                        }
                    }
                }

                return;
            }

            if (!IsBuilderMethod(method) || method.Name is "Join" or "JoinSubquery" or "FromSubquery")
            {
                return;
            }

            if (method.Name is "Select" or "SelectJsonText" or "SelectSubquery"
                && context.SemanticModel.GetOperation(call, context.CancellationToken) is IInvocationOperation invocation
                && Argument(invocation, "alias") is { } alias)
            {
                if (!alias.Value.ConstantValue.HasValue)
                {
                    return;
                }

                if (alias.Value.ConstantValue.Value is string name)
                {
                    aliases.Add(name);
                }
            }

            if (method.Name == "GroupBy")
            {
                hasGrouping = true;
                if (!ReadColumns(context, call, grouped, null))
                {
                    return;
                }
            }
            else if (method.Name == "Having")
            {
                hasGrouping = true;
                if (!method.Parameters.Any(parameter => parameter.Name == "function")
                    && !ReadSingleColumn(context, call, "property", "column", selected))
                {
                    return;
                }
            }
            else if (method.Name is "OrderBy" or "OrderByDescending" or "SelectJsonText"
                && !ReadSingleColumn(
                    context,
                    call,
                    "property",
                    "column",
                    (method.Name is "OrderBy" or "OrderByDescending") && method.Parameters.Any(parameter => parameter.Name == "column") ? ordered : selected))
            {
                return;
            }
            else if (method.Name == "SelectAll")
            {
                selected.Add(("*", call.GetLocation()));
            }
            else if (method.Name == "Select")
            {
                if (method.Parameters.Any(parameter => parameter.Name == "function"))
                {
                    aggregate = true;
                }
                else if (method.Parameters.Any(parameter => parameter.Name == "projection"))
                {
                    if (!ReadProjectionColumns(context, call, selected))
                    {
                        return;
                    }
                }
                else if (method.Parameters.Any(parameter => parameter.Name == "expression")
                    || !ReadColumns(context, call, null, selected))
                {
                    return;
                }
            }

            current = access.Expression;
        }
    }

    /// <summary>Gets or sets the ReadSingleColumn value.</summary>
    /// <param name="context">The context value.</param>
    /// <param name="call">The call value.</param>
    /// <param name="firstName">The first name value.</param>
    /// <param name="secondName">The second name value.</param>
    /// <param name="selected">The selected value.</param>
    /// <returns>The operation result.</returns>
    private static bool ReadSingleColumn(
        SyntaxNodeAnalysisContext context,
        InvocationExpressionSyntax call,
        string firstName,
        string secondName,
        List<(string Name, Location Location)> selected)
    {
        if (context.SemanticModel.GetOperation(call, context.CancellationToken) is not IInvocationOperation invocation)
        {
            return false;
        }

        var argument = Argument(invocation, firstName) ?? Argument(invocation, secondName);
        var expression = argument?.Syntax is ArgumentSyntax syntax ? syntax.Expression : argument?.Syntax as ExpressionSyntax;
        if (expression is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression))
        {
            selected.Add((literal.Token.ValueText, literal.GetLocation()));
            return true;
        }

        if (expression is LambdaExpressionSyntax { Body: ExpressionSyntax body }
            && StripExpressionAnnotations(body) is MemberAccessExpressionSyntax member
            && context.SemanticModel.GetSymbolInfo(member, context.CancellationToken).Symbol is IPropertySymbol property)
        {
            selected.Add((ColumnName(property), member.GetLocation()));
            return true;
        }

        return false;
    }

    /// <summary>Gets or sets the ReadProjectionColumns value.</summary>
    /// <param name="context">The context value.</param>
    /// <param name="call">The call value.</param>
    /// <param name="selected">The selected value.</param>
    /// <returns>The operation result.</returns>
    private static bool ReadProjectionColumns(
        SyntaxNodeAnalysisContext context,
        InvocationExpressionSyntax call,
        List<(string Name, Location Location)> selected)
    {
        var lambda = Lambdas(context, call).FirstOrDefault().Lambda;
        if (lambda?.Body is not ExpressionSyntax body
            || StripExpressionAnnotations(body) is not (AnonymousObjectCreationExpressionSyntax or ObjectCreationExpressionSyntax))
        {
            return false;
        }

        var input = LambdaSymbol(context, lambda)?.Parameters.FirstOrDefault();
        if (input is null)
        {
            return false;
        }

        foreach (var member in lambda.Body.DescendantNodes().OfType<MemberAccessExpressionSyntax>())
        {
            if (context.SemanticModel.GetSymbolInfo(member, context.CancellationToken).Symbol is not IPropertySymbol property)
            {
                continue;
            }

            if (!SymbolEqualityComparer.Default.Equals(
                    context.SemanticModel.GetSymbolInfo(StripExpressionAnnotations(member.Expression), context.CancellationToken).Symbol, input))
            {
                return false;
            }

            selected.Add((ColumnName(property), member.GetLocation()));
        }

        return true;
    }

    /// <summary>Gets or sets the ReadColumns value.</summary>
    /// <param name="context">The context value.</param>
    /// <param name="call">The call value.</param>
    /// <param name="grouped">The grouped value.</param>
    /// <param name="selected">The selected value.</param>
    /// <returns>The operation result.</returns>
    private static bool ReadColumns(
        SyntaxNodeAnalysisContext context,
        InvocationExpressionSyntax call,
        HashSet<string>? grouped,
        List<(string Name, Location Location)>? selected)
    {
        foreach (var argument in call.ArgumentList.Arguments)
        {
            if (argument.Expression is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression))
            {
                Add(literal.Token.ValueText, literal.GetLocation());
                continue;
            }

            var lambdas = DirectLambdas(argument.Expression).ToArray();
            if (lambdas.Length == 0)
            {
                return false;
            }

            if (argument.Expression.Kind().ToString() == "CollectionExpression"
                && argument.Expression.ChildNodes().Count() != lambdas.Length)
            {
                return false;
            }

            if (argument.Expression is ArrayCreationExpressionSyntax { Initializer: { } explicitArray }
                && explicitArray.Expressions.Count != lambdas.Length)
            {
                return false;
            }

            if (argument.Expression is ImplicitArrayCreationExpressionSyntax { Initializer: { } implicitArray }
                && implicitArray.Expressions.Count != lambdas.Length)
            {
                return false;
            }

            foreach (var lambda in lambdas)
            {
                if (lambda.Body is not ExpressionSyntax body
                    || StripExpressionAnnotations(body) is not MemberAccessExpressionSyntax member
                    || context.SemanticModel.GetSymbolInfo(member, context.CancellationToken).Symbol is not IPropertySymbol property)
                {
                    return false;
                }

                Add(ColumnName(property), member.GetLocation());
            }
        }

        return true;

        void Add(string name, Location location)
        {
            grouped?.Add(name);
            selected?.Add((name, location));
        }
    }

    /// <summary>Gets or sets the ColumnName value.</summary>
    /// <param name="property">The property value.</param>
    /// <returns>The operation result.</returns>
    private static string ColumnName(IPropertySymbol property) =>
        property.GetAttributes().FirstOrDefault(attribute => attribute.AttributeClass?.ToDisplayString()
            == "System.ComponentModel.DataAnnotations.Schema.ColumnAttribute")?.ConstructorArguments.FirstOrDefault().Value as string
            ?? property.Name;
}
