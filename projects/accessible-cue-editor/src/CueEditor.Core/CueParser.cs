using System;
using System.Collections.Generic;
using System.Linq;

namespace CueEditor.Core;

public sealed class CueParseResult
{
    public CueDocument Document { get; }
    public IReadOnlyList<CueIssue> Issues => Document.Issues;
    public bool HasErrors => Issues.Any(issue => issue.Severity == CueIssueSeverity.Error);

    internal CueParseResult(CueDocument document)
    {
        Document = document;
    }
}

public static class CueParser
{
    public static CueParseResult ParseText(string text)
    {
        if (text == null) throw new ArgumentNullException(nameof(text));

        var newLine = DetectNewLine(text);
        var endsWithNewLine = text.EndsWith("\r\n", StringComparison.Ordinal) ||
            text.EndsWith("\n", StringComparison.Ordinal);

        var normalized = text
            .Replace("\r\n", "\n")
            .Replace('\r', '\n');
        var rawLines = normalized.Split('\n');
        if (endsWithNewLine && rawLines.Length > 0 && rawLines[rawLines.Length - 1].Length == 0)
        {
            rawLines = rawLines.Take(rawLines.Length - 1).ToArray();
        }

        var result = ParseLines(rawLines);
        result.Document.NewLine = newLine;
        result.Document.EndsWithNewLine = endsWithNewLine;
        return result;
    }

    public static CueParseResult ParseLines(IEnumerable<string> lines)
    {
        if (lines == null) throw new ArgumentNullException(nameof(lines));

        var document = new CueDocument();
        CueFileNode? currentFile = null;
        CueTrackNode? currentTrack = null;
        var lineNumber = 0;

        foreach (var rawLine in lines)
        {
            lineNumber++;
            var node = ParseNode(lineNumber, rawLine, document);

            if (node is CueFileNode fileNode)
            {
                currentFile = fileNode;
                currentTrack = null;
                document.Files.Add(fileNode);
                continue;
            }

            if (node is CueTrackNode trackNode)
            {
                if (currentFile == null)
                {
                    currentFile = new CueFileNode(new CueCommandNode(
                        lineNumber,
                        string.Empty,
                        "FILE",
                        Array.Empty<string>(),
                        true))
                    {
                        IsSynthetic = true
                    };
                    document.Files.Add(currentFile);
                    document.Issues.Add(new CueIssue(
                        lineNumber,
                        "CUE001",
                        CueIssueSeverity.Error,
                        "TRACK appears before FILE. A synthetic missing FILE section was created."));
                }

                currentTrack = trackNode;
                currentFile.Tracks.Add(trackNode);
                continue;
            }

            if (currentFile == null)
            {
                document.PreambleNodes.Add(node);
            }
            else if (currentTrack == null)
            {
                currentFile.HeaderNodes.Add(node);
            }
            else
            {
                currentTrack.Entries.Add(node);
            }
        }

        return new CueParseResult(document);
    }

    internal static CueNode ParseNode(int lineNumber, string rawLine, CueDocument document)
    {
        var arguments = CueText.SplitArguments(rawLine);
        if (arguments.Count == 0)
        {
            return new CueRawNode
            {
                LineNumber = lineNumber,
                RawText = rawLine
            };
        }

        var command = arguments[0].ToUpperInvariant();
        var commandArguments = arguments.Skip(1).ToArray();
        if (command is "TITLE" or "PERFORMER" or "SONGWRITER" && commandArguments.Length > 0)
        {
            commandArguments = new[] { string.Join(" ", commandArguments) };
        }

        var isKnown = CueModel.IsKnownCommand(command);

        if (command == "FILE")
        {
            var commandNode = new CueCommandNode(lineNumber, rawLine, command, commandArguments, true);
            return new CueFileNode(commandNode);
        }

        if (command == "TRACK")
        {
            var commandNode = new CueCommandNode(lineNumber, rawLine, command, commandArguments, true);
            var track = new CueTrackNode(commandNode);

            if (commandArguments.Length != 2 || track.TrackNumber <= 0)
            {
                document.Issues.Add(new CueIssue(
                    lineNumber,
                    "CUE002",
                    CueIssueSeverity.Error,
                    "TRACK must have a positive track number and a track type."));
            }

            return track;
        }

        if (command == "INDEX")
        {
            // CueIndexNode models indexed access using the complete INDEX token list.
            var commandNode = new CueCommandNode(
                lineNumber,
                rawLine,
                command,
                new[] { command }.Concat(commandArguments).ToArray(),
                true);
            var index = new CueIndexNode(commandNode);

            if (commandArguments.Length != 2 || index.IndexNumber < 0 || !index.HasValidTime)
            {
                document.Issues.Add(new CueIssue(
                    lineNumber,
                    "CUE003",
                    CueIssueSeverity.Error,
                    "INDEX must have a number and a valid CDDA time."));
                return commandNode;
            }

            return index;
        }

        var genericCommand = new CueCommandNode(lineNumber, rawLine, command, commandArguments, isKnown);
        if (!isKnown)
        {
            document.Issues.Add(new CueIssue(
                lineNumber,
                "CUE004",
                CueIssueSeverity.Warning,
                "Unrecognized command was preserved: " + command));
        }

        return genericCommand;
    }

    public static string DetectNewLine(string text)
    {
        if (string.IsNullOrEmpty(text)) return "\r\n";

        var lineFeed = text.IndexOf('\n');
        if (lineFeed > 0 && text[lineFeed - 1] == '\r') return "\r\n";
        return lineFeed >= 0 ? "\n" : "\r\n";
    }
}
