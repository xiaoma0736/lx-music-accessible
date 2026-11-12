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
            if (index > 0) builder.Append(document.NewLine);
            builder.Append(nodes[index].RawText);
        }

        if (document.EndsWithNewLine) builder.Append(document.NewLine);
        return builder.ToString();
    }
}