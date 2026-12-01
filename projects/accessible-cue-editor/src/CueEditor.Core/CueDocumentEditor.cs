using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace CueEditor.Core;

public static class CueDocumentEditor
{
    public static IReadOnlyList<CueFileNode> GetFiles(CueDocument document)
    {
        RequireDocument(document);
        return document.Files.Where(file => !file.IsSynthetic).ToArray();
    }

    public static IReadOnlyList<CueTrackNode> GetTracks(CueDocument document)
    {
        RequireDocument(document);
        return document.Files.SelectMany(file => file.Tracks).ToArray();
    }

    public static CueTrackEdit GetTrackEdit(CueDocument document, int trackIndex)
    {
        var track = GetTrack(document, trackIndex);

        return new CueTrackEdit
        {
            TrackNumber = track.TrackNumber,
            TrackType = track.TrackType,
            Title = GetText(CueModel.GetTrackText(track, "TITLE")),
            Performer = GetText(CueModel.GetTrackText(track, "PERFORMER")),
            Songwriter = GetText(CueModel.GetTrackText(track, "SONGWRITER")),
            Index00 = GetIndexTime(track, 0),
            Index01 = GetIndexTime(track, 1)
        };
    }

    public static CueTrackRow GetTrackRow(CueDocument document, int trackIndex)
    {
        var track = GetTrack(document, trackIndex);
        var owner = GetOwner(document, track);
        var startTime = GetIndexTime(track, 1);

        return new CueTrackRow(
            track.TrackNumber,
            GetText(CueModel.GetTrackText(track, "TITLE")),
            GetText(CueModel.GetTrackText(track, "PERFORMER")),
            startTime,
            owner?.FilePath ?? string.Empty,
            GetTrackStatus(document, track));
    }

    public static void UpdateTrack(CueDocument document, int trackIndex, CueTrackEdit edit)
    {
        RequireDocument(document);
        if (edit == null) throw new ArgumentNullException(nameof(edit));

        var track = GetTrack(document, trackIndex);
        track.Command.Arguments = new[]
        {
            edit.TrackNumber.ToString("00", CultureInfo.InvariantCulture),
            edit.TrackType ?? string.Empty
        };
        track.RawText = track.Command.RawText;

        CueModel.SetTrackText(track, "TITLE", edit.Title);
        CueModel.SetTrackText(track, "PERFORMER", edit.Performer);
        CueModel.SetTrackText(track, "SONGWRITER", edit.Songwriter);
        SetIndex(track, 0, edit.Index00, optional: true);
        SetIndex(track, 1, edit.Index01, optional: false);
    }

    public static void AddTrack(CueDocument document, CueTrackEdit edit, string? targetAudioFilePath = null)
    {
        RequireDocument(document);
        if (edit == null) throw new ArgumentNullException(nameof(edit));

        var target = GetFiles(document).FirstOrDefault(file => MatchesAudioPath(document, file, targetAudioFilePath))
            ?? GetFiles(document).FirstOrDefault();
        if (target == null)
        {
            if (string.IsNullOrWhiteSpace(targetAudioFilePath))
            {
                throw new ArgumentException(
                    "当 CUE 文档没有 FILE 段时，必须提供音频文件路径。",
                    nameof(targetAudioFilePath));
            }

            target = CreateFile(document, targetAudioFilePath);
        }

        var command = new CueCommandNode(
            0,
            string.Empty,
            "TRACK",
            new[]
            {
                edit.TrackNumber.ToString("00", CultureInfo.InvariantCulture),
                edit.TrackType ?? string.Empty
            },
            true);
        var track = new CueTrackNode(command)
        {
            LineEnding = document.NewLine
        };

        CueModel.SetTrackText(track, "TITLE", edit.Title);
        CueModel.SetTrackText(track, "PERFORMER", edit.Performer);
        CueModel.SetTrackText(track, "SONGWRITER", edit.Songwriter);
        SetIndex(track, 0, edit.Index00, optional: true);
        SetIndex(track, 1, edit.Index01, optional: false);
        target.Tracks.Add(track);
    }

