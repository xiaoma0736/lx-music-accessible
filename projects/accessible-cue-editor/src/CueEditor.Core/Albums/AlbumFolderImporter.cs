using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CueEditor.Core;
using CueEditor.Core.Audio;
using CueEditor.Core.SongText;

namespace CueEditor.Core.Albums;

public enum AlbumFolderOutcome
{
    Patched = 0,
    Skipped = 1,
    Failed = 2
}

public sealed class AlbumFolderImportResult
{
    public string Directory { get; }
    public AlbumFolderOutcome Outcome { get; }
    public string Message { get; }

    public AlbumFolderImportResult(string directory, AlbumFolderOutcome outcome, string message)
    {
        Directory = directory ?? throw new ArgumentNullException(nameof(directory));
        Outcome = outcome;
        Message = message ?? throw new ArgumentNullException(nameof(message));
    }
}

/// <summary>
/// Batch-patches album folders on disk: for every folder with exactly one
/// CUE and one song text file, the CUE is loaded, patched with the parsed
/// song entries and saved back (with backup). Folders that do not match the
/// safe shape are skipped with an explanation instead of being guessed.
/// </summary>
public static class AlbumFolderImporter
{
    public static AlbumFolderImportResult Process(AlbumFolderInfo folder, bool createBackup)
    {
        if (folder == null) throw new ArgumentNullException(nameof(folder));

        try
        {
            if (folder.Readiness != AlbumFolderReadiness.Ready)
            {
                return Skipped(folder, DescribeNotReady(folder));
            }

            var cuePath = folder.CueFiles[0];
            var songTextPath = folder.SongTextFiles[0];
            if (!SongTextParsers.TryResolveFromExtension(Path.GetExtension(songTextPath), out var format))
            {
                return Skipped(folder, "跳过：不支持的歌曲说明扩展名。");
            }

            var songFile = SongTextStorage.Read(songTextPath);
            var parse = SongTextParsers.Resolve(format).Parse(songFile.Text);
            if (parse.Entries.Count == 0)
            {
                return Skipped(folder, "跳过：歌曲说明没有解析到歌曲。");
            }

            var loaded = CueWorkspace.Load(cuePath);
            loaded.CreateBackup = createBackup;
            loaded.ImportSongText(parse.Entries, SongTextImportMode.PatchTracks, null);
            AttachAudioBestEffort(loaded, folder);
            loaded.Save();

            var errors = loaded.Issues.Count(issue => issue.Severity == CueIssueSeverity.Error);
            var warnings = loaded.Issues.Count(issue => issue.Severity == CueIssueSeverity.Warning);
            return new AlbumFolderImportResult(
                folder.Directory,
                AlbumFolderOutcome.Patched,
                $"已修补 {parse.Entries.Count} 首；诊断：{errors} 个错误，{warnings} 个警告。");
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            return new AlbumFolderImportResult(
                folder.Directory,
                AlbumFolderOutcome.Failed,
                "失败：" + error.Message);
        }
    }

    private static AlbumFolderImportResult Skipped(AlbumFolderInfo folder, string message)
    {
        return new AlbumFolderImportResult(folder.Directory, AlbumFolderOutcome.Skipped, message);
    }

    private static string DescribeNotReady(AlbumFolderInfo folder)
    {
        return folder.Readiness switch
        {
            AlbumFolderReadiness.MissingCue => "跳过：未找到 CUE 文件。",
            AlbumFolderReadiness.MultipleCues =>
                $"跳过：找到 {folder.CueFiles.Count} 个 CUE 文件，需要手动处理。",
            AlbumFolderReadiness.MissingSongText => "跳过：未找到歌曲说明文件。",
            AlbumFolderReadiness.MultipleSongTexts =>
                $"跳过：找到 {folder.SongTextFiles.Count} 个歌曲说明文件，需要手动处理。",
            _ => "跳过。"
        };
    }

    private static void AttachAudioBestEffort(CueWorkspace workspace, AlbumFolderInfo folder)
    {
        try
        {
            var fileTarget = CueDocumentEditor.GetFiles(workspace.Document)
                .FirstOrDefault()?.FilePath;
            if (string.IsNullOrWhiteSpace(fileTarget)) return;

            var targetName = Path.GetFileName(fileTarget);
            var audioPath = folder.AudioFiles.FirstOrDefault(audio =>
                string.Equals(Path.GetFileName(audio), targetName, StringComparison.OrdinalIgnoreCase))
                ?? (folder.AudioFiles.Count == 1 ? folder.AudioFiles[0] : null);
            if (audioPath == null) return;

            var service = new AudioMetadataService(new TagLibAudioMetadataReader(), null);
            workspace.AttachAudio(service.Read(audioPath));
        }
        catch (Exception)
        {
            // 时长校验是尽力而为；音频无法读取时不影响修补结果。
        }
    }
}
