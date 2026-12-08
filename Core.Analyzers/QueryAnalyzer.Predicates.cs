// This file is part of SqlQueryBuilderAot.

namespace Core.Analyzers;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

public sealed partial class QueryAnalyzer
{
    private static void AnalyzeLiteralWildcards(SyntaxNodeAnalysisContext context, IInvocationOperation invocation)
    {
        if (invocation.TargetMethod.Name is not ("Where" or "AndWhere" or "OrWhere"))
        {
            return;
        }

        foreach (var argument in invocation.Arguments)
        {
            if (argument.Parameter is not { Name: "predicate" or "property" } parameter
                || !IsExpressionParameter(parameter.Type)
                || ColumnLambda(argument.Value) is not { Symbol.Parameters.Length: 1 } lambda)
            {
                continue;
            }

            var input = lambda.Symbol.Parameters[0];
            foreach (var syntax in lambda.Syntax.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                if (context.SemanticModel.GetOperation(syntax, context.CancellationToken) is not IInvocationOperation call
                    || call.TargetMethod.ContainingType.SpecialType != SpecialType.System_String
                    || call.TargetMethod.IsStatic || call.Instance is null || call.Arguments.Length != 1
                    || call.TargetMethod.Parameters[0].Type.SpecialType != SpecialType.System_String
                    || call.TargetMethod.Name is not ("StartsWith" or "EndsWith" or "Contains")
                    || Unwrap(call.Arguments[0].Value).ConstantValue is not { HasValue: true, Value: string value }
                    || value.Length == 0
                    || !call.Instance.DescendantsAndSelf().OfType<IParameterReferenceOperation>()
                        .Any(reference => SymbolEqualityComparer.Default.Equals(reference.Parameter, input)))
                {
                    continue;
                }

                var leading = value[0] is '*' or '%';
                var trailing = value[value.Length - 1] is '*' or '%';
                if ((call.TargetMethod.Name == "EndsWith" && leading)
                    || (call.TargetMethod.Name == "StartsWith" && trailing)
                    || (call.TargetMethod.Name == "Contains" && (leading || trailing)))
                {
                    Report(
                        context,
                        LiteralWildcard,
                        call.Arguments[0].Syntax.GetLocation(),
                        $"{call.TargetMethod.Name} treats '*' and '%' as literal characters, not wildcards");
                }
            }
        }
    }

    private static void AnalyzePredicates(SyntaxNodeAnalysisContext context, IInvocationOperation invocation)
    {
        foreach (var argument in invocation.Arguments)
        {
            if (argument.Parameter is not { Name: "predicate" } parameter || !IsExpressionParameter(parameter.Type))
            {
                continue;
            }

            if (IsNullValue(argument.Value))
            {
                Report(context, Predicate, argument.Syntax.GetLocation(), "A SQL predicate must not be null");
                continue;
            }

            if (ColumnLambda(argument.Value) is not { Symbol.Parameters.Length: 1 } lambda
                || lambda.Body.Operations.OfType<IReturnOperation>().FirstOrDefault()?.ReturnedValue is not { } body)
            {
                continue;
            }

            var analysis = new PredicateAnalysis(
                lambda.Symbol.Parameters[0],
                invocation.TargetMethod.ContainingType.Name == "INamedJoinedSelectQueryBuilder",
                context.SemanticModel,
                context.CancellationToken);
            if (analysis.Check(body) is { } unsupported)
            {
                var message = unsupported is IInvocationOperation call
                    ? $"Method '{call.TargetMethod.ToDisplayString()}' is not supported in this SQL predicate"
                    : "This expression is not supported in a SQL predicate";
                Report(
                    context,
                    Predicate,
                    unsupported.Syntax.GetLocation(),
                    message + "; use supported operators and methods, or evaluate row-independent code before constructing the predicate");
            }
        }
    }

