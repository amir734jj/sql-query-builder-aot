// This file is part of SqlQueryBuilderAot.

namespace Core.Analyzers;

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using SqlQueryBuilderAot.Utilities;

public sealed partial class QueryAnalyzer
{
    private static void AnalyzeFactoryCreation(SyntaxNodeAnalysisContext context)
    {
        if (context.SemanticModel.GetOperation(context.Node, context.CancellationToken) is not IObjectCreationOperation creation
            || creation.Type?.ToDisplayString() != "SqlQueryBuilderAot.SqlQueryBuilder")
        {
            return;
        }

        foreach (var argument in creation.Arguments)
        {
            if (IsNull(argument))
            {
                Report(context, Input, argument.Syntax.GetLocation(), $"'{argument.Parameter?.Name}' must not be null");
                return;
            }
        }
    }

    private static void AnalyzeInputs(SyntaxNodeAnalysisContext context, IInvocationOperation invocation)
    {
        if (invocation.TargetMethod.Name == "Returning")
        {
            return;
        }

        foreach (var argument in invocation.Arguments)
        {
            var parameter = argument.Parameter;
            if (parameter is null)
            {
                continue;
            }

            var value = Unwrap(argument.Value);
            if (parameter.IsOptional && IsNullValue(value))
            {
                continue;
            }

            string? error = null;
            if (parameter.Name == "wildcard" && value.ConstantValue is { HasValue: true } wildcard
                && !Equals(wildcard.Value, "*"))
            {
                error = "Typed wildcard selection only accepts '*'";
            }
            else if (parameter.Name is "table" or "schema" or "name" or "newName" or "column" or "referencedTable"
                or "alias" or "sourceAlias" or "leftColumn" or "rightColumn" or "leftAlias")
            {
                if (value.ConstantValue is { HasValue: true } constant
                    && ((constant.Value is string text && string.IsNullOrWhiteSpace(text))
                        || (constant.Value is null && !parameter.IsOptional)))
                {
                    error = $"'{parameter.Name}' must not be null, empty, or whitespace";
                }
                else if (value.ConstantValue is { HasValue: true, Value: string identifier }
                    && identifier.Contains('\0')
                    && Capabilities(KnownDialect(context, invocation)) is { RejectsNulIdentifiers: true })
                {
                    error = "MySQL-family identifiers cannot contain NUL";
                }
            }
            else if (parameter.Name == "path"
                && value.ConstantValue is { HasValue: true } path
                && !JsonPathGrammar.TryParse(path.Value as string, out _))
            {
                error = "JSON paths require $ followed by .property names or non-negative Int32 [indexes] without leading zeros";
            }
            else if (parameter.Name == "count" && ConstantInt(value) is < 0)
            {
                error = $"{invocation.TargetMethod.Name} must be non-negative";
            }
            else if (parameter.Type.TypeKind == TypeKind.Enum && value.ConstantValue is { HasValue: true } enumeration
                && parameter.Type.ToDisplayString() is not ("SqlQueryBuilderAot.Enums.WhereOperator"
                    or "SqlQueryBuilderAot.Enums.SortDirection" or "SqlQueryBuilderAot.Enums.JoinType" or "SqlQueryBuilderAot.Enums.JoinInclusivity")
                && !parameter.Type.GetMembers().OfType<IFieldSymbol>().Any(field => field.HasConstantValue && Equals(field.ConstantValue, enumeration.Value)))
            {
                error = $"Unknown {parameter.Type.Name}";
            }
            else if (parameter.Name is "property" or "properties" or "columns" or "referencedProperties" or "referencedColumns"
                or "configure" or "rows" or "values"
                && IsNullValue(value))
            {
                error = $"'{parameter.Name}' must not be null";
            }

            if (error is null && parameter.Name is "property" or "properties" or "columns" or "referencedProperties" or "referencedColumns")
            {
                var elements = ColumnElements(value);
                if (value is IArrayCreationOperation { Initializer: null, DimensionSizes.Length: 1 } array
                    && ConstantInt(array.DimensionSizes[0]) is > 0)
                {
                    error = "Column arrays must not contain default null names or selectors";
                }

                if (!elements.IsDefault && elements.Length == 0 && invocation.TargetMethod.Name != "OnConflict")
                {
                    error = "At least one column is required";
                }

                foreach (var item in elements.IsDefault ? ImmutableArray.Create(value) : elements)
                {
                    if (Unwrap(item).ConstantValue is { HasValue: true } constant
                        && (constant.Value is null || (constant.Value is string name && string.IsNullOrWhiteSpace(name))))
                    {
                        error = "Column names and selectors must not be null, empty, or whitespace";
                        break;
                    }

                    if (ColumnLambda(item) is { } lambda
                        && !TryProperty(lambda, out _, invocation.TargetMethod.ContainingType.Name == "INamedJoinedSelectQueryBuilder")
                        && !SupportsExpressionSelector(context, invocation, lambda))
                    {
                        error = "Select a direct public instance property or supported expression";
                        break;
                    }
                }
            }

            if (error is not null)
            {
                Report(context, Input, argument.Syntax.GetLocation(), error);
                return;
            }
        }

        if (Argument(invocation, "function") is { } function && ConstantInt(function.Value) is > 0 and <= 4
            && IsNull(Argument(invocation, "column") ?? Argument(invocation, "property")))
        {
            Report(context, Input, invocation.Syntax.GetLocation(), "Only COUNT can omit a column");
        }

        if (invocation.TargetMethod.Name is "Where" or "AndWhere" or "OrWhere"
            && Argument(invocation, "configure") is { } configure && ColumnLambda(configure.Value) is { } group
            && group.Body.Operations.All(operation => operation is IReturnOperation { ReturnedValue: null }))
        {
            Report(context, Input, configure.Syntax.GetLocation(), "A WHERE group must contain at least one condition");
        }
    }

