using System;
using System.Collections.Generic;
using System.Linq;
using CueEditor.Core;
using CueEditor.Core.SongText;
using Xunit;

namespace CueEditor.Core.Tests.SongText;

public sealed class SongTextImporterTests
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

    private static CueDocument ParseCue() => CueParser.ParseText(ValidCue).Document;

    private static IReadOnlyList<CueTrackRow> GetRows(CueDocument document)
    {
        var tracks = CueDocumentEditor.GetTracks(document);
        var rows = new List<CueTrackRow>(tracks.Count);
        for (var index = 0; index < tracks.Count; index++)
        {
            rows.Add(CueDocumentEditor.GetTrackRow(document, index));
        }

        return rows;
    }

    private static SongTextEntry Entry(
        string title,
        string performer = "",
        string? startTime = null)
    {
        return new SongTextEntry
        {
            Title = title,
            Performer = performer,
            StartTime = startTime
        };
    }

    [Fact]
    public void Patch_updates_existing_tracks_and_keeps_blank_fields()
    {
        var document = ParseCue();
        var entries = new List<SongTextEntry>
        {
            Entry("新一", "", "01:00:00"),
            Entry("第二首", "歌手二")
        };

        SongTextImporter.Import(document, entries, SongTextImportMode.PatchTracks);

        var rows = GetRows(document);
        Assert.Equal(2, rows.Count);
        Assert.Equal("新一", rows[0].Title);
        Assert.Equal("A1", rows[0].Performer);
        Assert.Equal("01:00:00", rows[0].StartTime);
        Assert.Equal("第二首", rows[1].Title);
        Assert.Equal("歌手二", rows[1].Performer);
        Assert.Equal("00:02:00", rows[1].StartTime);
    }

    [Fact]
    public void Patch_appends_extra_entries_to_existing_file()
    {
        var document = ParseCue();
        var entries = new List<SongTextEntry>
        {
            Entry("新一"),
            Entry("第二首"),
            Entry("第三首", "歌三", "03:00:00")
        };

        SongTextImporter.Import(document, entries, SongTextImportMode.PatchTracks);

        var rows = GetRows(document);
        Assert.Equal(3, rows.Count);
        Assert.Equal(3, rows[2].TrackNumber);
        Assert.Equal("第三首", rows[2].Title);
        Assert.Equal("歌三", rows[2].Performer);
        Assert.Equal("03:00:00", rows[2].StartTime);
        Assert.Equal(@"album.flac", rows[2].AudioFilePath);
        Assert.Single(CueDocumentEditor.GetFiles(document));
    }

    [Fact]
    public void Patch_overflow_throws_before_mutating_document()
    {
        var document = ParseCue();
        var entries = Enumerable.Range(1, 101)
            .Select(index => Entry($"歌{index}"))
            .ToList();

        Assert.Throws<InvalidOperationException>(
            () => SongTextImporter.Import(document, entries, SongTextImportMode.PatchTracks));

        var rows = GetRows(document);
        Assert.Equal(2, rows.Count);
        Assert.Equal("First", rows[0].Title);
        Assert.Equal("Second", rows[1].Title);
    }

    [Fact]
    public void Replace_renumbers_tracks_from_one()
    {
        var document = ParseCue();
        var entries = new List<SongTextEntry>
        {
            Entry("A", "X", "01:00:00"),
            Entry("B", "Y")
        };

        SongTextImporter.Import(document, entries, SongTextImportMode.ReplaceTracks);

        var rows = GetRows(document);
        Assert.Equal(2, rows.Count);
        Assert.Equal(1, rows[0].TrackNumber);
        Assert.Equal("A", rows[0].Title);
        Assert.Equal("X", rows[0].Performer);
        Assert.Equal("01:00:00", rows[0].StartTime);
        Assert.Equal(2, rows[1].TrackNumber);
        Assert.Equal("B", rows[1].Title);
        Assert.Equal("00:00:00", rows[1].StartTime);
        Assert.Single(CueDocumentEditor.GetFiles(document));
    }

    [Fact]
    public void Replace_with_too_many_entries_throws_before_mutation()
    {
        var document = ParseCue();
        var entries = Enumerable.Range(1, 100)
            .Select(index => Entry($"歌{index}"))
            .ToList();

        Assert.Throws<InvalidOperationException>(
            () => SongTextImporter.Import(document, entries, SongTextImportMode.ReplaceTracks));

        Assert.Equal(2, GetRows(document).Count);
    }

    [Fact]
    public void Replace_requires_audio_target_when_document_has_no_file()
    {
        var document = new CueDocument();
        var entries = new List<SongTextEntry> { Entry("A") };

        Assert.ThrowsAny<ArgumentException>(
            () => SongTextImporter.Import(document, entries, SongTextImportMode.ReplaceTracks));
    }

    [Fact]
    public void CreateDraft_builds_single_file_with_numbered_audio_tracks()
    {
        var entries = new List<SongTextEntry>
        {
            Entry("夜曲", "周杰伦", "03:45:00"),
            Entry("晴天")
        };

        var draft = SongTextImporter.CreateDraft(entries, "music.flac");

        var file = Assert.Single(CueDocumentEditor.GetFiles(draft));
        Assert.Equal("music.flac", file.FilePath);
        Assert.Equal("FLAC", file.FileType);
        Assert.Equal("\r\n", draft.NewLine);
        Assert.True(draft.EndsWithNewLine);

        var rows = GetRows(draft);
        Assert.Equal(2, rows.Count);
        Assert.Equal(1, rows[0].TrackNumber);
        Assert.Equal("夜曲", rows[0].Title);
        Assert.Equal("周杰伦", rows[0].Performer);
        Assert.Equal("03:45:00", rows[0].StartTime);
        Assert.Equal(2, rows[1].TrackNumber);
        Assert.Equal("晴天", rows[1].Title);
        Assert.Equal("00:00:00", rows[1].StartTime);
        Assert.All(rows, row => Assert.Equal("music.flac", row.AudioFilePath));

        var written = CueWriter.Write(draft);
        Assert.Contains("FILE music.flac FLAC", written, StringComparison.Ordinal);
        Assert.Contains("TRACK 02 AUDIO", written, StringComparison.Ordinal);
    }

    [Fact]
    public void CreateDraft_validates_input()
    {
        Assert.Throws<ArgumentException>(
            () => SongTextImporter.CreateDraft(new List<SongTextEntry>(), "music.flac"));
        Assert.Throws<ArgumentException>(
            () => SongTextImporter.CreateDraft(new List<SongTextEntry> { Entry("A") }, " "));
        Assert.Throws<InvalidOperationException>(
            () => SongTextImporter.CreateDraft(
                Enumerable.Range(1, 100).Select(index => Entry($"歌{index}")).ToList(),
                "music.flac"));
    }
}
