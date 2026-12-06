// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Models.Expressions;

using System.Globalization;
using System.Text;
using SqlQueryBuilderAot.Utilities.Validation;

/// <summary>Stores an explicit SQL fragment and its parameter values.</summary>
/// <param name="Template">SQL containing zero-based placeholders such as <c>{0}</c>.</param>
/// <param name="Values">Values bound to the placeholders.</param>
internal sealed record RawSqlFragment(string Template, object?[] Values)
{
    /// <summary>Creates a validated fragment and snapshots its parameter values.</summary>
    /// <param name="template">SQL containing zero-based placeholders such as <c>{0}</c>.</param>
    /// <param name="values">Values bound to the placeholders.</param>
    /// <returns>The validated SQL fragment.</returns>
    internal static RawSqlFragment Create(string template, object?[] values)
    {
        Guard.NotNullOrWhiteSpace(template);
        Guard.NotNull(values);
        var fragment = new RawSqlFragment(template, values.ToArray());
        var used = new bool[fragment.Values.Length];
        Process(fragment, null, null, index => used[index] = true);
        if (used.Any(value => !value))
        {
            throw new ArgumentException("Every raw SQL parameter must be referenced by a placeholder.", nameof(values));
        }

        return fragment;
    }

    /// <summary>Appends a fragment, replacing each placeholder using the supplied parameter writer.</summary>
    /// <param name="sql">The SQL destination.</param>
    /// <param name="fragment">The fragment to append.</param>
    /// <param name="appendParameter">Appends the value at a placeholder index.</param>
    internal static void Append(StringBuilder sql, RawSqlFragment fragment, Action<int> appendParameter)
    {
        Process(fragment, sql, appendParameter, null);
    }

    /// <summary>Visits parameter placeholders in their SQL occurrence order.</summary>
    /// <param name="fragment">The fragment to process.</param>
    /// <param name="visitParameter">Visits a placeholder index.</param>
    internal static void VisitParameters(RawSqlFragment fragment, Action<int> visitParameter)
    {
        Process(fragment, null, null, visitParameter);
    }

    private static void Process(
        RawSqlFragment fragment,
        StringBuilder? output,
        Action<int>? appendParameter,
        Action<int>? visitParameter)
    {
        var cursor = 0;
        var textStart = 0;
        while (cursor < fragment.Template.Length)
        {
            if (fragment.Template[cursor] != '{')
            {
                cursor++;
                continue;
            }

            var close = fragment.Template.IndexOf('}', cursor + 1);
            if (close < 0 || !int.TryParse(
                fragment.Template.AsSpan(cursor + 1, close - cursor - 1),
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out var index))
            {
                cursor++;
                continue;
            }

            if (index < 0 || index >= fragment.Values.Length)
            {
                throw new ArgumentException($"Raw SQL placeholder {{{index}}} has no matching parameter.", nameof(fragment));
            }

            output?.Append(fragment.Template, textStart, cursor - textStart);
            visitParameter?.Invoke(index);
            appendParameter?.Invoke(index);
            cursor = close + 1;
            textStart = cursor;
        }

        output?.Append(fragment.Template, textStart, fragment.Template.Length - textStart);
    }
}