    private static ImmutableArray<IOperation> ColumnElements(IOperation value) =>
        Unwrap(value) switch
        {
            IArrayCreationOperation { Initializer: { } initializer } => initializer.ElementValues,
            ICollectionExpressionOperation collection => collection.Elements,
            IArrayCreationOperation { Initializer: null, DimensionSizes.Length: 1 } array when ConstantInt(array.DimensionSizes[0]) == 0 => ImmutableArray<IOperation>.Empty,
            IInvocationOperation { TargetMethod.Name: "Empty" } call when call.TargetMethod.ContainingType.ToDisplayString() is "System.Array" or "System.Linq.Enumerable" => ImmutableArray<IOperation>.Empty,
            _ => default,
        };

    private static int? KnownSequenceLength(IOperation value)
    {
        var elements = ColumnElements(value);
        if (!elements.IsDefault && !elements.Any(element => element is ISpreadOperation))
        {
            return elements.Length;
        }

        return Unwrap(value) is IArrayCreationOperation { Initializer: null, DimensionSizes.Length: 1 } array
            ? ConstantInt(array.DimensionSizes[0])
            : null;
    }

    private static IAnonymousFunctionOperation? ColumnLambda(IOperation value) =>
        Unwrap(value) switch
        {
            IAnonymousFunctionOperation lambda => lambda,
            IDelegateCreationOperation { Target: IAnonymousFunctionOperation lambda } => lambda,
            _ => null,
        };

    private static bool TryProperty(IAnonymousFunctionOperation lambda, out IPropertySymbol? property, bool namedJoin = false)
    {
        var result = lambda.Body.Operations.OfType<IReturnOperation>().FirstOrDefault()?.ReturnedValue;
        if (result is IConversionOperation { OperatorMethod: null } conversion
            && (conversion.Type?.SpecialType == SpecialType.System_Object
                || (conversion.Type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable
                    && SymbolEqualityComparer.Default.Equals(nullable.TypeArguments[0], conversion.Operand.Type))))
        {
            result = conversion.Operand;
        }

        if (result is IPropertyReferenceOperation reference
            && IsModelPropertyOwner(reference.Instance, lambda.Symbol.Parameters.FirstOrDefault(), namedJoin)
            && reference.Property.GetMethod?.DeclaredAccessibility == Accessibility.Public
            && !reference.Property.IsStatic && !reference.Property.IsIndexer)
        {
            property = reference.Property;
            return true;
        }

        property = null;
        return false;
    }

    private static bool SupportsExpressionSelector(
        SyntaxNodeAnalysisContext context, IInvocationOperation invocation, IAnonymousFunctionOperation lambda)
    {
        if (invocation.TargetMethod.ContainingType.Name != "ISelectQueryBuilder"
            || invocation.TargetMethod.Name is not ("Where" or "AndWhere" or "OrWhere" or "OrderBy" or "OrderByDescending")
            || lambda.Syntax is not LambdaExpressionSyntax syntax
            || syntax.Body is not ExpressionSyntax body
            || lambda.Symbol.Parameters.FirstOrDefault() is not { } input)
        {
            return false;
        }

        return ProjectionError(body, input, context.SemanticModel, context.CancellationToken) is null;
    }

    private static bool IsModelPropertyOwner(IOperation? instance, IParameterSymbol? parameter, bool namedJoin)
    {
        if (instance is IParameterReferenceOperation owner)
        {
            return SymbolEqualityComparer.Default.Equals(owner.Parameter, parameter);
        }

        if (instance is not IPropertyReferenceOperation side
            || side.Instance is not IParameterReferenceOperation joined)
        {
            return false;
        }

        var type = side.Property.ContainingType;
        return ((side.Property.Name is "Left" or "Right" && IsJoinedRow(type))
            || (namedJoin && type.IsAnonymousType))
            && SymbolEqualityComparer.Default.Equals(joined.Parameter, parameter);
    }

    private static bool IsJoinedRow(INamedTypeSymbol type) =>
        type.Name == "JoinedRow" && type.Arity == 2
        && type.ContainingNamespace.ToDisplayString() == "SqlQueryBuilderAot.Models.Joins";

    private static bool TryColumnName(IOperation value, out string? name)
    {
        value = Unwrap(value);
        if (value.ConstantValue is { HasValue: true, Value: string text })
        {
            name = text;
            return true;
        }

        if (ColumnLambda(value) is { } lambda && TryProperty(lambda, out var property) && property is not null
            && !property.GetAttributes().Any(attribute => attribute.AttributeClass?.ToDisplayString()
                == "System.ComponentModel.DataAnnotations.Schema.NotMappedAttribute"))
        {
            name = ColumnName(property);
            return true;
        }

        name = null;
        return false;
    }

    private static bool TryColumns(IInvocationOperation call, out string[] names)
    {
        var argument = Argument(call, "columns") ?? Argument(call, "properties") ?? Argument(call, "wildcard") ?? Argument(call, "column")
            ?? Argument(call, "property") ?? (call.TargetMethod.Name == "Column" ? Argument(call, "name") : null);
        return TryColumns(argument, out names);
    }

    private static bool TryColumns(IArgumentOperation? argument, out string[] names)
    {
        names = [];
        if (argument is null)
        {
            return false;
        }

        var elements = ColumnElements(argument.Value);
        var values = elements.IsDefault ? ImmutableArray.Create(argument.Value) : elements;
        var result = new List<string>();
        foreach (var item in values)
        {
            if (!TryColumnName(item, out var name) || name is null)
            {
                return false;
            }

            result.Add(name);
        }

        names = result.ToArray();
        return true;
    }
}
