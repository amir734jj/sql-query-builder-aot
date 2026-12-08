// This file is part of SqlQueryBuilderAot.

namespace Core.Analyzers;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

public sealed partial class QueryAnalyzer
{
    private static bool IsFilter(IInvocationOperation call) => call.TargetMethod.Name is
        "Where" or "AndWhere" or "OrWhere" or "WhereJsonText" or "WhereColumns"
        or "WhereRaw" or "AndWhereRaw" or "OrWhereRaw"
        or "WhereExists" or "WhereNotExists" or "OrWhereExists" or "OrWhereNotExists"
        or "WhereSubquery" or "WhereInSubquery";

    private static void AnalyzeFilterOrder(SyntaxNodeAnalysisContext context, IInvocationOperation invocation)
    {
        var method = invocation.TargetMethod;
        if (method.Name is not ("Where" or "AndWhere" or "OrWhere" or "WhereRaw" or "AndWhereRaw" or "OrWhereRaw")
            || method.ContainingType.Name is not ("ISelectQueryBuilder" or "IJoinedSelectQueryBuilder"
                or "INamedJoinedSelectQueryBuilder" or "IProjectedSelectQueryBuilder"))
        {
            return;
        }

        var calls = BuilderCalls(invocation).Skip(1).ToArray();
        var boundary = Array.FindIndex(calls, call =>
            call.TargetMethod.Name == "Select" && Argument(call, "projection") is not null);
        var previous = boundary >= 0 ? calls.Take(boundary) : calls.AsEnumerable();
        if (boundary < 0 && (calls.Length == 0 || !IsFactoryMethod(calls[calls.Length - 1].TargetMethod)
            || calls[calls.Length - 1].TargetMethod.Name != "CreateSelect"))
        {
            return;
        }

        var hasFilter = previous.Any(IsFilter);
        var message = method.Name switch
        {
            "Where" or "WhereRaw" when hasFilter => $"{method.Name} adds another AND condition; use {(method.Name == "WhereRaw" ? "AndWhereRaw" : "AndWhere")} to make this explicit",
            "AndWhere" or "OrWhere" or "AndWhereRaw" or "OrWhereRaw" when !hasFilter =>
                $"{method.Name} has no preceding filter; use {(method.Name.EndsWith("Raw", StringComparison.Ordinal) ? "WhereRaw" : "Where")} for the first condition",
            _ => null,
        };
        if (message is not null)
        {
            var location = invocation.Syntax is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax access }
                ? access.Name.GetLocation()
                : invocation.Syntax.GetLocation();
            Report(context, FilterOrder, location, message);
        }
    }

    private static void AnalyzeMixedFilterPrecedence(SyntaxNodeAnalysisContext context, IInvocationOperation invocation)
    {
        if (!IsFilter(invocation) || FilterUsesOr(invocation) != false)
        {
            return;
        }

        var previous = BuilderCalls(invocation).Skip(1)
            .TakeWhile(call => call.TargetMethod.Name != "Select" || Argument(call, "projection") is null)
            .Where(IsFilter).ToArray();
        if (previous.Length < 2 || FilterUsesOr(previous[0]) != true)
        {
            return;
        }

        var location = invocation.Syntax is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax access }
            ? access.Name.GetLocation()
            : invocation.Syntax.GetLocation();
        Report(
            context,
            MixedFilterPrecedence,
            location,
            "AND binds more tightly than OR; use an explicit condition group if the earlier OR should be evaluated first");
    }

    private static bool? FilterUsesOr(IInvocationOperation call)
    {
        if (call.TargetMethod.Name is "OrWhere" or "OrWhereRaw" or "OrWhereExists" or "OrWhereNotExists")
        {
            return true;
        }

        if (Argument(call, "or") is { } argument)
        {
            return Unwrap(argument.Value).ConstantValue is { HasValue: true, Value: bool value } ? value : null;
        }

        return false;
    }

    private static void AnalyzeUnorderedLimit(SyntaxNodeAnalysisContext context, IInvocationOperation invocation)
    {
        var method = invocation.TargetMethod;
        var projection = method.Name == "Select" && Argument(invocation, "projection") is not null;
        if ((method.Name != "Build" && !projection)
            || method.ContainingType.Name is not ("ISelectQueryBuilder" or "IJoinedSelectQueryBuilder"
                or "INamedJoinedSelectQueryBuilder" or "IProjectedSelectQueryBuilder"))
        {
            return;
        }

        var calls = BuilderCalls(invocation).Skip(1).ToArray();
        var boundary = Array.FindIndex(calls, call =>
            call.TargetMethod.Name == "Select" && Argument(call, "projection") is not null);
        if (boundary < 0 && (calls.Length == 0 || !IsFactoryMethod(calls[calls.Length - 1].TargetMethod)
            || calls[calls.Length - 1].TargetMethod.Name != "CreateSelect"))
        {
            return;
        }

        var current = boundary >= 0 ? calls.Take(boundary).ToArray() : calls;
        var limit = current.FirstOrDefault(call => call.TargetMethod.Name == "Limit");
        if (limit is null || ConstantInt(Argument(limit, "count")?.Value) is <= 0
            || current.Any(call => call.TargetMethod.Name is "OrderBy" or "OrderByDescending"))
        {
            return;
        }

        var location = limit.Syntax is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax access }
            ? access.Name.GetLocation()
            : limit.Syntax.GetLocation();
        Report(context, UnorderedLimit, location, "LIMIT without ORDER BY may return an unpredictable set of rows");
    }

    private static void AnalyzeShape(SyntaxNodeAnalysisContext context, IInvocationOperation invocation)
    {
        var calls = BuilderCalls(invocation).ToArray();
        var root = calls[calls.Length - 1];
        var complete = IsFactoryMethod(root.TargetMethod);
        var name = invocation.TargetMethod.Name;
        var family = invocation.TargetMethod.ContainingType.Name;
        var database = KnownDialect(context, invocation);
        string? error = null;
        if (name is "Limit" or "Offset"
            && calls.Skip(1)
                .TakeWhile(call => call.TargetMethod.Name != "Select" || Argument(call, "projection") is null)
                .Any(call => call.TargetMethod.Name == name))
        {
            error = $"{name.ToUpperInvariant()} can only be specified once per query";
        }
        else if (name is "From" or "FromSubquery" && calls.Skip(1).Any(call => call.TargetMethod.Name is "Join" or "JoinSubquery"))
        {
            error = "The source cannot be changed after adding joins";
        }
        else if (name is "From" or "FromSubquery"
            && calls.Skip(1).Any(call => call.TargetMethod.Name is "From" or "FromSubquery"))
        {
            error = "The source can only be specified once per query";
        }
        else if (name == "Table" && family != "IAlterTableQueryBuilder"
            && (calls.Skip(1).Any(call => call.TargetMethod.Name == "Table")
                || (complete && root.TargetMethod.IsGenericMethod)))
        {
            error = "The table can only be specified once per query";
        }
        else if (name == "PrimaryKey" && calls.Skip(1).Any(call => call.TargetMethod.Name == "PrimaryKey"))
        {
            error = "The primary key can only be specified once per table";
        }
        else if (name == "Default"
            && ((family.StartsWith("ICreateTable", StringComparison.Ordinal)
                    && TryColumns(invocation, out var defaultColumns)
                    && calls.Skip(1).Any(call => call.TargetMethod.Name == "Default"
                        && TryColumns(call, out var previousColumns)
                        && defaultColumns.SequenceEqual(previousColumns, StringComparer.Ordinal)))
                || (family == "IAlterTableColumnQueryBuilder"
                    && calls.Skip(1).Any(call => call.TargetMethod.Name == "Default"))))
        {
            error = "A default can only be specified once per column";
        }
        else if (name == "Select" && Argument(invocation, "projection") is not null
            && calls.Skip(1).Any(call => call.TargetMethod.Name is "Select" or "SelectAll" or "SelectColumn" or "SelectSubquery" or "SelectJsonText"))
        {
            error = "A typed projection must be the first selection";
        }
        else if (name == "DoUpdate" && calls.Skip(1).FirstOrDefault()?.TargetMethod.Name == "OnConflict"
            && TryColumns(calls[1], out var target) && target.Length == 0)
        {
            error = "DO UPDATE requires a nonempty conflict target";
        }
        else if (name == "SetFromInserted" && complete && root.TargetMethod.Name == "CreateInsert"
            && TryColumns(invocation, out var incoming) && TryInsertedColumns(calls, out var inserted))
        {
            var missing = incoming.FirstOrDefault(column => !inserted.Any(source => database is null
                ? StringComparer.OrdinalIgnoreCase.Equals(source, column)
                : SameColumn(source, column, database)));
            if (missing is not null)
            {
                error = $"Incoming column '{missing}' must appear in the INSERT list";
            }
        }
        else if (name == "Values" && Argument(invocation, "values") is { } values)
        {
            var count = KnownSequenceLength(values.Value);
            if (count is not null)
            {
                if (count == 0)
                {
                    error = "INSERT requires at least one value";
                }
                else if (complete && TryInsertedColumns(calls, out var columns) && columns.Length != count)
                {
                    error = "Every INSERT row must match the number of columns";
                }
            }
        }
        else if (name == "Values" && Argument(invocation, "rows") is { } rows)
        {
            var elements = ColumnElements(rows.Value);
            if (!elements.IsDefault && (elements.Length == 0 || elements.Any(IsNullValue)))
            {
                error = "INSERT requires nonempty rows without null row objects";
            }
            else if (Unwrap(rows.Value) is IArrayCreationOperation
                { Initializer: null, Type: IArrayTypeSymbol { ElementType.IsReferenceType: true } }
                && KnownSequenceLength(rows.Value) is > 0)
            {
                error = "INSERT rows must not contain default null row objects";
            }
        }

        if (error is null && name is "Value" or "ValueJson" or "Columns" or "Set" or "SetJson" or "SetJsonPath" or "SetFromInserted" or "Column" or "OnConflict"
            or "PrimaryKey" or "Unique" or "ForeignKey" or "AddPrimaryKey" or "AddUnique" or "AddForeignKey"
            && TryColumns(invocation, out var current) && current.All(column => !string.IsNullOrWhiteSpace(column)))
        {
            var tableOrIndex = family.StartsWith("ICreateTable", StringComparison.Ordinal) || family.StartsWith("ICreateIndex", StringComparison.Ordinal);
            var constraint = name is "PrimaryKey" or "Unique" or "ForeignKey" or "AddPrimaryKey" or "AddUnique" or "AddForeignKey";
            var write = family.Contains("Insert") || family.StartsWith("IUpsert", StringComparison.Ordinal) || family.StartsWith("IUpdate", StringComparison.Ordinal);
            if (tableOrIndex || constraint || write)
            {
                var previous = new List<string>();
                foreach (var call in calls.Skip(1))
                {
                    var earlier = call.TargetMethod.Name;
                    var sameList = name switch
                    {
                        "Value" or "ValueJson" or "Columns" => earlier is "Value" or "ValueJson" or "Columns",
                        "Set" or "SetJson" or "SetFromInserted" => earlier is "Set" or "SetJson" or "SetJsonPath" or "SetFromInserted",
                        "SetJsonPath" => earlier == "Set",
                        "Column" => earlier == "Column",
                        _ => false,
                    };
                    if (sameList && TryColumns(call, out var names))
                    {
                        previous.AddRange(names);
                    }
                }

                foreach (var column in current)
                {
                    if (previous.Any(existing => tableOrIndex || constraint ? StringComparer.OrdinalIgnoreCase.Equals(existing, column) : SameColumn(existing, column, database)))
                    {
                        error = $"Duplicate or incompatible assignment for column '{column}'";
                        break;
                    }

                    previous.Add(column);
                }
            }
        }

        if (error is null && complete && name == "Build")
        {
            error = ValidateCompleteShape(context, invocation, calls, root, database);
        }

        INamedTypeSymbol? source = null;
        if (root.TargetMethod is { Name: "CreateSelect" } rootMethod && rootMethod.TypeArguments.Length == 1)
        {
            source = rootMethod.TypeArguments[0] as INamedTypeSymbol;
        }

        if (error is null && complete && source is not null && family != "IProjectedSelectQueryBuilder"
            && name is "Build" or "Where" or "OrderBy" or "OrderByDescending")
        {
            foreach (var reference in name == "Build" ? calls : calls.Take(1))
            {
                foreach (var parameter in reference.TargetMethod.Parameters.Where(parameter => parameter.Name is "property" or "properties"))
                {
                    var selector = parameter.Type is IArrayTypeSymbol array ? array.ElementType : parameter.Type;
                    if (selector is INamedTypeSymbol expression
                        && expression.Name == "Expression"
                        && expression.TypeArguments.Length == 1
                        && expression.TypeArguments[0] is INamedTypeSymbol { TypeArguments.Length: > 1 } function
                        && function.TypeArguments[0] is INamedTypeSymbol model
                                                                                                                                                      && !IsJoinedRow(model)
                                                                                                                                                      && !(reference.TargetMethod.ContainingType.Name == "INamedJoinedSelectQueryBuilder" && model.IsAnonymousType)
                                                                                                                                                      && !SymbolEqualityComparer.Default.Equals(source, model)
                                                                                                                                                      && !calls.Any(call => call.TargetMethod.Name is "Join" or "JoinSubquery"
                                                                                                                                                                            && SymbolEqualityComparer.Default.Equals(model, call.TargetMethod.TypeArguments.LastOrDefault())))
                    {
                        error = $"Model '{model.Name}' must be joined before it can be referenced";
                        break;
                    }
                }
            }
        }

        if (error is not null)
        {
            Report(context, Shape, invocation.Syntax.GetLocation(), error);
        }
    }

    private static void AnalyzePipelineBuild(SyntaxNodeAnalysisContext context, IInvocationOperation invocation)
    {
        var configure = Argument(invocation, "configure")?.Syntax as ArgumentSyntax;
        var expression = configure?.Expression is LambdaExpressionSyntax lambda
            ? lambda.Body switch
            {
                ExpressionSyntax body => body,
                BlockSyntax block when block.Statements.Count == 1
                    && block.Statements[0] is ReturnStatementSyntax { Expression: { } returned } => returned,
                _ => null,
            }
            : null;
        var value = expression is null
            ? Argument(invocation, "builder")?.Value
            : context.SemanticModel.GetOperation(expression, context.CancellationToken);
        if (value is null || Unwrap(value) is not IInvocationOperation builder)
        {
            return;
        }

        var calls = BuilderCalls(builder).ToArray();
        if (calls.Length == 0 || !IsFactoryMethod(calls[calls.Length - 1].TargetMethod)
            || calls[calls.Length - 1].TargetMethod.Name != "CreateSelect")
        {
            return;
        }

        var error = ValidateCompleteShape(context, builder, calls, calls[calls.Length - 1], KnownDialect(context, builder));
        if (error is not null)
        {
            Report(context, Shape, builder.Syntax.GetLocation(), error);
        }
    }

    private static bool TryInsertedColumns(IEnumerable<IInvocationOperation> calls, out string[] columns)
    {
        var names = new List<string>();
        foreach (var call in calls.Where(call => call.TargetMethod.Name is "Value" or "ValueJson" or "Columns"))
        {
            if (!TryColumns(call, out var selected))
            {
                columns = [];
                return false;
            }

            names.AddRange(selected);
        }

        columns = names.ToArray();
        return true;
    }

    private static string? ValidateCompleteShape(
        SyntaxNodeAnalysisContext context,
        IInvocationOperation invocation,
        IInvocationOperation[] calls,
        IInvocationOperation root,
        string? database)
    {
        var kind = root.TargetMethod.Name;
        var hasTable = root.TargetMethod.IsGenericMethod || calls.Any(call => call.TargetMethod.Name is "Table" or "Into" or "From" or "FromSubquery");
        if (kind is "CreateSelect" or "CreateIndex" or "CreateTable" or "CreateDropTable" && !hasTable)
        {
            return "A table must be specified";
        }

        if (kind == "CreateDropIndex" && !hasTable && Capabilities(database) is { DropIndexRequiresTable: true })
        {
            return $"{database} DROP INDEX requires the indexed table";
        }

        if (kind == "CreateDropIndex"
            && !root.TargetMethod.IsGenericMethod
            && Argument(root, "schema")?.Value.ConstantValue is { HasValue: true, Value: string indexSchema }
            && calls.FirstOrDefault(call => call.TargetMethod.Name == "Table") is { } indexedTable
            && Argument(indexedTable, "schema")?.Value.ConstantValue is { HasValue: true, Value: string tableSchema }
            && indexSchema != tableSchema)
        {
            return "The index and table schemas must match";
        }

        if (kind == "CreateIndex" && !calls.Any(call => call.TargetMethod.Name == "Column"))
        {
            return "CREATE INDEX requires at least one column";
        }

        if (kind == "CreateTable" && !calls.Any(call => call.TargetMethod.Name == "Column"))
        {
            return "CREATE TABLE requires at least one column";
        }

        if (kind == "CreateSelect")
        {
            if (calls.Any(call => call.TargetMethod.Name == "Offset") && !calls.Any(call => call.TargetMethod.Name == "Limit"))
            {
                return "OFFSET requires LIMIT";
            }

            var selections = calls.Where(call => call.TargetMethod.Name is "Select" or "SelectAll" or "SelectAs" or "SelectColumn" or "SelectSubquery" or "SelectJsonText").ToArray();
            if (selections.Length == 0)
            {
                return "SELECT requires at least one column";
            }

            if (Capabilities(database) is { SupportsDistinctOrderByUnselectedColumns: false }
                && calls.Any(call => call.TargetMethod.Name == "Distinct"))
            {
                var names = new List<string>();
                foreach (var selection in selections)
                {
                    if (selection.TargetMethod.Name == "SelectAll"
                        || Argument(selection, "projection") is not null || Argument(selection, "expression") is not null)
                    {
                        return null;
                    }

                    if (Argument(selection, "alias") is { } selectedAlias && !Unwrap(selectedAlias.Value).ConstantValue.HasValue)
                    {
                        return null;
                    }

                    if (Argument(selection, "alias")?.Value.ConstantValue is { HasValue: true, Value: string alias })
                    {
                        names.Add(alias);
                    }

                    if (selection.TargetMethod.Name is "Select" or "SelectColumn" && Argument(selection, "function") is null)
                    {
                        if (!TryColumns(selection, out var selected))
                        {
                            return null;
                        }

                        if (selected.Contains("*"))
                        {
                            return null;
                        }

                        names.AddRange(selected);
                    }
                }

                foreach (var order in calls.Where(call => call.TargetMethod.Name is "OrderBy" or "OrderByDescending"))
                {
                    if (TryColumns(order, out var ordered) && ordered.Any(column => !names.Any(selected => SameColumn(column, selected, database))))
                    {
                        return "SELECT DISTINCT requires ORDER BY columns to appear in the SELECT list";
                    }
                }
            }
        }

        if (kind == "CreateInsert")
        {
            if (calls.Any(call => call.TargetMethod.Name == "OnConflict")
                && !calls.Any(call => call.TargetMethod.Name is "DoNothing" or "DoUpdate"))
            {
                return "ON CONFLICT requires DO NOTHING or DO UPDATE";
            }

            if (calls.Any(call => call.TargetMethod.Name is "DoUpdate" or "OnDuplicateKeyUpdate")
                && !calls.Any(call => call.TargetMethod.Name is "Set" or "SetFromInserted"))
            {
                return "A conflict update requires at least one assignment";
            }
        }

        if (kind == "CreateUpdate" && !calls.Any(call => call.TargetMethod.Name is "Set" or "SetJson" or "SetJsonPath"))
        {
            return "UPDATE requires at least one assignment";
        }

        if (kind is "CreateUpdate" or "CreateDelete"
            && !calls.Any(call => call.TargetMethod.Name is "Where" or "AndWhere" or "OrWhere" or "WhereJsonText" or "WhereExists"
                or "WhereNotExists" or "OrWhereExists" or "OrWhereNotExists" or "WhereSubquery" or "WhereInSubquery" or "AllowAllRows"))
        {
            return "UPDATE and DELETE require a filter or explicit AllowAllRows";
        }

        return null;
    }
}
