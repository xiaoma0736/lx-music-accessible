using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CueEditor.Core;

public static class CueValidator
{
    public static IReadOnlyList<CueIssue> Validate(CueDocument document, string cueFilePath)
    {
        if (document == null) throw new ArgumentNullException(nameof(document));

        var issues = new List<CueIssue>();
        var tracks = document.Files.SelectMany(file => file.Tracks).ToArray();

        if (document.Files.Count == 0)
        {
            issues.Add(new CueIssue(0, "VAL000", CueIssueSeverity.Error, "CUE 文档没有 FILE 段。"));
        }

        if (tracks.Length == 0)
        {
            issues.Add(new CueIssue(0, "VAL002", CueIssueSeverity.Error, "CUE 文档没有曲目。"));
        }

        var seenTrackNumbers = new Dictionary<int, int>();
        var seenUnknownCommand = false;
        var nextTrackNumber = 1;

        foreach (var file in document.Files)
        {
            var resolvedPath = ResolvePath(document, cueFilePath, file.FilePath);
            if (!file.IsSynthetic && !File.Exists(resolvedPath))
            {
                issues.Add(new CueIssue(
                    file.Command.LineNumber,
                    "VAL001",
                    CueIssueSeverity.Error,
                    "音频文件不存在：" + file.FilePath));
            }

            if (file.IsSynthetic)
            {
                issues.Add(new CueIssue(
                    file.Command.LineNumber,
                    "VAL001",
                    CueIssueSeverity.Error,
                    "TRACK 出现在 FILE 段之前。"));
            }

            foreach (var node in file.HeaderNodes)
            {
                MarkUnknown(node, issues, ref seenUnknownCommand);
            }

            foreach (var track in file.Tracks)
            {
                ValidateTrack(track, seenTrackNumbers, issues, ref seenUnknownCommand, ref nextTrackNumber);
            }

            foreach (var node in file.TrailingNodes)
            {
                MarkUnknown(node, issues, ref seenUnknownCommand);
            }
        }

        foreach (var node in document.PreambleNodes)
        {
            MarkUnknown(node, issues, ref seenUnknownCommand);
        }

        return issues;
    }

    public static string ResolvePath(
        CueDocument document,
        string cueFilePath,
        string referencedPath)
    {
        if (string.IsNullOrWhiteSpace(referencedPath)) return string.Empty;
        if (Path.IsPathRooted(referencedPath)) return Path.GetFullPath(referencedPath);

        var directory = string.IsNullOrWhiteSpace(cueFilePath) ? document?.SourcePath : cueFilePath;
        var parent = string.IsNullOrWhiteSpace(directory)
            ? Directory.GetCurrentDirectory()
            : Path.GetDirectoryName(Path.GetFullPath(directory));

        return Path.GetFullPath(Path.Combine(parent ?? Directory.GetCurrentDirectory(), referencedPath));
    }

    private static void ValidateTrack(
        CueTrackNode track,
        Dictionary<int, int> seenTrackNumbers,
        List<CueIssue> issues,
        ref bool seenUnknownCommand,
        ref int nextTrackNumber)
    {
        if (track.TrackNumber <= 0)
        {
            issues.Add(new CueIssue(
                track.Command.LineNumber,
                "VAL004",
                CueIssueSeverity.Error,
                "曲目编号缺失或无效。"));
        }
        else if (seenTrackNumbers.TryGetValue(track.TrackNumber, out var originalLine))
        {
            issues.Add(new CueIssue(
                track.Command.LineNumber,
                "VAL005",
                CueIssueSeverity.Error,
                $"曲目编号 {track.TrackNumber} 重复；首次出现在第 {originalLine} 行。"));
        }
        else
        {
            seenTrackNumbers.Add(track.TrackNumber, track.Command.LineNumber);
            if (track.TrackNumber != nextTrackNumber)
            {
                issues.Add(new CueIssue(
                    track.Command.LineNumber,
                    "VAL010",
                    CueIssueSeverity.Warning,
                    $"曲目编号 {track.TrackNumber} 破坏全局连续性；应为曲目 {nextTrackNumber}。"));
            }

            nextTrackNumber = track.TrackNumber + 1;
        }

        if (string.IsNullOrWhiteSpace(CueModel.GetTrackText(track, "TITLE")))
        {
            issues.Add(new CueIssue(
                track.Command.LineNumber,
                "VAL006",
                CueIssueSeverity.Warning,
                $"曲目 {track.TrackNumber} 没有标题。"));
        }

        var indexes = track.Entries.OfType<CueIndexNode>().ToArray();
        if (!indexes.Any(index => index.IndexNumber == 1 && index.HasValidTime))
        {
            issues.Add(new CueIssue(
                track.Command.LineNumber,
                "VAL003",
                CueIssueSeverity.Error,
                $"曲目 {track.TrackNumber} 没有有效的 INDEX 01。"));
        }

        var validIndexes = indexes
            .Where(index => index.HasValidTime)
            .OrderBy(index => index.Command.LineNumber)
            .ToArray();

        for (var index = 1; index < validIndexes.Length; index++)
        {
            if (validIndexes[index].Time < validIndexes[index - 1].Time)
            {
                issues.Add(new CueIssue(
                    validIndexes[index].Command.LineNumber,
                    "VAL007",
                    CueIssueSeverity.Error,
                    "INDEX 时间顺序颠倒。"));
                break;
            }
        }

        var firstIndex = CueModel.GetIndex(track, 1);
        if (track.TrackNumber == 1 && firstIndex != null && firstIndex.HasValidTime && firstIndex.Time != new CueTime())
        {
            issues.Add(new CueIssue(
                track.Command.LineNumber,
                "VAL008",
                CueIssueSeverity.Warning,
                "第一首曲目不是从 00:00:00 开始。"));
        }

        foreach (var node in track.Entries)
        {
            MarkUnknown(node, issues, ref seenUnknownCommand);
        }
    }

    private static void MarkUnknown(
        CueNode node,
        List<CueIssue> issues,
        ref bool seenUnknownCommand)
    {
        if (node is CueCommandNode command && !command.IsKnown && !seenUnknownCommand)
        {
            seenUnknownCommand = true;
            issues.Add(new CueIssue(
                command.LineNumber,
                "VAL009",
                CueIssueSeverity.Warning,
                "文档包含无法识别的命令。这些命令将被保留。"));
        }
    }
}
