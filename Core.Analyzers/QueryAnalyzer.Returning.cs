// This file is part of SqlQueryBuilderAot.

namespace Core.Analyzers;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

public sealed partial class QueryAnalyzer
{
    private static void AnalyzeReturning(SyntaxNodeAnalysisContext context, IInvocationOperation invocation)
    {
        if (invocation.TargetMethod.Name != "Returning")
        {
            return;
        }

        var database = KnownDialect(context, invocation);
        var returningInterface = BuilderCalls(invocation).Last().TargetMethod.Name switch
        {
            "CreateInsert" => "IInsertReturningDialect",
            "CreateUpdate" => "IUpdateReturningDialect",
            "CreateDelete" => "IDeleteReturningDialect",
            _ => null,
        };
        if (Capabilities(database) is not null && returningInterface is not null
            && KnownDialectValue(context, invocation)?.Type is { } dialectType
            && !dialectType.AllInterfaces.Any(contract => contract.ToDisplayString()
                == "SqlQueryBuilderAot.Interfaces.Dialects.Returning." + returningInterface))
        {
            Report(context, Returning, invocation.Syntax.GetLocation(), $"{database} does not support RETURNING");
            return;
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        IOperation? current = invocation;
        while (current is IInvocationOperation call && IsBuilderMethod(call.TargetMethod))
        {
            var isCurrent = ReferenceEquals(call, invocation);
            if (call.TargetMethod.Name == "Returning")
            {
                var argument = Argument(call, "columns") ?? Argument(call, "properties");
                if (argument is not null)
                {
                    var value = Unwrap(argument.Value);
                    var elements = value switch
                    {
                        IArrayCreationOperation { Initializer: { } initializer } => initializer.ElementValues,
                        ICollectionExpressionOperation collection => collection.Elements,
                        _ => default,
                    };
                    if (isCurrent
                        && (IsNullValue(value)
                            || (!elements.IsDefault && elements.Length == 0)
                            || (value is IArrayCreationOperation { Initializer: null, DimensionSizes.Length: 1 } array
                                && ConstantInt(array.DimensionSizes[0]) == 0)
                            || (value is IInvocationOperation { TargetMethod.Name: "Empty" } empty
                                && empty.TargetMethod.ContainingType.ToDisplayString() == "System.Array")))
                    {
                        Report(context, Returning, invocation.Syntax.GetLocation(), "RETURNING requires at least one column");
                        return;
                    }

                    if (!elements.IsDefault)
                    {
                        foreach (var element in elements)
                        {
                            var item = Unwrap(element);
                            string? name = null;
                            if (item.ConstantValue is { HasValue: true } constant)
                            {
                                name = constant.Value as string;
                                if (string.IsNullOrWhiteSpace(name))
                                {
                                    if (!isCurrent)
                                    {
                                        continue;
                                    }

                                    Report(context, Returning, invocation.Syntax.GetLocation(), "RETURNING column names must not be null, empty, or whitespace");
                                    return;
                                }
                            }
                            else
                            {
                                var lambda = item as IAnonymousFunctionOperation
                                    ?? (item as IDelegateCreationOperation)?.Target as IAnonymousFunctionOperation;
                                if (lambda is not null)
                                {
                                    var result = lambda.Body.Operations.OfType<IReturnOperation>().FirstOrDefault()?.ReturnedValue;
                                    if (result is null
                                        || Unwrap(result) is not IPropertyReferenceOperation
                                            { Instance: IParameterReferenceOperation owner } property
                                        || !SymbolEqualityComparer.Default.Equals(owner.Parameter, lambda.Symbol.Parameters.FirstOrDefault())
                                        || property.Property.GetMethod?.DeclaredAccessibility != Accessibility.Public
                                        || property.Property.IsIndexer)
                                    {
                                        if (!isCurrent)
                                        {
                                            continue;
                                        }

                                        Report(context, Returning, invocation.Syntax.GetLocation(), "RETURNING requires direct public model properties");
                                        return;
                                    }

                                    name = ColumnName(property.Property);
                                }
                            }

                            if (name is not null && (isCurrent ? !names.Add(name) : names.Contains(name)))
                            {
                                Report(context, Returning, invocation.Syntax.GetLocation(), $"Duplicate RETURNING column '{name}'");
                                return;
                            }
                        }
                    }
                }
            }

            current = call.Instance;
        }
    }
}