    /// <summary>
    /// 歌曲说明修补专用：只更新提供的字段，不创建空命令、不改编号与类型，
    /// 未提供的字段保持原样（与 M2 的整字段 UpdateTrack 语义不同）。
    /// </summary>
    public static void PatchTrackText(
        CueDocument document,
        int trackIndex,
        string? title,
        string? performer,
        string? index01)
    {
        RequireDocument(document);
        var track = GetTrack(document, trackIndex);
        if (!string.IsNullOrWhiteSpace(title))
        {
            CueModel.SetTrackText(track, "TITLE", title);
        }

        if (!string.IsNullOrWhiteSpace(performer))
        {
            CueModel.SetTrackText(track, "PERFORMER", performer);
        }

        if (!string.IsNullOrWhiteSpace(index01))
        {
            SetIndex(track, 1, index01, optional: false);
        }
    }

    public static void DeleteTrack(CueDocument document, int trackIndex)
    {
        RequireDocument(document);
        if (trackIndex < 0 || trackIndex >= GetTracks(document).Count) return;

        var track = GetTrack(document, trackIndex);
        var owner = GetOwner(document, track);
        owner?.Tracks.Remove(track);
    }

    public static void MoveTrack(CueDocument document, int trackIndex, int offset)
    {
        RequireDocument(document);
        if (offset != -1 && offset != 1) return;
        if (trackIndex < 0 || trackIndex >= GetTracks(document).Count) return;

        var track = GetTrack(document, trackIndex);
        var owner = GetOwner(document, track);
        if (owner == null) return;

        var localIndex = owner.Tracks.IndexOf(track);
        var targetIndex = localIndex + offset;
        if (targetIndex < 0 || targetIndex >= owner.Tracks.Count) return;

        owner.Tracks.RemoveAt(localIndex);
        owner.Tracks.Insert(targetIndex, track);
    }

    public static string? GetAlbumText(CueDocument document, string command)
    {
        RequireDocument(document);
        RequireCommandName(command);

        return FindAlbumCommand(document, command)?.Arguments.FirstOrDefault();
    }

    public static void SetAlbumText(CueDocument document, string command, string? value)
    {
        RequireDocument(document);
        RequireCommandName(command);

        var existing = FindAlbumCommand(document, command);
        if (existing != null)
        {
            existing.Arguments = new[] { value ?? string.Empty };
            return;
        }

        var created = new CueCommandNode(
            0,
            string.Empty,
            command.ToUpperInvariant(),
            new[] { value ?? string.Empty },
            true)
        {
            LineEnding = document.NewLine
        };
        document.PreambleNodes.Add(created);
    }

    private static CueTrackNode GetTrack(CueDocument document, int trackIndex)
    {
        RequireDocument(document);
        var tracks = GetTracks(document);
        if (trackIndex < 0 || trackIndex >= tracks.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(trackIndex));
        }

