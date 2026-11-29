// This file is part of SqlQueryBuilderAot.

namespace Core.Analyzers;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

/// <summary>Gets or sets the QueryAnalyzer value.</summary>
public sealed partial class QueryAnalyzer
{
    /// <summary>Gets or sets the AnalyzeCondition value.</summary>
    /// <param name="context">The context value.</param>
    /// <param name="invocation">The invocation value.</param>
    private static void AnalyzeCondition(SyntaxNodeAnalysisContext context, IInvocationOperation invocation)
    {
        var opArg = Argument(invocation, "operator");
        if (opArg?.Parameter?.Type.ToDisplayString() != "SqlQueryBuilderAot.Enums.WhereOperator"
            || ConstantInt(opArg.Value) is not { } op)
        {
            return;
        }

        var name = invocation.TargetMethod.Name;
        if (name is "WhereColumns" or "WhereSubquery")
        {
            if (op is < 0 or > 5)
            {
                Report(context, Condition, opArg.Syntax.GetLocation(), "This comparison requires a scalar comparison operator");
            }

            return;
        }

        if (name is not ("Where" or "AndWhere" or "OrWhere" or "Having" or "WhereJsonText" or "AddConstraint"))
        {
            return;
        }

        var value = Argument(invocation, "value");
        var upper = Argument(invocation, "upperBound");
        string? error = null;
        if (op is < 0 or > 10)
        {
            error = "Unknown WHERE operator";
        }
        else if (op == 8 && (IsNull(value) || IsNull(upper)))
        {
            error = "BETWEEN requires non-null lower and upper bounds";
        }
        else if (op != 8 && upper is not null
            && (Unwrap(upper.Value).ConstantValue is { HasValue: true, Value: not null }
                || IsDatabaseNullValue(upper.Value)))
        {
            error = "An upper bound is only allowed with BETWEEN";
        }
        else if (op is 9 or 10 && value is not null && Unwrap(value.Value).ConstantValue is { HasValue: true, Value: not null })
        {
            error = "IS NULL and IS NOT NULL do not accept a value";
        }
        else if (op is 2 or 3 or 4 or 5 or 6 && IsNull(value))
        {
            error = "This operator requires a non-null value";
        }
        else if (op == 6 && value is not null && !IsNull(value)
                 && Unwrap(value.Value).Type is { SpecialType: not (SpecialType.System_String or SpecialType.System_Object), IsSealed: true } type && type.TypeKind != TypeKind.Dynamic)
        {
            error = "LIKE requires a string pattern";
        }
        else if (op == 7 && value is not null && IsInvalidInValue(value.Value))
        {
            error = "IN requires a non-empty collection without null or DBNull.Value elements";
        }
        else if (name == "WhereJsonText" && op != 7
            && ((value is not null && !IsNull(value) && IsKnownNonString(value.Value))
                || (upper is not null && !IsNull(upper) && IsKnownNonString(upper.Value))))
        {
            error = "JSON text comparisons require string values";
        }

        if (error is not null)
        {
            Report(context, Condition, invocation.Syntax.GetLocation(), error);
        }
    }

    private static bool IsKnownNonString(IOperation value) =>
        Unwrap(value).Type is { SpecialType: not (SpecialType.System_String or SpecialType.System_Object), IsSealed: true } type
        && type.TypeKind != TypeKind.Dynamic;

    /// <summary>Gets or sets the IsInvalidInValue value.</summary>
    /// <param name="value">The value value.</param>
    /// <returns>The operation result.</returns>
    private static bool IsInvalidInValue(IOperation value)
    {
        value = Unwrap(value);
        if (IsNullValue(value) || value.Type?.SpecialType == SpecialType.System_String)
        {
            return true;
        }

        if (value is IArrayCreationOperation array)
        {
            if (array.Initializer is { } initializer)
            {
                return initializer.ElementValues.Length == 0
                       || initializer.ElementValues.Any(IsNullValue);
            }

            return array.DimensionSizes.Length == 1 && (ConstantInt(array.DimensionSizes[0]) == 0
                || (ConstantInt(array.DimensionSizes[0]) is > 0 && array.Type is IArrayTypeSymbol arrayType
                    && (arrayType.ElementType.IsReferenceType || arrayType.ElementType is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T })));
        }

        if (value is ICollectionExpressionOperation collection)
        {
            return collection.Elements.Length == 0 || collection.Elements.Any(IsNullValue);
        }

        if (value is IInvocationOperation { TargetMethod.Name: "Empty" } call
            && call.TargetMethod.ContainingType.ToDisplayString() is "System.Array" or "System.Linq.Enumerable"
            && call.Arguments.Length == 0)
        {
            return true;
        }

        return value.Type is { IsSealed: true } type && type.SpecialType != SpecialType.System_Object
                                                     && !type.AllInterfaces.Any(item => item.ToDisplayString() == "System.Collections.IEnumerable");
    }

    private static void AnalyzeOrdering(SyntaxNodeAnalysisContext context, IInvocationOperation invocation)
    {
        if (invocation.TargetMethod.Name is "OrderBy" or "Column"
            && Argument(invocation, "direction") is { } direction
            && direction.Parameter?.Type.ToDisplayString() == "SqlQueryBuilderAot.Enums.SortDirection"
            && ConstantInt(direction.Value) is < 0 or > 1)
        {
            context.ReportDiagnostic(Diagnostic.Create(Ordering, direction.Syntax.GetLocation()));
        }
    }
}