    /// <summary>Checks the operation grammar accepted by the runtime predicate parser.</summary>
    /// <param name="input">The model or projected-row parameter.</param>
    /// <param name="namedJoin">Whether anonymous joined-row members identify model columns.</param>
    /// <param name="model">The semantic model used for scalar method validation.</param>
    /// <param name="token">The analysis cancellation token.</param>
    private sealed class PredicateAnalysis(IParameterSymbol input, bool namedJoin, SemanticModel model, CancellationToken token)
    {
        /// <summary>Finds the first unsupported operation in an inline boolean predicate.</summary>
        /// <param name="value">The predicate body.</param>
        /// <returns>The unsupported operation, or null when its shape is supported.</returns>
        internal IOperation? Check(IOperation value)
        {
            value = Normalize(value);
            if (value.ConstantValue.HasValue)
            {
                return value;
            }

            if (value.Type?.SpecialType == SpecialType.System_Boolean && this.IsCaptured(value))
            {
                return null;
            }

            switch (value)
            {
                case IBinaryOperation binary when IsBuiltInOperator(binary.OperatorMethod):
                    if (binary.OperatorKind is BinaryOperatorKind.ConditionalAnd or BinaryOperatorKind.ConditionalOr
                        && binary.OperatorMethod is null)
                    {
                        return this.Check(binary.LeftOperand) ?? this.Check(binary.RightOperand);
                    }

                    if (binary.OperatorKind is not (BinaryOperatorKind.Equals or BinaryOperatorKind.NotEquals
                        or BinaryOperatorKind.GreaterThan or BinaryOperatorKind.GreaterThanOrEqual
                        or BinaryOperatorKind.LessThan or BinaryOperatorKind.LessThanOrEqual))
                    {
                        return binary;
                    }

                    if (binary.OperatorKind is BinaryOperatorKind.Equals or BinaryOperatorKind.NotEquals
                        && binary.LeftOperand.Type?.SpecialType == SpecialType.System_Boolean)
                    {
                        if (IsBooleanPredicate(binary.LeftOperand) && this.IsCaptured(binary.RightOperand))
                        {
                            return this.Check(binary.LeftOperand);
                        }

                        if (IsBooleanPredicate(binary.RightOperand) && this.IsCaptured(binary.LeftOperand))
                        {
                            return this.Check(binary.RightOperand);
                        }
                    }

                    return this.Scalar(binary.LeftOperand) ?? this.Scalar(binary.RightOperand)
                        ?? (this.IsCaptured(binary.LeftOperand) && this.IsCaptured(binary.RightOperand) ? binary : null);
                case IUnaryOperation { OperatorKind: UnaryOperatorKind.Not, OperatorMethod: null, Type.SpecialType: SpecialType.System_Boolean } unary:
                    return this.Check(unary.Operand);
                case IPropertyReferenceOperation property when IsNullableProperty(property, "HasValue"):
                    return this.Scalar(property.Instance!);
                case IPropertyReferenceOperation { Type.SpecialType: SpecialType.System_Boolean } property:
                    return this.Scalar(property);
                case IConditionalOperation conditional when conditional.Type?.SpecialType == SpecialType.System_Boolean:
                    return this.Scalar(conditional);
                case IInvocationOperation call:
                    if (TryCollectionContains(call, out var collection, out var item))
                    {
                        return this.Collection(collection) ?? (this.IsColumn(item) ? null : item);
                    }

                    if (call.TargetMethod.ContainingType.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T
                        && call.TargetMethod.Name == "GetValueOrDefault" && call.Type?.SpecialType == SpecialType.System_Boolean)
                    {
                        return this.Scalar(call);
                    }

                    if (IsLike(call))
                    {
                        return this.Like(call);
                    }

                    return this.Scalar(call);
                default:
                    return value;
            }
        }

        private static bool IsBuiltInOperator(IMethodSymbol? method) =>
            method is null
            || method.ContainingType.SpecialType is SpecialType.System_String or SpecialType.System_Decimal
            || IsDateType(method.ContainingType);

        private static bool IsNullableProperty(IPropertyReferenceOperation property, string name) =>
            property.Property.Name == name
            && property.Property.ContainingType.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T;

        private static bool IsStringPredicate(IInvocationOperation call) =>
            call.TargetMethod.ContainingType.SpecialType == SpecialType.System_String
            && !call.TargetMethod.IsStatic && call.Instance is not null
            && call.TargetMethod.Name is "Contains" or "StartsWith" or "EndsWith"
            && call.Arguments.Length is 1 or 2
            && call.TargetMethod.Parameters[0].Type.SpecialType == SpecialType.System_String
            && (call.Arguments.Length == 1 || call.TargetMethod.Parameters[1].Type.ToDisplayString() == "System.StringComparison");

