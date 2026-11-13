using System;
using System.Collections.Generic;
using System.Linq;

namespace CueEditor.Core;

public enum CueNodeKind
{
    Raw = 0,
    Command = 1,
    File = 2,
    Track = 3,
    Index = 4
}

public abstract class CueNode
{
    public abstract CueNodeKind Kind { get; }
    public int LineNumber { get; set; }
    public string RawText { get; set; } = string.Empty;
    public string LineEnding { get; set; } = string.Empty;
}

public sealed class CueRawNode : CueNode
{
    public override CueNodeKind Kind => CueNodeKind.Raw;
}

public sealed class CueCommandNode : CueNode
{
    private IReadOnlyList<string> arguments;
    private readonly string commandIndentation;

    public override CueNodeKind Kind => CueNodeKind.Command;
    public string Command { get; set; }
    public bool IsKnown { get; set; }

    public IReadOnlyList<string> Arguments
    {
        get => arguments;

        set
        {
            var normalizedArguments = value?.Count == 0 || value == null
                ? Array.Empty<string>()
                : value.ToArray();
            arguments = normalizedArguments;
            RawText = commandIndentation + CueText.FormatCommand(Command, normalizedArguments);
        }
    }

    public CueCommandNode(
        int lineNumber,
        string rawText,
        string command,
        IReadOnlyList<string> arguments,
        bool isKnown)
    {
        LineNumber = lineNumber;
        commandIndentation = GetLeadingWhitespace(rawText);
        RawText = string.IsNullOrEmpty(rawText)
            ? CueText.FormatCommand(command, arguments)
            : rawText;
        Command = command;
        this.arguments = arguments?.Count == 0 || arguments == null
            ? Array.Empty<string>()
            : arguments.ToArray();
        IsKnown = isKnown;
    }

    private static string GetLeadingWhitespace(string value)
    {
        var count = 0;
        while (count < value.Length && char.IsWhiteSpace(value[count])) count++;
        return count == 0 ? string.Empty : value.Substring(0, count);
    }
}

public sealed class CueFileNode : CueNode
{
    public override CueNodeKind Kind => CueNodeKind.File;
    public CueCommandNode Command { get; }
    public bool IsSynthetic { get; set; }
    public string FilePath => Command.Arguments.Count > 0 ? Command.Arguments[0] : string.Empty;
    public string FileType => Command.Arguments.Count > 1 ? Command.Arguments[1] : string.Empty;
    public List<CueNode> HeaderNodes { get; } = new();
    public List<CueTrackNode> Tracks { get; } = new();
    public List<CueNode> TrailingNodes { get; } = new();

    public CueFileNode(CueCommandNode command)
    {
        Command = command;
        LineNumber = command.LineNumber;
        RawText = command.RawText;
    }
}

public sealed class CueTrackNode : CueNode
{
    public override CueNodeKind Kind => CueNodeKind.Track;
    public CueCommandNode Command { get; }

    public int TrackNumber =>
        Command.Arguments.Count > 0 && int.TryParse(Command.Arguments[0], out var number)
            ? number
            : 0;

    public string TrackType => Command.Arguments.Count > 1 ? Command.Arguments[1] : string.Empty;
    public List<CueNode> Entries { get; } = new();

    public CueTrackNode(CueCommandNode command)
    {
        Command = command;
        LineNumber = command.LineNumber;
        RawText = command.RawText;
    }
}

public sealed class CueIndexNode : CueNode
{
    public override CueNodeKind Kind => CueNodeKind.Index;
    public CueCommandNode Command { get; }

    public int IndexNumber =>
        Command.Arguments.Count > 0 && int.TryParse(Command.Arguments[0], out var number)
            ? number
            : 0;

    public CueTime Time =>
        Command.Arguments.Count > 1 && CueTime.TryParse(Command.Arguments[1], out var time)
            ? time
            : default;

    public bool HasValidTime =>
        Command.Arguments.Count > 1 && CueTime.TryParse(Command.Arguments[1], out _);

    public CueIndexNode(CueCommandNode command)
    {
        Command = command;
        LineNumber = command.LineNumber;
        RawText = command.RawText;
    }
}

public sealed class CueDocument
{
    public string NewLine { get; set; } = "\r\n";
    public bool EndsWithNewLine { get; set; }
    public string SourcePath { get; set; } = string.Empty;
    public string SourceEncodingName { get; set; } = string.Empty;
    public List<CueNode> PreambleNodes { get; } = new();
    public List<CueFileNode> Files { get; } = new();
    public List<CueIssue> Issues { get; } = new();
}

public static class CueModel
{
    private static readonly HashSet<string> KnownCommands = new(StringComparer.Ordinal)
    {
        "REM", "FILE", "TRACK", "INDEX", "TITLE", "PERFORMER", "SONGWRITER", "FLAGS", "PREGAP", "POSTGAP"
    };

    public static bool IsKnownCommand(string command) => KnownCommands.Contains(command.ToUpperInvariant());

    public static IEnumerable<CueNode> EnumerateNodes(CueDocument document)
    {
        foreach (var node in document.PreambleNodes) yield return node;

        foreach (var file in document.Files)
        {
            if (!file.IsSynthetic) yield return file;
            foreach (var node in file.HeaderNodes) yield return node;

            foreach (var track in file.Tracks)
            {
                yield return track;
                foreach (var node in track.Entries) yield return node;
            }

            foreach (var node in file.TrailingNodes) yield return node;
        }
    }

    public static string? GetTrackText(CueTrackNode track, string command)
    {
        return track.Entries
            .OfType<CueCommandNode>()
            .FirstOrDefault(candidate =>
                string.Equals(candidate.Command, command, StringComparison.OrdinalIgnoreCase) &&
                candidate.Arguments.Count > 0)
            ?.Arguments[0];
    }

    public static void SetTrackText(CueTrackNode track, string command, string? value)
    {
        var existing = track.Entries
            .OfType<CueCommandNode>()
            .FirstOrDefault(candidate =>
                string.Equals(candidate.Command, command, StringComparison.OrdinalIgnoreCase));

        if (existing != null)
        {
            existing.Arguments = new[] { value ?? string.Empty };
            return;
        }

        track.Entries.Add(new CueCommandNode(
            track.Command.LineNumber,
            string.Empty,
            command.ToUpperInvariant(),
            new[] { value ?? string.Empty },
            true));
    }

    public static CueIndexNode? GetIndex(CueTrackNode track, int indexNumber)
    {
        return track.Entries
            .OfType<CueIndexNode>()
            .FirstOrDefault(candidate => candidate.IndexNumber == indexNumber);
    }
}