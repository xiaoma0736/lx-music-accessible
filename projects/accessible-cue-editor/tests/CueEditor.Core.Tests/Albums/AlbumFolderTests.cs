using System;
using System.IO;
using System.Linq;
using System.Text;
using CueEditor.Core;
using CueEditor.Core.Albums;
using Xunit;

namespace CueEditor.Core.Tests.Albums;

public sealed class AlbumFolderTests : IDisposable
{
    private readonly string root;

    public AlbumFolderTests()
    {
        root = Path.Combine(Path.GetTempPath(), "cue-album-tests", Path.GetRandomFileName());
        Directory.CreateDirectory(root);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(root, true);
        }
        catch (IOException)
        {
        }
    }

    private string WriteFile(string relativePath, string content)
    {
        var fullPath = Path.Combine(root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        File.WriteAllText(fullPath, content, new UTF8Encoding(false));
        return fullPath;
    }

    private const string ValidCue = "TITLE 专辑\r\n"
        + "FILE \"album.flac\" WAVE\r\n"
        + "  TRACK 01 AUDIO\r\n"
        + "    TITLE First\r\n"
        + "    INDEX 01 00:00:00\r\n"
        + "  TRACK 02 AUDIO\r\n"
        + "    TITLE Second\r\n"
        + "    INDEX 01 00:02:00\r\n";

    private const string NumberedSongText = "唱片曲目：\r\n01 新一\r\n02 新二\r\n";

    [Fact]
    public void Scan_groups_files_and_detects_ready_folder()
    {
        WriteFile("album.cue", ValidCue);
        WriteFile("album.wav", string.Empty);
        WriteFile("曲目.txt", NumberedSongText);
        WriteFile("封面.jpg", string.Empty);
        WriteFile("album.log", string.Empty);

        var folders = AlbumFolderScanner.Scan(root, true);

        var folder = Assert.Single(folders);
        Assert.Equal(Path.GetFullPath(root), folder.Directory);
        Assert.Equal(AlbumFolderReadiness.Ready, folder.Readiness);
        Assert.Single(folder.CueFiles);
        Assert.Single(folder.SongTextFiles);
        Assert.Single(folder.AudioFiles);
    }

    [Fact]
    public void Scan_includes_subdirectories_and_groups_them_separately()
    {
        WriteFile("CD1\\CD1.cue", ValidCue);
        WriteFile("CD1\\CD1唱片曲目.txt", NumberedSongText);
        WriteFile("CD1\\CD1.wav", string.Empty);
        WriteFile("CD2\\CD2.cue", ValidCue);
        WriteFile("CD2\\CD2唱片曲目.txt", NumberedSongText);
        WriteFile("CD2\\CD2.wav", string.Empty);

        var folders = AlbumFolderScanner.Scan(root, true);

        Assert.Equal(2, folders.Count);
        Assert.All(folders, folder => Assert.Equal(AlbumFolderReadiness.Ready, folder.Readiness));
        Assert.Contains(folders, folder => folder.Directory.EndsWith("CD1", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(folders, folder => folder.Directory.EndsWith("CD2", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Scan_without_subdirectories_ignores_subfolders()
    {
        WriteFile("album.cue", ValidCue);
        WriteFile("曲目.txt", NumberedSongText);
        WriteFile("CD1\\CD1.cue", ValidCue);

        var folders = AlbumFolderScanner.Scan(root, false);

        var folder = Assert.Single(folders);
        Assert.Equal(Path.GetFullPath(root), folder.Directory);
        Assert.Single(folder.CueFiles);
    }

    [Fact]
    public void Scan_reports_missing_and_multiple_files()
    {
        WriteFile("仅音频.flac", string.Empty);
        WriteFile("双CUE\\a.cue", ValidCue);
        WriteFile("双CUE\\b.cue", ValidCue);
        WriteFile("双CUE\\曲目.txt", NumberedSongText);

        var folders = AlbumFolderScanner.Scan(root, true);

        Assert.Equal(2, folders.Count);
        Assert.Contains(
            folders,
            folder => folder.Readiness == AlbumFolderReadiness.MissingCue
                && folder.Readiness == AlbumFolderReadiness.MissingCue);
        Assert.Contains(
            folders,
            folder => folder.CueFiles.Count == 2
                && folder.Readiness == AlbumFolderReadiness.MultipleCues);
    }

    [Fact]
    public void Scan_matches_extensions_case_insensitively()
    {
        WriteFile("album.CUE", ValidCue);
        WriteFile("曲目.TXT", NumberedSongText);
        WriteFile("album.FLAC", string.Empty);

        var folders = AlbumFolderScanner.Scan(root, false);

        var folder = Assert.Single(folders);
        Assert.Equal(AlbumFolderReadiness.Ready, folder.Readiness);
        Assert.Single(folder.CueFiles);
        Assert.Single(folder.SongTextFiles);
        Assert.Single(folder.AudioFiles);
    }

    [Fact]
    public void Scan_rejects_invalid_root()
    {
        Assert.Throws<ArgumentException>(() => AlbumFolderScanner.Scan(" ", true));
        Assert.Throws<DirectoryNotFoundException>(
            () => AlbumFolderScanner.Scan(Path.Combine(root, "不存在"), true));
    }

    [Fact]
    public void Process_patches_saves_and_creates_backup()
    {
        var cuePath = WriteFile("album.cue", ValidCue);
        WriteFile("album.flac", string.Empty);
        WriteFile("曲目.txt", NumberedSongText);
        var folder = AlbumFolderScanner.Scan(root, false).Single();

        var result = AlbumFolderImporter.Process(folder, createBackup: true);

        Assert.Equal(AlbumFolderOutcome.Patched, result.Outcome);
        Assert.Equal(cuePath, result.CueFilePath);
        Assert.Contains("已修补 2 首", result.Message, StringComparison.Ordinal);
        Assert.True(File.Exists(cuePath + ".bak"));

        var reloaded = CueStorage.Load(cuePath);
        var tracks = CueDocumentEditor.GetTracks(reloaded.Document);
        Assert.Equal(2, tracks.Count);
        Assert.Equal("新一", CueModel.GetTrackText(tracks[0], "TITLE"));
        Assert.Equal("新二", CueModel.GetTrackText(tracks[1], "TITLE"));
        Assert.Equal("00:02:00", CueDocumentEditor.GetTrackRow(reloaded.Document, 1).StartTime);
    }

    [Fact]
    public void Process_skips_folder_without_song_text()
    {
        WriteFile("album.cue", ValidCue);
        WriteFile("album.flac", string.Empty);
        var folder = AlbumFolderScanner.Scan(root, false).Single();

        var result = AlbumFolderImporter.Process(folder, createBackup: true);

        Assert.Equal(AlbumFolderOutcome.Skipped, result.Outcome);
        Assert.Contains("未找到歌曲说明文件", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Process_skips_folder_with_multiple_cues()
    {
        WriteFile("a.cue", ValidCue);
        WriteFile("b.cue", ValidCue);
        WriteFile("曲目.txt", NumberedSongText);
        var folder = AlbumFolderScanner.Scan(root, false).Single();

        var result = AlbumFolderImporter.Process(folder, createBackup: true);

        Assert.Equal(AlbumFolderOutcome.Skipped, result.Outcome);
        Assert.Contains("2 个 CUE 文件", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Process_reports_failure_when_patch_throws()
    {
        // 没有 FILE 段的 CUE：修补会因缺少目标而失败。
        WriteFile("album.cue", "TITLE 只有标题\r\n");
        WriteFile("曲目.txt", NumberedSongText);
        var folder = AlbumFolderScanner.Scan(root, false).Single();

        var result = AlbumFolderImporter.Process(folder, createBackup: true);

        Assert.Equal(AlbumFolderOutcome.Failed, result.Outcome);
        Assert.StartsWith("失败：", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Process_skips_song_text_without_entries()
    {
        WriteFile("album.cue", ValidCue);
        WriteFile("曲目.txt", "唱片曲目：\r\n");
        var folder = AlbumFolderScanner.Scan(root, false).Single();

        var result = AlbumFolderImporter.Process(folder, createBackup: true);

        Assert.Equal(AlbumFolderOutcome.Skipped, result.Outcome);
        Assert.Contains("没有解析到歌曲", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Lyrics_files_are_excluded_from_song_text_candidates()
    {
        WriteFile("album.cue", ValidCue);
        WriteFile("专辑简介.txt", NumberedSongText);
        WriteFile("歌词.txt", "歌词内容");

        var folder = Assert.Single(AlbumFolderScanner.Scan(root, false));

        Assert.Equal(AlbumFolderReadiness.Ready, folder.Readiness);
        Assert.Single(folder.SongTextFiles);
        Assert.Single(folder.LyricsFiles);
        Assert.Contains("专辑简介", folder.SongTextFiles[0], StringComparison.Ordinal);
    }

    [Fact]
    public void Process_selects_intro_doc_containing_track_section()
    {
        WriteFile("album.cue", ValidCue);
        WriteFile("album.ape", string.Empty);
        WriteFile("专辑简介.txt",
            "专辑：测试专辑\r\n演唱：群星\r\n\r\n曲目：\r\n\r\n"
            + "A01-《新一》（词，曲，歌手一）：说明\r\n"
            + "A02-《新二》（词，曲，歌手二）：说明\r\n");
        WriteFile("歌词.txt", "1、歌名\r\n歌词正文\r\n");
        var folder = AlbumFolderScanner.Scan(root, false).Single();

        var result = AlbumFolderImporter.Process(folder, createBackup: true);

        Assert.Equal(AlbumFolderOutcome.Patched, result.Outcome);
        Assert.Contains("专辑简介.txt", result.Message, StringComparison.Ordinal);
        Assert.Contains("已修补 2 首", result.Message, StringComparison.Ordinal);

        var reloaded = CueStorage.Load(Path.Combine(root, "album.cue"));
        var tracks = CueDocumentEditor.GetTracks(reloaded.Document);
        Assert.Equal("新一", CueModel.GetTrackText(tracks[0], "TITLE"));
        Assert.Equal("新二", CueModel.GetTrackText(tracks[1], "TITLE"));
    }

    [Fact]
    public void Process_prefers_track_named_song_text()
    {
        WriteFile("album.cue", ValidCue);
        WriteFile("其他.txt", "随便写一行\r\n");
        WriteFile("曲目.txt", "01 新一\r\n02 新二\r\n");
        var folder = AlbumFolderScanner.Scan(root, false).Single();

        var result = AlbumFolderImporter.Process(folder, createBackup: true);

        Assert.Equal(AlbumFolderOutcome.Patched, result.Outcome);
        Assert.Contains("曲目.txt", result.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("其他.txt", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void PatchTrackText_adds_no_empty_commands_and_keeps_other_fields()
    {
        var document = CueParser.ParseText(ValidCue).Document;

        CueDocumentEditor.PatchTrackText(document, 0, "新一", null, "01:30:00");

        var track = CueDocumentEditor.GetTracks(document)[0];
        Assert.Equal("新一", CueModel.GetTrackText(track, "TITLE"));
        Assert.Null(CueModel.GetTrackText(track, "PERFORMER"));
        Assert.Null(CueModel.GetTrackText(track, "SONGWRITER"));
        Assert.Equal("01:30:00", CueModel.GetIndex(track, 1)?.Command.Arguments[1]);

        var written = CueWriter.Write(document);
        Assert.DoesNotContain("SONGWRITER", written, StringComparison.Ordinal);
    }
}