        private static bool IsLike(IInvocationOperation call)
        {
            var method = call.TargetMethod.ReducedFrom ?? call.TargetMethod;
            return method is { Name: "Like", IsStatic: true, Parameters.Length: 3 or 4 }
                && method.ContainingType.ToDisplayString() == "Microsoft.EntityFrameworkCore.DbFunctionsExtensions"
                && method.Parameters[0].Type.ToDisplayString() == "Microsoft.EntityFrameworkCore.DbFunctions"
                && method.Parameters[1].Type.SpecialType == SpecialType.System_String
                && method.Parameters[2].Type.SpecialType == SpecialType.System_String
                && (method.Parameters.Length == 3 || method.Parameters[3].Type.SpecialType == SpecialType.System_String);
        }

        private static bool IsBooleanPredicate(IOperation value) => Normalize(value) switch
        {
            IUnaryOperation { OperatorKind: UnaryOperatorKind.Not } => true,
            IBinaryOperation { OperatorKind: BinaryOperatorKind.ConditionalAnd or BinaryOperatorKind.ConditionalOr } => true,
            IPropertyReferenceOperation property => IsNullableProperty(property, "HasValue"),
            IInvocationOperation => true,
            _ => false,
        };

        private static IOperation Normalize(IOperation value)
        {
            while (true)
            {
                if (value is IParenthesizedOperation parenthesized)
                {
                    value = parenthesized.Operand;
                }
                else if (value is IConversionOperation { OperatorMethod: null } conversion
                    && (conversion.Type?.SpecialType == SpecialType.System_Object
                        || (conversion.IsImplicit && (conversion.Conversion.IsIdentity || conversion.Conversion.IsReference))
                        || (conversion.Type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable
                            && SymbolEqualityComparer.Default.Equals(nullable.TypeArguments[0], conversion.Operand.Type))))
                {
                    value = conversion.Operand;
                }
                else
                {
                    return value;
                }
            }
        }

        private static bool TryCollectionContains(IInvocationOperation call, out IOperation collection, out IOperation item)
        {
            collection = null!;
            item = null!;
            var method = call.TargetMethod.ReducedFrom ?? call.TargetMethod;
            if (method.Name != "Contains")
            {
                return false;
            }

            var declaringType = method.ContainingType;
            var sourceIndex = call.Instance is null ? 1 : 0;
            if (declaringType.ToDisplayString() == "System.Linq.Enumerable" && method.Parameters.Length == 2)
            {
                if (call.Arguments.Length != sourceIndex + 1)
                {
                    return false;
                }
            }
            else if (declaringType.ToDisplayString() == "System.MemoryExtensions"
                && method.Parameters.Length is 2 or 3 && call.Instance is null
                && (call.Arguments.Length == 2
                    || (call.Arguments.Length == 3
                        && call.Arguments[2].Value.ConstantValue is { HasValue: true, Value: null })))
            {
                var source = call.Arguments[0].Value;
                if (source is IConversionOperation { Operand.Type: IArrayTypeSymbol, Type: INamedTypeSymbol { MetadataName: "ReadOnlySpan`1", ContainingNamespace: { } ns } } conversion
                    && ns.ToDisplayString() == "System")
                {
                    collection = conversion.Operand;
                    item = call.Arguments[1].Value;
                    return true;
                }

                return false;
            }
            else if (call.Instance is not null && method.Parameters.Length == 1 && call.Arguments.Length == 1
                && declaringType.ContainingNamespace.ToDisplayString() == "System.Collections.Generic"
                && declaringType.OriginalDefinition.MetadataName is "List`1" or "HashSet`1" or "ICollection`1" or "ISet`1")
            {
                collection = call.Instance;
                item = call.Arguments[0].Value;
                return true;
            }
            else
            {
                return false;
            }

            collection = call.Instance ?? call.Arguments[0].Value;
            item = call.Arguments[sourceIndex].Value;
            return true;
        }

        private static bool IsAdditionalMath(IInvocationOperation call)
        {
            if (call.TargetMethod.ContainingType.ToDisplayString() != "System.Math")
            {
                return false;
            }

            var count = call.Arguments.Length;
            var supported = call.TargetMethod.Name switch
            {
                "Abs" or "Sqrt" or "Sign" or "Exp" or "Log10" or "Sin" or "Cos" or "Tan" or "Asin" or "Acos" or "Atan" => count == 1,
                "Pow" or "Atan2" or "Min" or "Max" => count == 2,
                "Log" => count is 1 or 2,
                _ => false,
            };
            return supported && call.Arguments.All(argument => argument.Value.Type is { } type && IsNumeric(type));
        }

