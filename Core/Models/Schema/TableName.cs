// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Models.Schema;

using SqlQueryBuilderAot.Interfaces.Dialects;
using SqlQueryBuilderAot.Utilities.Validation;

/// <summary>Stores a table name and its explicitly mapped schema separately.</summary>
internal sealed record TableName
{
    /// <summary>Initializes a new instance of the <see cref="TableName"/> class.</summary>
    /// <param name="name">The literal table name.</param>
    /// <param name="schema">The optional literal schema name.</param>
    internal TableName(string name, string? schema = null)
    {
        Guard.NotNullOrWhiteSpace(name);
        if (schema is not null)
        {
            Guard.NotNullOrWhiteSpace(schema);
        }

        this.Name = name;
        this.Schema = schema;
    }

    /// <summary>Gets the literal table name.</summary>
    internal string Name { get; }

    /// <summary>Gets the explicitly mapped schema.</summary>
    internal string? Schema { get; }

    /// <summary>Quotes each part using the configured dialect.</summary>
    /// <param name="dialect">The SQL dialect.</param>
    /// <returns>The qualified or unqualified table identifier.</returns>
    internal string Quote(ISqlDialect dialect)
    {
        return this.Schema is null
            ? dialect.QuoteIdentifier(this.Name)
            : dialect.QuoteIdentifier(this.Schema) + "." + dialect.QuoteIdentifier(this.Name);
    }

    /// <summary>Formats a foreign-key target respecting SQLite database restrictions.</summary>
    /// <param name="dialect">The SQL dialect.</param>
    /// <param name="target">The table declaring the foreign key.</param>
    /// <returns>The referenced table identifier.</returns>
    internal string QuoteReference(ISqlDialect dialect, TableName target)
    {
        var capabilities = dialect as IDialectCapabilities;
        if (capabilities is { SupportsQualifiedForeignKeyReferences: false } && this.Schema is not null)
        {
            // Some databases resolve foreign keys inside the target database and forbid qualified REFERENCES.
            if (!string.Equals(this.Schema, target.Schema ?? "main", StringComparison.OrdinalIgnoreCase))
            {
                throw new NotSupportedException("SQLite does not support foreign keys across databases.");
            }

            return dialect.QuoteIdentifier(this.Name);
        }

        return this.Quote(dialect);
    }
}
