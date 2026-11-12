using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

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

        var lines = new List<SourceLine>();
        foreach (Match match in Regex.Matches(text, @"([^\r\n]*)(\r\n|\n|\r)?"))
        {
            if (match.Length == 0) continue;
            lines.Add(new SourceLine(match.Groups[1].Value, match.Groups[2].Value));
        }

        var result = ParseSourceLines(lines);
        result.Document.NewLine = lines.Count > 0 && !string.IsNullOrEmpty(lines[0].Ending)
            ? lines[0].Ending
            : "\r\n";
        result.Document.EndsWithNewLine = lines.Count > 0 && !string.IsNullOrEmpty(lines[lines.Count - 1].Ending);
        return result;
    }

    public static CueParseResult ParseLines(IEnumerable<string> lines)
    {
        if (lines == null) throw new ArgumentNullException(nameof(lines));

        return ParseSourceLines(lines.Select(text => new SourceLine(text, string.Empty)));
    }

    private static CueParseResult ParseSourceLines(IEnumerable<SourceLine> lines)
    {
        if (lines == null) throw new ArgumentNullException(nameof(lines));

        var document = new CueDocument();
        CueFileNode? currentFile = null;
        CueTrackNode? currentTrack = null;
        var lineNumber = 0;

        foreach (var sourceLine in lines)
        {
            lineNumber++;
            var node = ParseNode(lineNumber, sourceLine.Text, document);
            node.LineEnding = sourceLine.Ending;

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

    private sealed class SourceLine
    {
        public SourceLine(string text, string ending)
        {
            Text = text;
            Ending = ending;
        }

        public string Text { get; }
        public string Ending { get; }
    }

    public static string DetectNewLine(string text)
    {
        if (string.IsNullOrEmpty(text)) return "\r\n";

        var lineFeed = text.IndexOf('\n');
        if (lineFeed > 0 && text[lineFeed - 1] == '\r') return "\r\n";
        return lineFeed >= 0 ? "\n" : "\r\n";
    }
}