        private static bool IsWideningPredicateConversion(ITypeSymbol source, ITypeSymbol target)
        {
            if (IsSafeCapturedConversion(source, target))
            {
                return true;
            }

            return target.SpecialType switch
            {
                SpecialType.System_Int32 => source.SpecialType is SpecialType.System_Byte or SpecialType.System_SByte
                    or SpecialType.System_Int16 or SpecialType.System_UInt16,
                SpecialType.System_Int64 => source.SpecialType is SpecialType.System_Byte or SpecialType.System_SByte
                    or SpecialType.System_Int16 or SpecialType.System_UInt16 or SpecialType.System_Int32 or SpecialType.System_UInt32,
                _ => false,
            };
        }

        private static bool IsStringEquals(IInvocationOperation call)
        {
            if (call.TargetMethod.ContainingType.SpecialType != SpecialType.System_String
                || call.TargetMethod.Name != "Equals")
            {
                return false;
            }

            var scalarCount = call.TargetMethod.IsStatic ? 2 : 1;
            return call.Arguments.Length >= scalarCount && call.Arguments.Length <= scalarCount + 1
                && call.TargetMethod.Parameters.Take(scalarCount).All(parameter => parameter.Type.SpecialType == SpecialType.System_String)
                && (call.Arguments.Length == scalarCount
                    || call.TargetMethod.Parameters[scalarCount].Type.ToDisplayString() == "System.StringComparison");
        }

        private static bool IsDateArithmetic(IInvocationOperation call) =>
            call.Instance is not null
            && call.Arguments.Length == 1
            && IsDateType(call.TargetMethod.ContainingType)
            && call.TargetMethod.Name is "AddDays" or "AddMonths" or "AddYears" or "AddHours" or "AddMinutes" or "AddSeconds";

        private bool IsCaptured(IOperation value)
        {
            value = Normalize(value);
            if (value.ConstantValue.HasValue)
            {
                return value is not IConversionOperation { OperatorMethod: not null };
            }

            return value switch
            {
                ILocalReferenceOperation => true,
                IParameterReferenceOperation parameter => !SymbolEqualityComparer.Default.Equals(parameter.Parameter, input),
                IInstanceReferenceOperation => true,
                IFieldReferenceOperation { Field.IsStatic: false, Instance: not null } field => this.IsCaptured(field.Instance),
                IFieldReferenceOperation { Field.Name: "Empty", Field.ContainingType.SpecialType: SpecialType.System_String } => true,
                IPropertyReferenceOperation { Property: { IsStatic: false, IsIndexer: false, GetMethod.DeclaredAccessibility: Accessibility.Public }, Instance: not null } property =>
                    this.IsCaptured(property.Instance),
                _ => false,
            };
        }

        private bool IsColumn(IOperation value)
        {
            value = Normalize(value);
            if (value is IPropertyReferenceOperation property)
            {
                if (IsNullableProperty(property, "Value"))
                {
                    return this.IsColumn(property.Instance!);
                }

                return property.Property is { IsStatic: false, IsIndexer: false, GetMethod.DeclaredAccessibility: Accessibility.Public }
                       && IsModelPropertyOwner(property.Instance, input, namedJoin);
            }

            return false;
        }

