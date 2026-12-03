// This file is part of SqlQueryBuilderAot.

namespace Core.Analyzers;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

public sealed partial class QueryAnalyzer
{
    private static void AnalyzeSchema(SyntaxNodeAnalysisContext context, IInvocationOperation invocation)
    {
        var name = invocation.TargetMethod.Name;
        var database = KnownDialect(context, invocation);
        var capabilities = Capabilities(database);
        var type = ConstantInt(Argument(invocation, "type")?.Value);
        var length = ConstantInt(Argument(invocation, "length")?.Value);
        var precision = ConstantInt(Argument(invocation, "precision")?.Value);
        var scale = ConstantInt(Argument(invocation, "scale")?.Value);
        string? error = null;
        if (Argument(invocation, "type")?.Parameter?.Type.ToDisplayString() == "SqlQueryBuilderAot.Enums.ColumnType")
        {
            if (length is <= 0 || (length is not null && type is not null && type != 7))
            {
                error = "A positive length is supported only for text columns";
            }
            else if (precision is < 1 or > 1000 || scale is < 0 || scale > precision
                || ((precision is not null || scale is not null) && type is not null && type != 5)
                || (scale is not null && IsNull(Argument(invocation, "precision"))))
            {
                error = "Decimal precision must be 1..1000 and scale must be 0..precision";
            }
            else if (capabilities is { } limits)
            {
                if (!limits.SupportsTimeZoneColumnTypes && type is 13 or 14)
                {
                    error = $"{database} does not support timezone-aware timestamps or intervals";
                }
                else if (precision > limits.MaximumDecimalPrecision || scale > limits.MaximumDecimalScale || length > limits.MaximumTextLength)
                {
                    error = $"{database} supports decimal precision up to {limits.MaximumDecimalPrecision}, scale up to {limits.MaximumDecimalScale}, and VARCHAR length up to {limits.MaximumTextLength}";
                }
            }
        }

        if (error is null && name is "ForeignKey" or "AddForeignKey")
        {
            var local = Argument(invocation, "columns") ?? Argument(invocation, "properties");
            var remote = Argument(invocation, "referencedColumns") ?? Argument(invocation, "referencedProperties");
            if (TryColumns(local, out var columns) && TryColumns(remote, out var references) && columns.Length != references.Length)
            {
                error = "Foreign key and referenced column counts must match";
            }
            else if (TryColumns(remote, out references) && references.Distinct(StringComparer.OrdinalIgnoreCase).Count() != references.Length)
            {
                error = "Foreign keys cannot repeat referenced columns";
            }
        }

        if (error is null && name == "AutoIncrement"
            && BuilderCalls(invocation).Skip(1).Any(call => call.TargetMethod.Name == "AutoIncrement"))
        {
            error = "Auto-increment can only be specified once per table";
        }

        var calls = BuilderCalls(invocation).ToArray();
        var root = calls[calls.Length - 1];
        if (error is null && IsFactoryMethod(root.TargetMethod))
        {
            if (capabilities is { SupportsQualifiedForeignKeyReferences: false } && root.TargetMethod.Name == "CreateTable" && name == "Build")
            {
                var owner = Argument(root, "schema");
                var ownerType = root.TargetMethod.TypeArguments.FirstOrDefault();
                var ownerSchema = ownerType is not null ? MappedSchema(ownerType) ?? "main" : "main";
                var explicitSchema = false;
                if (owner is not null && Unwrap(owner.Value).ConstantValue is { HasValue: true, Value: string schemaName })
                {
                    ownerSchema = schemaName;
                    explicitSchema = true;
                }

                if ((owner is null || IsNull(owner) || Unwrap(owner.Value).ConstantValue.HasValue)
                    && (ownerType is null or INamedTypeSymbol || explicitSchema))
                {
                    foreach (var foreign in calls.Where(call => call.TargetMethod.Name == "ForeignKey" && call.TargetMethod.TypeArguments.Length == 1))
                    {
                        if (MappedSchema(foreign.TargetMethod.TypeArguments[0]) is { } schema && !StringComparer.OrdinalIgnoreCase.Equals(schema, ownerSchema))
                        {
                            error = "SQLite does not support foreign keys across databases";
                            break;
                        }
                    }
                }
            }

            if (root.TargetMethod.Name == "CreateTable" && name is "Default" or "Build")
            {
                error ??= ValidateTableDefinition(invocation, calls, name == "Build", database);
            }
            else if (root.TargetMethod.Name == "CreateAlterTable" && name == "Build")
            {
                var change = calls.FirstOrDefault(call => call.TargetMethod.Name is "AddColumn" or "ChangeColumn" or "ChangeColumnType");
                var definition = calls.FirstOrDefault(call => call.TargetMethod.Name == "Default");
                if (change is not null && definition is not null)
                {
                    error = ValidateDefault(change, definition, primaryKey: false, database);
                }

                if (error is null && capabilities is { SupportsAddNotNullWithoutDefault: false } && change?.TargetMethod.Name == "AddColumn"
                    && Argument(change, "nullable")?.Value.ConstantValue is { HasValue: true, Value: false }
                    && (definition is null || IsNull(Argument(definition, "value"))))
                {
                    error = "SQLite ADD COLUMN NOT NULL requires a non-null literal default";
                }
            }
        }

        if (error is not null)
        {
            Report(context, Schema, invocation.Syntax.GetLocation(), error);
        }
    }

