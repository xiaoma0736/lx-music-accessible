using System;
using System.IO;
using System.Linq;
using System.Text;
using CueEditor.Core;
using CueEditor.Core.Audio;
using Xunit;

namespace CueEditor.Core.Tests;

public sealed class CueWorkspaceTests
{
    private const string ValidCue = "TITLE Original Album\r\n"
        + "PERFORMER Original Artist\r\n"
        + "FILE \"first.flac\" WAVE\r\n"
        + "  TRACK 01 AUDIO\r\n"
        + "    TITLE First Song\r\n"
        + "    INDEX 01 00:00:00\r\n"
        + "  TRACK 02 AUDIO\r\n"
        + "    TITLE Second Song\r\n"
        + "    INDEX 01 00:02:00\r\n";

    [Fact]
    public void NewDocument_uses_crlf_final_newline_and_new_document_encoding()
    {
        var workspace = CueWorkspace.NewDocument();

        Assert.Same(CueEncodingInfo.Utf8WithBom, workspace.Encoding);
        Assert.Equal(string.Empty, workspace.FilePath);
        Assert.False(workspace.IsDirty);
        Assert.True(workspace.Document.EndsWithNewLine);
        Assert.Equal("\r\n", workspace.Document.NewLine);
        Assert.Empty(workspace.TrackRows);
        Assert.Equal(string.Empty, workspace.AlbumTitle);
        Assert.Equal(string.Empty, workspace.AlbumPerformer);
        Assert.Contains(workspace.Issues, issue => issue.Code == "VAL002");
    }

    [Fact]
    public void Load_adopts_source_path_and_encoding_and_populates_state()
    {
        var path = TemporaryPath(".cue");
        try
        {
            File.WriteAllBytes(path, Encoding.GetEncoding("GB18030").GetBytes("TITLE 中文专辑\r\nPERFORMER 原创歌手\r\nFILE \"first.flac\" WAVE\r\nTRACK 01 AUDIO\r\nTITLE 中文歌名\r\nINDEX 01 00:00:00\r\nTRACK 02 AUDIO\r\nTITLE Second Song\r\nINDEX 01 00:02:00\r\n"));

            var workspace = CueWorkspace.Load(path);

            Assert.Equal(Path.GetFullPath(path), workspace.FilePath);
            Assert.Equal("GB18030", workspace.Encoding.Name);
            Assert.Equal("中文专辑", workspace.AlbumTitle);
            Assert.Equal("原创歌手", workspace.AlbumPerformer);
            Assert.False(workspace.IsDirty);
            Assert.Equal(
                new[] { 1, 2 },
                workspace.TrackRows.Select(row => row.TrackNumber).ToArray());
            Assert.Equal(
                new[] { "中文歌名", "Second Song" },
                workspace.TrackRows.Select(row => row.Title).ToArray());
            Assert.DoesNotContain(workspace.Issues, issue => issue.Code == "CUE001");
            Assert.DoesNotContain(workspace.Issues, issue => issue.Code == "VAL002");
        }
        finally
        {
            Cleanup(path);
        }
    }

