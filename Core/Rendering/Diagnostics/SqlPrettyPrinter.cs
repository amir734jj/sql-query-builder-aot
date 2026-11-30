// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Rendering.Diagnostics;

using System.Text;
using SqlQueryBuilderAot.Utilities.Validation;

/// <summary>Indents rendered SQL without rewriting literals or identifiers.</summary>
internal static class SqlPrettyPrinter
{
    /// <summary>Formats statement clauses, lists, and nested queries for display.</summary>
    /// <param name="sql">The diagnostic SQL after parameter substitution.</param>
    /// <returns>The indented SQL.</returns>
    internal static string Format(string sql)
    {
        Guard.NotNullOrWhiteSpace(sql);
        var tokens = Tokenize(sql);
        var output = new StringBuilder();
        var frames = new Stack<(int Level, string? Clause, bool Between, bool Expanded, int ClosingIndent)>();
        var level = 0;
        string? clause = null;
        var between = false;
        var lineStart = true;

        void NewLine(int indent)
        {
            while (output.Length > 0 && output[output.Length - 1] is ' ' or '\t')
            {
                output.Length--;
            }

            if (output.Length > 0 && output[output.Length - 1] != '\n')
            {
                output.AppendLine();
            }

            output.Append(' ', indent * 4);
            lineStart = true;
        }

        void Append((string Text, bool Space) token)
        {
            if (!lineStart && token.Space)
            {
                output.Append(' ');
            }

            output.Append(token.Text);
            lineStart = false;
        }

        for (var index = 0; index < tokens.Count; index++)
        {
            var token = tokens[index];
            var text = token.Text;
            var previous = index > 0 ? tokens[index - 1].Text : null;
            var next = index + 1 < tokens.Count ? tokens[index + 1].Text : null;
            if (text == "(")
            {
                var definition = clause == "CREATE" && frames.Count == 0;
                var group = IsCondition(clause) && previous is "WHERE" or "HAVING" or "ON" or "AND" or "OR" or "(";
                var expanded = next == "SELECT" || definition || group;
                var closingIndent = BodyIndent(level, clause);
                Append(token);
                frames.Push((level, clause, between, expanded, closingIndent));
                between = false;
                clause = null;
                if (expanded)
                {
                    level = closingIndent + 1;
                    clause = definition ? "DEFINITION" : group ? "CONDITION" : null;
                    NewLine(level);
                }
            }
            else if (text == ")")
            {
                if (frames.Count == 0)
                {
                    throw new InvalidOperationException("Unbalanced parentheses in SQL debug preview.");
                }

                var frame = frames.Pop();
                level = frame.Level;
                clause = frame.Clause;
                between = frame.Between;
                if (frame.Expanded)
                {
                    NewLine(frame.ClosingIndent);
                }

                Append(token);
            }
            else if (text == ",")
            {
                Append(token);
                if (clause is "SELECT" or "SET" or "GROUP BY" or "ORDER BY" or "VALUES" or "RETURNING" or "DEFINITION" or "ALTER ACTION")
                {
                    NewLine(BodyIndent(level, clause));
                }
            }
            else if (text == "SELECT")
            {
                NewLine(level);
                Append(token);
                if (next == "DISTINCT")
                {
                    Append(tokens[++index]);
                }

                clause = "SELECT";
                NewLine(BodyIndent(level, clause));
            }
            else if (text == "ON" && next == "CONFLICT")
            {
                NewLine(level);
                Append(token);
                Append(tokens[++index]);
                clause = "CONFLICT";
            }
            else if (text == "ON" && next == "DUPLICATE" && index + 3 < tokens.Count
                && tokens[index + 2].Text == "KEY" && tokens[index + 3].Text == "UPDATE")
            {
                NewLine(level);
                Append(token);
                Append(tokens[++index]);
                Append(tokens[++index]);
                Append(tokens[++index]);
                clause = "SET";
                NewLine(BodyIndent(level, clause));
            }
            else if (text == "DO" && next == "UPDATE" && index + 2 < tokens.Count && tokens[index + 2].Text == "SET")
            {
                Append(token);
                Append(tokens[++index]);
                Append(tokens[++index]);
                clause = "SET";
                NewLine(BodyIndent(level, clause));
            }
            else if (text is "WHERE" or "HAVING" or "SET" or "RETURNING" or "LIMIT" or "OFFSET"
                || (text == "VALUES" && !(clause == "SET" && next == "("))
                || (text is "GROUP" or "ORDER" && next == "BY"))
            {
                NewLine(level);
                Append(token);
                clause = text;
                if (text is "GROUP" or "ORDER")
                {
                    Append(tokens[++index]);
                    clause += " BY";
                }

                between = false;
                NewLine(BodyIndent(level, clause));
            }
            else if (text == "FROM")
            {
                if (clause != "DELETE")
                {
                    NewLine(level);
                }

                Append(token);
                clause = "FROM";
            }
            else if ((text is "INNER" or "LEFT" or "RIGHT" or "FULL" or "CROSS" && next is "JOIN" or "OUTER")
                || text == "JOIN")
            {
                NewLine(level);
                Append(token);
                if (next == "OUTER")
                {
                    Append(tokens[++index]);
                }

                if (text != "JOIN")
                {
                    Append(tokens[++index]);
                }

                clause = "JOIN";
                between = false;
            }
            else if (text == "ON" && clause == "JOIN")
            {
                NewLine(level + 1);
                Append(token);
                clause = "ON";
            }
            else if (text is "AND" or "OR" && IsCondition(clause))
            {
                if (text == "AND" && between)
                {
                    between = false;
                }
                else
                {
                    NewLine(BodyIndent(level, clause));
                }

                Append(token);
            }
            else if (text is "ADD" or "DROP" or "RENAME" or "MODIFY" or "ALTER"
                && (clause == "ALTER" || (clause == "ALTER ACTION" && previous == ",")))
            {
                clause = "ALTER ACTION";
                NewLine(BodyIndent(level, clause));
                Append(token);
            }
            else
            {
                if (index == 0 && text is "CREATE" or "ALTER" or "DELETE")
                {
                    clause = text;
                }

                if (text == "BETWEEN" && IsCondition(clause))
                {
                    between = true;
                }

                Append(token);
            }
        }

        if (frames.Count != 0)
        {
            throw new InvalidOperationException("Unbalanced parentheses in SQL debug preview.");
        }

        return output.ToString();
    }

