using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace CueEditor.Core;

public static class CueText
{
    public static IReadOnlyList<string> SplitArguments(string? value)
    {
        var tokens = new List<string>();
        var current = new StringBuilder();
        var hasCurrent = false;
        var insideQuotes = false;

        if (value is null) return tokens.ToArray();

        var index = 0;
        while (index < value.Length)
        {
            var character = value[index];
            if (character == '"')
            {
                if (insideQuotes &&
                    index + 1 < value.Length &&
                    value[index + 1] == '"')
                {
                    current.Append('"');
                    hasCurrent = true;
                    index += 2;
                    continue;
                }

                insideQuotes = !insideQuotes;
                hasCurrent = true;
                index++;
                continue;
            }

            if (!insideQuotes && char.IsWhiteSpace(character))
            {
                if (hasCurrent)
                {
                    tokens.Add(current.ToString());
                    current.Clear();
                    hasCurrent = false;
                }

                index++;
                continue;
            }

            current.Append(character);
            hasCurrent = true;
            index++;
        }

        if (hasCurrent) tokens.Add(current.ToString());
        return tokens.ToArray();
    }

    public static string FormatArgument(string? value)
    {
        if (value is null) return string.Empty;

        if (value.Length == 0 ||
            value.IndexOf('"') >= 0 ||
            value.IndexOfAny(new[] { ' ', '\t', '\r', '\n' }) >= 0)
        {
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }

        return value;
    }

    public static string FormatCommand(string? command, IReadOnlyList<string>? arguments)
    {
        command ??= string.Empty;
        if (arguments == null || arguments.Count == 0) return command;
        return command + " " + string.Join(" ", arguments.Select(FormatArgument));
    }
}