        private IOperation? Scalar(IOperation value)
        {
            value = Normalize(value);
            if (this.IsColumn(value) || this.IsCaptured(value))
            {
                return null;
            }

            switch (value)
            {
                case IPropertyReferenceOperation property when IsNullableProperty(property, "Value"):
                    return this.Scalar(property.Instance!);
                case IPropertyReferenceOperation property when IsNullableProperty(property, "HasValue"):
                    return this.Scalar(property.Instance!);
                case IPropertyReferenceOperation { Instance: not null } property
                    when (property.Property.ContainingType.SpecialType == SpecialType.System_String && property.Property.Name == "Length")
                        || (IsDateType(property.Property.ContainingType)
                            && property.Property.Name is "Year" or "Month" or "Day" or "Hour" or "Minute" or "Second"):
                    return this.Scalar(property.Instance);
                case IConditionalOperation conditional:
                    return this.ScalarBoolean(conditional.Condition)
                        ?? this.Scalar(conditional.WhenTrue) ?? (conditional.WhenFalse is { } otherwise ? this.Scalar(otherwise) : conditional);
                case IBinaryOperation binary when binary.Type?.SpecialType == SpecialType.System_Boolean:
                    return this.ScalarBoolean(binary);
                case IUnaryOperation { OperatorKind: UnaryOperatorKind.Not, OperatorMethod: null, Type.SpecialType: SpecialType.System_Boolean } unary:
                    return this.ScalarBoolean(unary);
                case IConversionOperation { OperatorMethod: null, Operand.Type: { } source, Type: { } target } conversion
                    when IsWideningPredicateConversion(source, target):
                    return this.Scalar(conversion.Operand);
                case IUnaryOperation { OperatorKind: UnaryOperatorKind.BitwiseNegation, OperatorMethod: null } unary
                    when IsSignedBitwiseType(unary.Type):
                    return this.Scalar(unary.Operand);
                case IBinaryOperation { OperatorMethod: null } bits when IsSignedBitwiseType(bits.Type)
                                                                         && bits.OperatorKind is BinaryOperatorKind.And or BinaryOperatorKind.Or or BinaryOperatorKind.ExclusiveOr:
                    return this.Scalar(bits.LeftOperand) ?? this.Scalar(bits.RightOperand);
                case ICoalesceOperation { ValueConversion.IsUserDefined: false } coalesce:
                    return this.Scalar(coalesce.Value) ?? this.Scalar(coalesce.WhenNull);
                case IBinaryOperation { IsChecked: false, Type: { } type } binary when IsNumeric(type)
                    && (binary.OperatorMethod is null || binary.OperatorMethod.ContainingType.SpecialType == SpecialType.System_Decimal)
                    && binary.OperatorKind is BinaryOperatorKind.Add or BinaryOperatorKind.Subtract or BinaryOperatorKind.Multiply or BinaryOperatorKind.Divide:
                    return this.Scalar(binary.LeftOperand) ?? this.Scalar(binary.RightOperand);
                case IInvocationOperation call when IsDateArithmetic(call):
                    return this.IsColumn(call.Instance!) && this.IsCaptured(call.Arguments[0].Value) ? null : call;
                case IInvocationOperation { Instance: not null } call
                    when call.TargetMethod.ContainingType.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T
                        && call.TargetMethod.Name == "GetValueOrDefault" && call.Arguments.Length <= 1
                        && IsNullableHelperType(call.TargetMethod.ContainingType.TypeArguments[0]):
                    return this.Scalar(call.Instance) ?? call.Arguments.Select(argument => this.Scalar(argument.Value)).FirstOrDefault(error => error is not null);
                case IInvocationOperation call when call.TargetMethod.ContainingType.ToDisplayString() == "System.Math"
                    && call.TargetMethod.Name is "Floor" or "Ceiling" or "Truncate" or "Round":
                    return call.Syntax is InvocationExpressionSyntax mathSyntax && SupportedMathCall(call.TargetMethod, mathSyntax, model, token)
                        ? this.Scalar(call.Arguments[0].Value)
                        : call;
                case IInvocationOperation call when IsAdditionalMath(call):
                    return call.Arguments.Select(argument => this.Scalar(argument.Value)).FirstOrDefault(error => error is not null);
                case IInvocationOperation call when IsStringEquals(call):
                    return this.StringEquals(call);
                case IInvocationOperation call when call.TargetMethod.ContainingType.SpecialType == SpecialType.System_String
                    && call.TargetMethod.IsStatic && call.TargetMethod.Name is "IsNullOrEmpty" or "IsNullOrWhiteSpace"
                    && call.Arguments.Length == 1:
                    return this.Scalar(call.Arguments[0].Value);
                case IInvocationOperation { Instance: not null } call
                    when call.TargetMethod.ContainingType.SpecialType == SpecialType.System_String
                        && call.TargetMethod.Name is "ToLower" or "ToLowerInvariant" or "ToUpper" or "ToUpperInvariant" or "Trim"
                        && call.Arguments.Length == 0:
                    return this.Scalar(call.Instance);
                case IInvocationOperation { Instance: not null } call
                    when call.TargetMethod.ContainingType.SpecialType == SpecialType.System_String
                        && call.TargetMethod.Name == "Substring" && call.Arguments.Length is 1 or 2:
                    return this.Scalar(call.Instance) ?? call.Arguments.Select(argument =>
                        this.IsNonNegativeCapturedInt(argument.Value) ? null : argument.Value).FirstOrDefault(error => error is not null);
                case IInvocationOperation call when IsStringPredicate(call):
                    return this.StringPredicate(call);
                case IInvocationOperation { Instance: not null } call
                    when call.TargetMethod.ContainingType.SpecialType == SpecialType.System_String:
                    return call.Syntax is InvocationExpressionSyntax stringSyntax && IsSupportedStringMethod(call.TargetMethod, stringSyntax, model, token)
                        ? this.Scalar(call.Instance)
                        : call;
                default:
                    return value;
            }
        }

