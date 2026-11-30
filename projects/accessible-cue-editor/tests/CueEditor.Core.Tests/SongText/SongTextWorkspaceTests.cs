using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using CueEditor.Core;
using CueEditor.Core.Audio;
using CueEditor.Core.SongText;
using Xunit;

namespace CueEditor.Core.Tests.SongText;

public sealed class SongTextWorkspaceTests
{
    private const string ValidCue = "TITLE 专辑\r\n"
        + "PERFORMER 艺人\r\n"
        + "FILE \"album.flac\" WAVE\r\n"
        + "  TRACK 01 AUDIO\r\n"
        + "    TITLE First\r\n"
        + "    PERFORMER A1\r\n"
        + "    INDEX 01 00:00:00\r\n"
        + "  TRACK 02 AUDIO\r\n"
        + "    TITLE Second\r\n"
        + "    INDEX 01 00:02:00\r\n";

    private static SongTextEntry Entry(string title, string performer = "", string? startTime = null)
    {
        return new SongTextEntry
        {
            Title = title,
            Performer = performer,
            StartTime = startTime
        };
    }

    [Fact]
    public void FromDraft_adopts_draft_as_dirty_untitled_workspace()
    {
        var entries = new List<SongTextEntry>
        {
            Entry("夜曲", "周杰伦", "03:45:00"),
            Entry("晴天")
        };
        var draft = SongTextImporter.CreateDraft(entries, "music.flac");

        var workspace = CueWorkspace.FromDraft(draft);

        Assert.True(workspace.IsDirty);
        Assert.Same(CueStorage.NewDocumentEncoding, workspace.Encoding);
        Assert.Equal(string.Empty, workspace.FilePath);
        Assert.Equal(2, workspace.TrackRows.Count);
        Assert.Equal("夜曲", workspace.TrackRows[0].Title);
        Assert.Equal("music.flac", workspace.TrackRows[0].AudioFilePath);
    }

    [Fact]
    public void FromDraft_rejects_null()
    {
        Assert.Throws<ArgumentNullException>(() => CueWorkspace.FromDraft(null!));
    }

    [Fact]
    public void AttachAudio_enables_audio_info_and_duration_validation()
    {
        var entries = new List<SongTextEntry> { Entry("A", "", "05:00:00") };
        var draft = SongTextImporter.CreateDraft(entries, "music.flac");
        var workspace = CueWorkspace.FromDraft(draft);

        Assert.Null(workspace.AudioInfo);
        Assert.DoesNotContain(
            workspace.Issues,
            issue => issue.Code == CueAudioValidator.IndexOverDurationCode);

        var audio = new AudioInfo(
            FilePath: @"C:\music\music.flac",
            Duration: TimeSpan.FromSeconds(60),
            Title: string.Empty,
            Album: string.Empty,
            Performer: string.Empty,
            CueFileType: "FLAC",
            Source: AudioInfo.TagLibSource);
        workspace.AttachAudio(audio);

        Assert.Same(audio, workspace.AudioInfo);
        Assert.True(workspace.IsDirty);
        Assert.Contains(
            workspace.Issues,
            issue => issue.Code == CueAudioValidator.IndexOverDurationCode
                && issue.Severity == CueIssueSeverity.Error);
    }

    [Fact]
    public void AttachAudio_rejects_null()
    {
        var workspace = CueWorkspace.FromDraft(
            SongTextImporter.CreateDraft(new List<SongTextEntry> { Entry("A") }, "music.flac"));
        Assert.Throws<ArgumentNullException>(() => workspace.AttachAudio(null!));
    }

    [Fact]
    public void ImportSongText_patch_updates_document_and_marks_dirty()
    {
        var path = TemporaryPath(".cue");
        try
        {
            File.WriteAllText(path, ValidCue, new UTF8Encoding(false));
            var workspace = CueWorkspace.Load(path);
            Assert.False(workspace.IsDirty);

            workspace.ImportSongText(
                new List<SongTextEntry>
                {
                    Entry("新一", "", "01:00:00"),
                    Entry("第二首", "歌手二")
                },
                SongTextImportMode.PatchTracks);

            Assert.True(workspace.IsDirty);
            Assert.Equal("新一", workspace.TrackRows[0].Title);
            Assert.Equal("A1", workspace.TrackRows[0].Performer);
            Assert.Equal("01:00:00", workspace.TrackRows[0].StartTime);
            Assert.Equal("第二首", workspace.TrackRows[1].Title);
            Assert.Equal("歌手二", workspace.TrackRows[1].Performer);
        }
        finally
        {
            Cleanup(path, path + ".bak");
        }
    }

    [Fact]
    public void ImportSongText_invalid_entries_leave_document_unchanged()
    {
        var path = TemporaryPath(".cue");
        try
        {
            File.WriteAllText(path, ValidCue, new UTF8Encoding(false));
            var workspace = CueWorkspace.Load(path);
            var originalCount = workspace.TrackRows.Count;

            Assert.Throws<InvalidOperationException>(
                () => workspace.ImportSongText(
                    Enumerable.Range(1, 101).Select(index => Entry($"歌{index}")).ToList(),
                    SongTextImportMode.ReplaceTracks));

            Assert.False(workspace.IsDirty);
            Assert.Equal(originalCount, workspace.TrackRows.Count);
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
