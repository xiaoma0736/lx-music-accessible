using System;
using System.Collections.Generic;

namespace CueEditor.Core.SongText;

internal static class SongTextLines
{
    /// <summary>Splits content into 1-based numbered lines, accepting CRLF, LF and CR.</summary>
    public static IReadOnlyList<(int Number, string Text)> SplitLines(string content)
    {
        if (content == null) throw new ArgumentNullException(nameof(content));

        var lines = new List<(int Number, string Text)>();
        var start = 0;
        var number = 1;
        for (var index = 0; index < content.Length; index++)
        {
            var character = content[index];
            if (character != '\r' && character != '\n') continue;

            lines.Add((number++, content.Substring(start, index - start)));
            if (character == '\r'
                && index + 1 < content.Length
                && content[index + 1] == '\n')
            {
                index++;
            }

            start = index + 1;
        }

        if (start < content.Length)
        {
            lines.Add((number, content.Substring(start)));
        }

        return lines;
    }
}
