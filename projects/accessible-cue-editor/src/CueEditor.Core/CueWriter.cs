using System.Linq;
using System.Text;

namespace CueEditor.Core;

public static class CueWriter
{
    public static string Write(CueDocument document)
    {
        var builder = new StringBuilder();
        var nodes = CueModel.EnumerateNodes(document).ToArray();

        for (var index = 0; index < nodes.Length; index++)
        {
            var node = nodes[index];
            builder.Append(node.RawText);

            var isLast = index == nodes.Length - 1;
            if (isLast && !document.EndsWithNewLine) continue;

            var lineEnding = string.IsNullOrEmpty(node.LineEnding)
                ? document.NewLine
                : node.LineEnding;
            builder.Append(lineEnding);
        }
        return builder.ToString();
    }
}