    private static int BodyIndent(int level, string? clause) =>
        level + (clause is "SELECT" or "WHERE" or "HAVING" or "SET" or "GROUP BY" or "ORDER BY" or "VALUES" or "RETURNING" or "LIMIT" or "OFFSET" or "ON" or "ALTER ACTION" ? 1 : 0);

    private static bool IsCondition(string? clause) => clause is "WHERE" or "HAVING" or "ON" or "CONDITION";

    private static List<(string Text, bool Space)> Tokenize(string sql)
    {
        var tokens = new List<(string Text, bool Space)>();
        var position = 0;
        var previousEnd = 0;
        while (position < sql.Length)
        {
            if (char.IsWhiteSpace(sql[position]))
            {
                position++;
                continue;
            }

            var start = position;
            if (sql[position] is '\'' or '"' or '`' or '[')
            {
                var closing = sql[position] == '[' ? ']' : sql[position];
                position++;
                var closed = false;
                while (position < sql.Length)
                {
                    if (sql[position++] != closing)
                    {
                        continue;
                    }

                    if (position < sql.Length && sql[position] == closing)
                    {
                        position++;
                    }
                    else
                    {
                        closed = true;
                        break;
                    }
                }

                if (!closed)
                {
                    throw new InvalidOperationException("Unterminated quoted value in SQL debug preview.");
                }
            }
            else if (sql[position] is '(' or ')' or ',' or ';')
            {
                position++;
            }
            else
            {
                while (position < sql.Length && !char.IsWhiteSpace(sql[position])
                    && sql[position] is not ('\'' or '"' or '`' or '[' or '(' or ')' or ',' or ';'))
                {
                    position++;
                }
            }

            tokens.Add((sql.Substring(start, position - start), start > previousEnd));
            previousEnd = position;
        }

        return tokens;
    }
}