        private IOperation? StringPredicate(IInvocationOperation call)
        {
            var argument = call.Arguments[0].Value;
            return this.Scalar(call.Instance!)
                ?? (this.IsCaptured(argument) && argument.ConstantValue is not { HasValue: true, Value: null } ? null : argument)
                ?? (call.Arguments.Length == 2 && !this.IsComparisonMode(call.Arguments[1].Value) ? call : null);
        }

        private IOperation? ScalarBoolean(IOperation value)
        {
            value = Normalize(value);
            if (value is IUnaryOperation { OperatorKind: UnaryOperatorKind.Not, OperatorMethod: null } unary)
            {
                return this.ScalarBoolean(unary.Operand);
            }

            if (value is IBinaryOperation binary)
            {
                if (binary.OperatorKind is BinaryOperatorKind.ConditionalAnd or BinaryOperatorKind.ConditionalOr
                    && binary.OperatorMethod is null)
                {
                    return this.ScalarBoolean(binary.LeftOperand) ?? this.ScalarBoolean(binary.RightOperand);
                }

                if (binary.OperatorKind is BinaryOperatorKind.Equals or BinaryOperatorKind.NotEquals
                    or BinaryOperatorKind.GreaterThan or BinaryOperatorKind.GreaterThanOrEqual
                    or BinaryOperatorKind.LessThan or BinaryOperatorKind.LessThanOrEqual
                    && IsBuiltInOperator(binary.OperatorMethod)
                    && binary.LeftOperand.Type?.SpecialType != SpecialType.System_String
                    && binary.RightOperand.Type?.SpecialType != SpecialType.System_String)
                {
                    return this.Scalar(binary.LeftOperand) ?? this.Scalar(binary.RightOperand);
                }

                return binary;
            }

            return this.Scalar(value);
        }

        private IOperation? StringEquals(IInvocationOperation call)
        {
            var scalarCount = call.TargetMethod.IsStatic ? 2 : 1;
            if (call.Instance is not null && this.Scalar(call.Instance) is { } instanceError)
            {
                return instanceError;
            }

            for (var index = 0; index < scalarCount; index++)
            {
                if (this.Scalar(call.Arguments[index].Value) is { } error)
                {
                    return error;
                }
            }

            return call.Arguments.Length > scalarCount && !this.IsComparisonMode(call.Arguments[scalarCount].Value) ? call : null;
        }

        private bool IsComparisonMode(IOperation value) =>
            this.IsCaptured(value)
            && (value.ConstantValue is not { HasValue: true } constant || constant.Value is 4 or 5);

        private bool IsNonNegativeCapturedInt(IOperation value) =>
            value.Type?.SpecialType == SpecialType.System_Int32 && this.IsCaptured(value)
            && (value.ConstantValue is not { HasValue: true } constant || constant.Value is int and >= 0);

        private IOperation? Like(IInvocationOperation call)
        {
            var start = call.Instance is null ? 1 : 0;
            if (call.Arguments.Length < start + 2)
            {
                return call;
            }

            var error = this.Scalar(call.Arguments[start].Value) ?? this.Scalar(call.Arguments[start + 1].Value);
            if (error is not null || call.Arguments.Length == start + 2)
            {
                return error;
            }

            var escape = call.Arguments[start + 2].Value;
            if (this.IsCaptured(escape) && (escape.ConstantValue is not { HasValue: true } constant
                || constant.Value is string { Length: 1 }))
            {
                return null;
            }

            return call;
        }

        private IOperation? Collection(IOperation value)
        {
            value = Normalize(value);
            if (value is IArrayCreationOperation { Initializer: { } initializer })
            {
                if (initializer.ElementValues.Length == 0)
                {
                    return value;
                }

                return initializer.ElementValues.FirstOrDefault(element =>
                    !this.IsCaptured(element) || element.ConstantValue is { HasValue: true, Value: null });
            }

            return this.IsCaptured(value) && value.ConstantValue is not { HasValue: true, Value: null } ? null : value;
        }
    }
}