        return tracks[trackIndex];
    }

    private static CueFileNode? GetOwner(CueDocument document, CueTrackNode track)
    {
        return document.Files.FirstOrDefault(file => file.Tracks.Contains(track));
    }

    private static string GetTrackStatus(CueDocument document, CueTrackNode track)
    {
        var issues = CueValidator
            .Validate(document, document.SourcePath)
            .Where(issue => issue.LineNumber == track.Command.LineNumber)
            .ToArray();

        return issues.Any(issue => issue.Severity == CueIssueSeverity.Error) ? "错误"
            : issues.Any(issue => issue.Severity == CueIssueSeverity.Warning) ? "警告"
            : "正常";
    }

    private static string GetText(string? value) => value ?? string.Empty;

    private static string GetIndexTime(CueTrackNode track, int indexNumber)
    {
        var index = CueModel.GetIndex(track, indexNumber);
        return index != null && index.Command.Arguments.Count > 1
            ? index.Command.Arguments[1]
            : string.Empty;
    }

    private static void SetIndex(CueTrackNode track, int indexNumber, string? time, bool optional)
    {
        if (optional && string.IsNullOrWhiteSpace(time))
        {
            track.Entries.RemoveAll(node => node is CueIndexNode index && index.IndexNumber == indexNumber);
            return;
        }

        var index = CueModel.GetIndex(track, indexNumber);
        var arguments = new[]
        {
            indexNumber.ToString("00", CultureInfo.InvariantCulture),
            time ?? string.Empty
        };

        if (index == null)
        {
            index = new CueIndexNode(new CueCommandNode(
                track.Command.LineNumber,
                string.Empty,
                "INDEX",
                arguments,
                true))
            {
                LineEnding = track.LineEnding
            };
            track.Entries.Add(index);
            return;
        }

        index.Command.Arguments = arguments;
        index.RawText = index.Command.RawText;
    }

    private static CueFileNode CreateFile(CueDocument document, string? targetAudioFilePath)
    {
        var audioPath = targetAudioFilePath ?? string.Empty;
        var fileType = GetAudioFileType(audioPath);
        var command = new CueCommandNode(
            0,
            string.Empty,
            "FILE",
            new[] { audioPath, fileType },
            true);
        var file = new CueFileNode(command)
        {
            IsSynthetic = false,
            LineEnding = document.NewLine
        };

        var insertionIndex = document.Files.FindIndex(file => file.IsSynthetic);
        if (insertionIndex >= 0)
        {
            document.Files.Insert(insertionIndex, file);
        }
        else
        {
            document.Files.Add(file);
        }

        return file;
    }

    private static string GetAudioFileType(string audioPath)
    {
        try
        {
            var extension = Path.GetExtension(audioPath);
            if (string.IsNullOrWhiteSpace(extension)) return "WAVE";

            var type = extension.TrimStart('.').ToUpperInvariant();
            return type == "WAV" ? "WAVE" : string.IsNullOrWhiteSpace(type) ? "WAVE" : type;
        }
        catch (ArgumentException)
        {
            return "WAVE";
        }
    }

    private static bool MatchesAudioPath(CueDocument document, CueFileNode file, string? requestedPath)
    {
        var fileValue = file.FilePath.Trim();
        var requestedValue = requestedPath?.Trim() ?? string.Empty;
        if (string.Equals(fileValue, requestedValue, StringComparison.OrdinalIgnoreCase)) return true;
        if (string.Equals(
                fileValue.Replace('/', '\\'),
                requestedValue.Replace('/', '\\'),
                StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        try
        {
            var fullFilePath = Path.IsPathRooted(fileValue)
                ? Path.GetFullPath(fileValue)
                : CueValidator.ResolvePath(document, document.SourcePath, fileValue);
            var fullRequestedPath = Path.GetFullPath(requestedValue);
            return string.Equals(fullFilePath, fullRequestedPath, StringComparison.OrdinalIgnoreCase);
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (NotSupportedException)
        {
            return false;
        }
    }

    private static CueCommandNode? FindAlbumCommand(CueDocument document, string command)
    {
        var preambleCommand = document.PreambleNodes
            .OfType<CueCommandNode>()
            .FirstOrDefault(node => MatchesCommand(node.Command, command));
        if (preambleCommand != null) return preambleCommand;

        var firstFile = GetFiles(document).FirstOrDefault();
        if (firstFile == null) return null;

        return firstFile.HeaderNodes
            .OfType<CueCommandNode>()
            .FirstOrDefault(node => MatchesCommand(node.Command, command));
    }

    private static bool MatchesCommand(string? actual, string expected) =>
        string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase);

    private static void RequireDocument(CueDocument document)
    {
        if (document == null) throw new ArgumentNullException(nameof(document));
    }

    private static void RequireCommandName(string command)
    {
        if (string.IsNullOrWhiteSpace(command)) throw new ArgumentNullException(nameof(command));
    }
}