    private static string? MappedSchema(ITypeSymbol type)
    {
        var schema = type.GetAttributes().FirstOrDefault(attribute => attribute.AttributeClass?.ToDisplayString()
            == "System.ComponentModel.DataAnnotations.Schema.TableAttribute")?.NamedArguments
            .FirstOrDefault(argument => argument.Key == "Schema").Value.Value as string;
        return string.IsNullOrEmpty(schema) ? null : schema;
    }

    private static string? ValidateTableDefinition(IInvocationOperation invocation, IInvocationOperation[] calls, bool final, string? database)
    {
        var capabilities = Capabilities(database);
        var definitions = calls.Where(call => call.TargetMethod.Name == "Column").ToArray();
        var columns = new Dictionary<string, IInvocationOperation>(StringComparer.Ordinal);
        foreach (var definition in definitions)
        {
            if (!TryColumns(definition, out var names))
            {
                return null;
            }

            foreach (var name in names)
            {
                columns[name] = definition;
            }
        }

        var primary = calls.FirstOrDefault(call => call.TargetMethod.Name == "PrimaryKey");
        var keys = primary is not null && TryColumns(primary, out var keyNames) ? keyNames : null;
        foreach (var constraint in calls.Where(call => final && (call.TargetMethod.Name is "Unique" or "ForeignKey"
            || ReferenceEquals(call, primary))))
        {
            if (!TryColumns(constraint, out var names))
            {
                continue;
            }

            if (names.FirstOrDefault(name => !columns.ContainsKey(name)) is { } missing)
            {
                return $"Unknown constraint column '{missing}'";
            }

            if (capabilities is { RejectsUnprefixedTextKeys: true }
                && (capabilities.ValidatesUniqueTextKeys || constraint.TargetMethod.Name != "Unique"))
            {
                foreach (var key in names)
                {
                    var definition = columns[key];
                    var type = ConstantInt(Argument(definition, "type")?.Value);
                    if (type == 8 || (type == 7 && IsNull(Argument(definition, "length"))))
                    {
                        return $"{database} keys on TEXT or BLOB require an index prefix, which the builder does not support";
                    }
                }
            }
        }

        var defaults = new HashSet<string>(StringComparer.Ordinal);
        foreach (var defaultValue in calls.Where(call => call.TargetMethod.Name == "Default" && (final || ReferenceEquals(call, invocation))))
        {
            if (!TryColumns(defaultValue, out var names) || names.Length != 1)
            {
                continue;
            }

            if (!defaults.Add(names[0]))
            {
                continue;
            }

            if (!columns.TryGetValue(names[0], out var definition))
            {
                return $"Unknown default column '{names[0]}'";
            }

            var error = ValidateDefault(definition, defaultValue, keys?.Contains(names[0]) == true, database);
            if (error is not null)
            {
                return error;
            }
        }

        if (final && calls.FirstOrDefault(call => call.TargetMethod.Name == "AutoIncrement") is { } generated
            && TryColumns(generated, out var generatedNames) && generatedNames.Length == 1)
        {
            var name = generatedNames[0];
            if (!columns.ContainsKey(name))
            {
                return $"Unknown auto-increment column '{name}'";
            }

            var type = ConstantInt(Argument(columns[name], "type")?.Value);
            if ((keys is not null && (keys.Length != 1 || keys[0] != name)) || type is > 2)
            {
                return "Auto-increment requires a single-column integer primary key";
            }

            if (primary is null)
            {
                return "Auto-increment requires a primary key";
            }

            if (calls.Any(call => call.TargetMethod.Name == "Default" && TryColumns(call, out var names) && names.Contains(name)))
            {
                return "An auto-increment column cannot also have a default";
            }
        }

        return null;
    }

    private static string? ValidateDefault(IInvocationOperation column, IInvocationOperation definition, bool primaryKey, string? database)
    {
        var value = Argument(definition, "value");
        if (value is null)
        {
            return null;
        }

        if (IsNull(value))
        {
            return primaryKey || Argument(column, "nullable")?.Value.ConstantValue is { HasValue: true, Value: false }
                ? "A NOT NULL or primary-key column cannot default to NULL"
                : null;
        }

        var operation = Unwrap(value.Value);
        if (operation.ConstantValue is not { HasValue: true, Value: { } constant }
            || ConstantInt(Argument(column, "type")?.Value) is not { } type)
        {
            return null;
        }

        var integral = constant is sbyte or byte or short or ushort or int or uint or long or ulong;
        var numeric = integral || constant is float or double or decimal;
        var length = ConstantInt(Argument(column, "length")?.Value);
        var valid = type switch
        {
            0 => integral && Convert.ToDecimal(constant) >= short.MinValue && Convert.ToDecimal(constant) <= short.MaxValue,
            1 => integral && Convert.ToDecimal(constant) >= int.MinValue && Convert.ToDecimal(constant) <= int.MaxValue,
            2 => integral && Convert.ToDecimal(constant) >= long.MinValue && Convert.ToDecimal(constant) <= long.MaxValue,
            3 or 4 => numeric,
            5 => integral || constant is decimal,
            6 => constant is bool,
            7 => constant is string or char && (length is null || constant.ToString()!.Length <= length),
            _ => false,
        };
        if (!valid)
        {
            return "The default value is incompatible with the column type or length";
        }

        if ((database is "SQLite" or "PostgreSQL"
                && ((constant is string text && text.Contains('\0')) || (constant is char character && character == '\0')))
            || (database is "SQLite" or "PostgreSQL" or "MySQL" or "MariaDB"
                && ((constant is double number && (double.IsNaN(number) || double.IsInfinity(number)))
                    || (constant is float single && (float.IsNaN(single) || float.IsInfinity(single))))))
        {
            return "SQL defaults cannot contain NUL or non-finite numbers";
        }

        return null;
    }
}