    [Fact]
    public void ApplyRepairs_marks_workspace_dirty_without_saving()
    {
        const string cue = "FILE \"album.flac\" FLAC\r\n"
            + "  TRACK 01 AUDIO\r\n"
            + "    INDEX 01 00:00:00\r\n"
            + "  TRACK 04 AUDIO\r\n"
            + "    INDEX 01 01:00:00\r\n";
        var path = TemporaryPath(".cue");
        try
        {
            File.WriteAllText(path, cue, new UTF8Encoding(false));
            var originalBytes = File.ReadAllBytes(path);
            var workspace = CueWorkspace.Load(path);
            var analysis = CueEditor.Core.Repairs.CueRepairService.Analyze(workspace.Document);

            workspace.ApplyRepairs(analysis.Proposals);

            Assert.True(workspace.IsDirty);
            Assert.Equal(new[] { 1, 2 }, workspace.TrackRows.Select(row => row.TrackNumber).ToArray());
            Assert.Equal(originalBytes, File.ReadAllBytes(path));
        }
        finally
        {
            Cleanup(path);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Save_uses_current_encoding_and_backup_setting_then_clears_dirty(bool createBackup)
    {
        var path = TemporaryPath(".cue");
        var backupPath = path + ".bak";
        try
        {
            File.WriteAllText(path, ValidCue, new UTF8Encoding(false));
            var workspace = CueWorkspace.Load(path);
            workspace.CreateBackup = createBackup;
            workspace.SetAlbumInfo("Updated Album", "Updated Artist");
            Assert.True(workspace.IsDirty);

            workspace.Save();

            Assert.False(workspace.IsDirty);
            Assert.Equal("UTF-8", workspace.Encoding.Name);
            Assert.Equal(Path.GetFullPath(path), workspace.FilePath);
            Assert.Equal("Updated Album", workspace.AlbumTitle);
            Assert.Equal("Updated Artist", workspace.AlbumPerformer);
            Assert.Equal(createBackup, File.Exists(backupPath));

            var bytes = File.ReadAllBytes(path);
            Assert.Equal("UTF-8", CueTextEncoding.Detect(bytes).Name);

            var reloaded = CueWorkspace.Load(path);
            Assert.Equal("Updated Album", reloaded.AlbumTitle);
            Assert.Equal("Updated Artist", reloaded.AlbumPerformer);
        }
        finally
        {
            Cleanup(path, backupPath);
        }
    }

    [Fact]
    public void SaveAs_adopts_requested_path_and_encoding_then_clears_dirty()
    {
        var originalPath = TemporaryPath(".cue");
        var newPath = Path.Combine(Directory.GetCurrentDirectory(), Path.GetRandomFileName() + ".cue");
        try
        {
            File.WriteAllText(originalPath, ValidCue, new UTF8Encoding(false));
            var workspace = CueWorkspace.Load(originalPath);
            workspace.SetAlbumInfo("Saved Elsewhere", "Updated Artist");
            Assert.True(workspace.IsDirty);

            workspace.SaveAs(newPath, CueEncodingInfo.Utf8WithBom, false);

            Assert.False(workspace.IsDirty);
            Assert.Equal(Path.GetFullPath(newPath), workspace.FilePath);
            Assert.Same(CueEncodingInfo.Utf8WithBom, workspace.Encoding);
            Assert.Equal("Saved Elsewhere", workspace.AlbumTitle);

            var savedBytes = File.ReadAllBytes(newPath);
            Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, savedBytes.Take(3).ToArray());
            Assert.False(File.Exists(originalPath + ".bak"));

            var reloaded = CueWorkspace.Load(newPath);
            Assert.Equal("Saved Elsewhere", reloaded.AlbumTitle);
        }
        finally
        {
            Cleanup(originalPath, originalPath + ".bak", newPath, newPath + ".bak");
        }
    }

    [Fact]
    public void Album_and_track_mutations_mark_dirty_refresh_rows_and_delegate_to_editor()
    {
        var workspace = CueWorkspace.NewDocument();
        workspace.AddTrack(new CueTrackEdit
        {
            TrackNumber = 1,
            TrackType = "AUDIO",
            Title = "First",
            Index01 = "00:00:00"
        }, "album.flac");
        Assert.True(workspace.IsDirty);

        var first = Assert.Single(workspace.TrackRows);
        Assert.Equal("First", first.Title);
        Assert.Equal("album.flac", first.AudioFilePath);
        Assert.Equal("00:00:00", first.StartTime);

        workspace.UpdateTrack(0, new CueTrackEdit
        {
            TrackNumber = 2,
            TrackType = "AUDIO",
            Title = "Updated",
            Performer = "Performer",
            Index01 = "00:01:23"
        });
        Assert.True(workspace.IsDirty);
        var updated = Assert.Single(workspace.TrackRows);
        Assert.Equal(2, updated.TrackNumber);
        Assert.Equal("Updated", updated.Title);
        Assert.Equal("Performer", updated.Performer);
        Assert.Equal("00:01:23", updated.StartTime);

        workspace.SetAlbumInfo("Workspace Album", "Workspace Artist");
        Assert.True(workspace.IsDirty);
        Assert.Equal("Workspace Album", workspace.AlbumTitle);
        Assert.Equal("Workspace Artist", workspace.AlbumPerformer);
        Assert.Equal(
            "Workspace Album",
            CueDocumentEditor.GetAlbumText(workspace.Document, "TITLE"));

        workspace.AddTrack(new CueTrackEdit { TrackNumber = 3, Title = "Third", Index01 = "00:03:00" });
        workspace.MoveTrack(1, -1);
        Assert.Equal(
            new[] { 3, 2 },
            workspace.TrackRows.Select(row => row.TrackNumber).ToArray());

        workspace.DeleteTrack(0);
        Assert.Single(workspace.TrackRows);
        Assert.Equal(2, workspace.TrackRows[0].TrackNumber);
        Assert.True(workspace.IsDirty);
    }

    [Fact]
    public void Refresh_updates_validation_diagnostics_after_mutations()
    {
        var workspace = CueWorkspace.NewDocument();
        Assert.Empty(workspace.TrackRows);
        Assert.Contains(workspace.Issues, issue => issue.Code == "VAL002");

        workspace.AddTrack(new CueTrackEdit
        {
            TrackNumber = 1,
            Title = "Only Song",
            Index01 = "00:00:00"
        }, "album.wav");

        Assert.Single(workspace.TrackRows);
        Assert.DoesNotContain(workspace.Issues, issue => issue.Code == "VAL002");
        Assert.DoesNotContain(workspace.Issues, issue => issue.Code == "VAL000");

        workspace.DeleteTrack(0);
        Assert.Empty(workspace.TrackRows);
        Assert.Contains(workspace.Issues, issue => issue.Code == "VAL002");
    }

    [Fact]
    public void Parser_errors_and_warnings_are_preserved_and_revalidated()
    {
        var path = TemporaryPath(".cue");
        try
        {
            const string text = "TRACK 01 AUDIO\r\n"
                + "INDEX 00 not-a-time\r\n"
                + "INDEX 01 00:00:00\r\n"
                + "OLDTOOL yes\r\n";
            File.WriteAllText(path, text, new UTF8Encoding(false));

            var workspace = CueWorkspace.Load(path);

            Assert.Contains(workspace.Issues, issue => issue.Code == "CUE001");
            Assert.Contains(workspace.Issues, issue => issue.Code == "CUE003");
            Assert.Contains(workspace.Issues, issue => issue.Code == "CUE004");

            CueDocumentEditor.AddTrack(workspace.Document, new CueTrackEdit
            {
                TrackNumber = 2,
                Title = "Added Through Parser-Aware Model",
                Index01 = "00:01:00"
            }, "album.flac");
            workspace.Refresh();

            Assert.Contains(workspace.Issues, issue => issue.Code == "CUE001");
            Assert.Contains(workspace.Issues, issue => issue.Code == "CUE003");
            Assert.Contains(workspace.Issues, issue => issue.Code == "CUE004");
            Assert.Equal(
                new[] { 2, 1 },
                workspace.TrackRows.Select(row => row.TrackNumber).ToArray());
        }
        finally
        {
            Cleanup(path, path + ".bak");
        }
    }

    [Fact]
    public void Successful_save_resets_dirty_before_later_refresh()
    {
        var path = TemporaryPath(".cue");
        try
        {
            var workspace = CueWorkspace.NewDocument();
            workspace.SetAlbumInfo("Dirty Album", string.Empty);
            workspace.SaveAs(path, CueEncodingInfo.Utf8WithoutBom, false);
            Assert.False(workspace.IsDirty);

            workspace.Refresh();
            Assert.False(workspace.IsDirty);
            Assert.Equal(Path.GetFullPath(path), workspace.FilePath);
            Assert.Equal("Dirty Album", workspace.AlbumTitle);
        }
        finally
        {
            Cleanup(path, path + ".bak");
        }
    }

    [Fact]
    public void FromAudio_stores_audio_info_and_marks_draft_dirty()
    {
        var audio = new AudioInfo(
            FilePath: @"C:\music\track.flac",
            Duration: TimeSpan.FromSeconds(180),
            Title: "歌曲",
            Album: "专辑",
            Performer: "艺术家",
            CueFileType: "FLAC",
            Source: AudioInfo.TagLibSource);

        var workspace = CueWorkspace.FromAudio(audio);

        Assert.Same(audio, workspace.AudioInfo);
        Assert.True(workspace.IsDirty);
        Assert.Same(CueStorage.NewDocumentEncoding, workspace.Encoding);
        Assert.Equal(string.Empty, workspace.FilePath);
        Assert.Equal("专辑", workspace.AlbumTitle);
        Assert.Equal("艺术家", workspace.AlbumPerformer);
    }

    [Fact]
    public void FromAudio_exposes_single_track_with_index_01_at_zero()
    {
        var audio = new AudioInfo(
            FilePath: @"C:\music\track.wav",
            Duration: TimeSpan.FromSeconds(60),
            Title: string.Empty,
            Album: string.Empty,
            Performer: string.Empty,
            CueFileType: "WAVE",
            Source: AudioInfo.TagLibSource);

        var workspace = CueWorkspace.FromAudio(audio);

        Assert.Single(workspace.TrackRows);
        var row = workspace.TrackRows.Single();
        Assert.Equal(1, row.TrackNumber);
        Assert.Equal("00:00:00", row.StartTime);
        Assert.Equal(@"C:\music\track.wav", row.AudioFilePath);
    }

    [Fact]
    public void FromAudio_reuses_existing_save_load_operations()
    {
        var audio = new AudioInfo(
            FilePath: @"C:\music\track.flac",
            Duration: TimeSpan.FromSeconds(120),
            Title: "标题",
            Album: "专辑",
            Performer: "艺术家",
            CueFileType: "FLAC",
            Source: AudioInfo.TagLibSource);
        var path = TemporaryPath(".cue");
        try
        {
            var workspace = CueWorkspace.FromAudio(audio);
            Assert.True(workspace.IsDirty);

            workspace.SaveAs(path, CueEncodingInfo.Utf8WithBom, false);
            Assert.False(workspace.IsDirty);

            var reloaded = CueWorkspace.Load(path);
            Assert.Equal("专辑", reloaded.AlbumTitle);
            Assert.Equal("艺术家", reloaded.AlbumPerformer);
            Assert.Single(reloaded.TrackRows);
            Assert.Equal(1, reloaded.TrackRows.Single().TrackNumber);
        }
        finally
        {
            Cleanup(path, path + ".bak");
        }
    }

    private static string TemporaryPath(string extension)
    {
        return Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + extension);
    }

    private static void Cleanup(params string[] paths)
    {
        foreach (var path in paths)
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }
}
