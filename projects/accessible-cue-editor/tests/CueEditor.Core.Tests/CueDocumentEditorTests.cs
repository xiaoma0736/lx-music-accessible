using System;
using System.Linq;
using CueEditor.Core;
using Xunit;

namespace CueEditor.Core.Tests;

public sealed class CueDocumentEditorTests
{
    private const string MultiFileCue =
        "REM shared\r\n" +
        "FILE \"first.flac\" WAVE\r\n" +
        "TITLE Album One\r\n" +
        "TRACK 01 AUDIO\r\n" +
        "TITLE First Song\r\n" +
        "INDEX 01 00:00:00\r\n" +
        "TRACK 02 AUDIO\r\n" +
        "TITLE Second Song\r\n" +
        "INDEX 01 03:00:00\r\n" +
        "FILE \"second.flac\" FLAC\r\n" +
        "TRACK 03 AUDIO\r\n" +
        "TITLE Third Song\r\n" +
        "INDEX 01 00:00:00\r\n";

    [Fact]
    public void GetFiles_returns_file_sections_in_document_order()
    {
        var document = Parse(MultiFileCue);

        var files = CueDocumentEditor.GetFiles(document);

        Assert.Equal(new[] { "first.flac", "second.flac" }, files.Select(file => file.FilePath));
    }

    [Fact]
    public void GetTracks_uses_global_indexes_across_files()
    {
        var document = Parse(MultiFileCue);

        var tracks = CueDocumentEditor.GetTracks(document);

        Assert.Equal(new[] { 1, 2, 3 }, tracks.Select(track => track.TrackNumber));
        Assert.Equal(new[] { "First Song", "Second Song", "Third Song" },
            tracks.Select(track => CueModel.GetTrackText(track, "TITLE")));
    }

    [Fact]
    public void GetTrackEdit_reads_track_metadata_and_indexes()
    {
        var document = Parse(
            "FILE \"album.flac\" FLAC\r\n" +
            "TRACK 07 AUDIO\r\n" +
            "TITLE \u4e00\u9996\u6b4c\r\n" +
            "PERFORMER Artist One\r\n" +
            "SONGWRITER Writer One\r\n" +
            "INDEX 00 00:01:02\r\n" +
            "INDEX 01 04:05:06\r\n");

        var edit = CueDocumentEditor.GetTrackEdit(document, 0);

        Assert.Equal(7, edit.TrackNumber);
        Assert.Equal("AUDIO", edit.TrackType);
        Assert.Equal("\u4e00\u9996\u6b4c", edit.Title);
        Assert.Equal("Artist One", edit.Performer);
        Assert.Equal("Writer One", edit.Songwriter);
        Assert.Equal("00:01:02", edit.Index00);
        Assert.Equal("04:05:06", edit.Index01);
    }

    [Fact]
    public void GetTrackRow_reads_owning_file_and_validation_summary()
    {
        var document = Parse(
            "FILE \"album.flac\" FLAC\r\n" +
            "TRACK 01 AUDIO\r\n" +
            "TITLE First Song\r\n" +
            "PERFORMER Artist One\r\n" +
            "INDEX 01 00:00:00\r\n");

        var row = CueDocumentEditor.GetTrackRow(document, 0);

        Assert.Equal(1, row.TrackNumber);
        Assert.Equal("First Song", row.Title);
        Assert.Equal("Artist One", row.Performer);
        Assert.Equal("00:00:00", row.StartTime);
        Assert.Equal("album.flac", row.AudioFilePath);
        Assert.Equal("OK", row.Status);

        var index = document.Files[0].Tracks[0].Entries.OfType<CueIndexNode>().Single();
        document.Files[0].Tracks[0].Entries.Remove(index);

        Assert.Equal("Error", CueDocumentEditor.GetTrackRow(document, 0).Status);
    }

    [Fact]
    public void UpdateTrack_updates_existing_commands_and_indexes_in_place()
    {
        var document = Parse(
            "FILE \"album.flac\" FLAC\r\n" +
            "TRACK 01 AUDIO\r\n" +
            "TITLE Old Title\r\n" +
            "PERFORMER Old Artist\r\n" +
            "REM unrelated\r\n" +
            "SONGWRITER Old Writer\r\n" +
            "INDEX 00 00:00:01\r\n" +
            "INDEX 01 00:01:01\r\n");

        var track = document.Files.Single().Tracks.Single();
        var originalTitle = track.Entries.OfType<CueCommandNode>().First(node => node.Command == "TITLE");
        var originalPerformer = track.Entries.OfType<CueCommandNode>().First(node => node.Command == "PERFORMER");
        var originalSongwriter = track.Entries.OfType<CueCommandNode>().First(node => node.Command == "SONGWRITER");
        var originalIndex00 = track.Entries.OfType<CueIndexNode>().First(node => node.IndexNumber == 0);
        var originalIndex01 = track.Entries.OfType<CueIndexNode>().First(node => node.IndexNumber == 1);
        var unknown = track.Entries.Single(node => node is CueCommandNode command && command.Command == "REM");

        CueDocumentEditor.UpdateTrack(document, 0, new CueTrackEdit
        {
            TrackNumber = 2,
            TrackType = "MODE1/2352",
            Title = "New Title",
            Performer = "New Artist",
            Songwriter = "New Writer",
            Index00 = "01:02:03",
            Index01 = "04:05:06"
        });

        Assert.Same(originalTitle, track.Entries.OfType<CueCommandNode>().First(node => node.Command == "TITLE"));
        Assert.Same(originalPerformer, track.Entries.OfType<CueCommandNode>().First(node => node.Command == "PERFORMER"));
        Assert.Same(originalSongwriter, track.Entries.OfType<CueCommandNode>().First(node => node.Command == "SONGWRITER"));
        Assert.Same(originalIndex00, track.Entries.OfType<CueIndexNode>().First(node => node.IndexNumber == 0));
        Assert.Same(originalIndex01, track.Entries.OfType<CueIndexNode>().First(node => node.IndexNumber == 1));
        Assert.Same(unknown, track.Entries.Single(node => node is CueCommandNode command && command.Command == "REM"));
        Assert.Equal(new[] { "02", "MODE1/2352" }, track.Command.Arguments);
        Assert.Equal(new[] { "New Title" }, originalTitle.Arguments);
        Assert.Equal(new[] { "New Artist" }, originalPerformer.Arguments);
        Assert.Equal(new[] { "New Writer" }, originalSongwriter.Arguments);
        Assert.Equal(new[] { "00", "01:02:03" }, originalIndex00.Command.Arguments);
        Assert.Equal(new[] { "01", "04:05:06" }, originalIndex01.Command.Arguments);
    }

    [Fact]
    public void UpdateTrack_preserves_leading_indentation_when_track_arguments_are_edited()
    {
        var document = Parse(
            "FILE \"album.flac\" FLAC\r\n" +
            "    TRACK 01 AUDIO\r\n" +
            "    TITLE Old Song\r\n" +
            "    INDEX 01 00:00:00\r\n");

        CueDocumentEditor.UpdateTrack(document, 0, new CueTrackEdit
        {
            TrackNumber = 2,
            TrackType = "MODE1/2352",
            Index01 = "00:01:00"
        });

        Assert.Equal("    TRACK 02 MODE1/2352", document.Files[0].Tracks[0].Command.RawText);
    }

    [Fact]
    public void UpdateTrack_preserves_leading_indentation_when_title_arguments_are_edited()
    {
        var document = Parse(
            "FILE \"album.flac\" FLAC\r\n" +
            "\tTRACK 01 AUDIO\r\n" +
            "\tTITLE Old Song\r\n" +
            "\tINDEX 01 00:00:00\r\n");
        var title = document.Files[0].Tracks[0].Entries.OfType<CueCommandNode>().Single(node => node.Command == "TITLE");

        CueDocumentEditor.UpdateTrack(document, 0, new CueTrackEdit
        {
            TrackNumber = 1,
            TrackType = "AUDIO",
            Title = "New Song",
            Index01 = "00:00:00"
        });

        Assert.Equal("\tTITLE \"New Song\"", title.RawText);
    }

    [Fact]
    public void UpdateTrack_creates_missing_commands_and_indexes()
    {
        var document = Parse(
            "FILE \"album.flac\" FLAC\r\n" +
            "TRACK 01 AUDIO\r\n" +
            "REM unrelated\r\n" +
            "INDEX 00 00:00:01\r\n");

        var track = document.Files.Single().Tracks.Single();
        var unknown = track.Entries.Single(node => node is CueCommandNode command && command.Command == "REM");

        CueDocumentEditor.UpdateTrack(document, 0, new CueTrackEdit
        {
            TrackNumber = 1,
            TrackType = "AUDIO",
            Title = "Created Title",
            Performer = "Created Artist",
            Songwriter = "Created Writer",
            Index00 = "00:00:02",
            Index01 = "00:03:04"
        });

        Assert.Equal("Created Title", CueModel.GetTrackText(track, "TITLE"));
        Assert.Equal("Created Artist", CueModel.GetTrackText(track, "PERFORMER"));
        Assert.Equal("Created Writer", CueModel.GetTrackText(track, "SONGWRITER"));
        Assert.Equal(new CueTime(0, 0, 2), CueModel.GetIndex(track, 0)?.Time);
        Assert.Equal(new CueTime(0, 3, 4), CueModel.GetIndex(track, 1)?.Time);
        Assert.Same(unknown, track.Entries.Single(node => node is CueCommandNode command && command.Command == "REM"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void UpdateTrack_removes_existing_index00_when_blank(string? index00)
    {
        var document = Parse(
            "FILE \"album.flac\" FLAC\r\n" +
            "TRACK 01 AUDIO\r\n" +
            "REM unrelated\r\n" +
            "INDEX 00 00:00:01\r\n" +
            "INDEX 01 00:01:00\r\n");
        var track = document.Files.Single().Tracks.Single();
        var unknown = track.Entries.Single(node => node is CueCommandNode command && command.Command == "REM");
        var originalIndex01 = CueModel.GetIndex(track, 1)!;

        CueDocumentEditor.UpdateTrack(document, 0, new CueTrackEdit
        {
            TrackNumber = 1,
            TrackType = "AUDIO",
            Title = "New Title",
            Performer = "New Artist",
            Songwriter = "New Writer",
            Index00 = index00!,
            Index01 = "02:03:04"
        });

        Assert.DoesNotContain(track.Entries.OfType<CueIndexNode>(), node => node.IndexNumber == 0);
        Assert.Same(originalIndex01, Assert.Single(track.Entries.OfType<CueIndexNode>()));
        Assert.Equal(new[] { "01", "02:03:04" }, originalIndex01.Command.Arguments);
        Assert.Same(unknown, track.Entries.Single(node => node is CueCommandNode command && command.Command == "REM"));
    }

    [Fact]
    public void UpdateTrack_removes_all_existing_index00_entries_when_blank()
    {
        var document = Parse(
            "FILE \"album.flac\" FLAC\r\n" +
            "TRACK 01 AUDIO\r\n" +
            "INDEX 00 00:00:01\r\n" +
            "INDEX 00 00:00:02\r\n" +
            "INDEX 01 00:01:00\r\n");
        var track = document.Files.Single().Tracks.Single();

        CueDocumentEditor.UpdateTrack(document, 0, new CueTrackEdit
        {
            TrackNumber = 1,
            TrackType = "AUDIO",
            Index00 = string.Empty,
            Index01 = "02:03:04"
        });

        Assert.All(track.Entries.OfType<CueIndexNode>(), node => Assert.Equal(1, node.IndexNumber));
        var index01 = Assert.Single(track.Entries.OfType<CueIndexNode>());
        Assert.Equal(new[] { "01", "02:03:04" }, index01.Command.Arguments);
    }

    [Fact]
    public void UpdateTrack_updates_globally_selected_track_in_correct_file()
    {
        var document = Parse(MultiFileCue);

        CueDocumentEditor.UpdateTrack(document, 2, new CueTrackEdit
        {
            TrackNumber = 9,
            TrackType = "AUDIO",
            Title = "Renamed Third",
            Performer = "Third Artist",
            Songwriter = "Third Writer",
            Index00 = "00:00:01",
            Index01 = "00:01:00"
        });

        Assert.Equal(1, document.Files[0].Tracks.Single(track => track.TrackNumber == 1)
            .Entries.OfType<CueCommandNode>().Count(node => node.Command == "TITLE"));
        Assert.Equal("First Song", CueModel.GetTrackText(document.Files[0].Tracks[0], "TITLE"));
        Assert.Equal("Second Song", CueModel.GetTrackText(document.Files[0].Tracks[1], "TITLE"));
        Assert.Equal("Renamed Third", CueModel.GetTrackText(document.Files[1].Tracks.Single(), "TITLE"));
        Assert.Equal(new[] { "09", "AUDIO" }, document.Files[1].Tracks.Single().Command.Arguments);
    }

    [Fact]
    public void UpdateTrack_preserves_existing_line_endings()
    {
        var document = Parse("FILE \"album.flac\" FLAC\nTRACK 01 AUDIO\nTITLE Old\nPERFORMER Old\nINDEX 01 00:00:00\n");

        var track = document.Files.Single().Tracks.Single();
        var title = track.Entries.OfType<CueCommandNode>().First();
        var index = track.Entries.OfType<CueIndexNode>().Single();

        CueDocumentEditor.UpdateTrack(document, 0, new CueTrackEdit
        {
            TrackNumber = 1,
            TrackType = "AUDIO",
            Title = "New",
            Performer = "New",
            Songwriter = "New",
            Index00 = "00:00:01",
            Index01 = "00:01:00"
        });

        Assert.Equal("\n", title.LineEnding);
        Assert.Equal("\n", index.LineEnding);
        Assert.Equal("\n", document.Files.Single().Tracks.Single().LineEnding);
    }

    [Fact]
    public void AddTrack_targets_file_matching_requested_audio_path()
    {
        var document = Parse(MultiFileCue);

        CueDocumentEditor.AddTrack(document, new CueTrackEdit
        {
            TrackNumber = 4,
            TrackType = "AUDIO",
            Title = "Added Song",
            Performer = "Added Artist",
            Songwriter = "Added Writer",
            Index00 = "00:00:01",
            Index01 = "00:01:00"
        }, "second.flac");

        Assert.Equal(2, document.Files[0].Tracks.Count);
        Assert.Equal(2, document.Files[1].Tracks.Count);
        Assert.Equal("Added Song", CueModel.GetTrackText(document.Files[1].Tracks[1], "TITLE"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void AddTrack_omits_index00_when_blank(string? index00)
    {
        var document = Parse(
            "FILE \"album.flac\" FLAC\r\n" +
            "TRACK 01 AUDIO\r\n" +
            "INDEX 01 00:00:00\r\n" +
            "REM file trailer\r\n");
        var existingTrack = document.Files.Single().Tracks.Single();
        var unknown = existingTrack.Entries.Single(node => node is CueCommandNode command && command.Command == "REM");

        CueDocumentEditor.AddTrack(document, new CueTrackEdit
        {
            TrackNumber = 2,
            TrackType = "AUDIO",
            Title = "Added Song",
            Performer = "Added Artist",
            Songwriter = "Added Writer",
            Index00 = index00!,
            Index01 = "01:02:03"
        });

        var file = document.Files.Single();
        Assert.Equal(2, file.Tracks.Count);
        var added = file.Tracks[1];
        Assert.DoesNotContain(added.Entries.OfType<CueIndexNode>(), node => node.IndexNumber == 0);
        var index01 = Assert.Single(added.Entries.OfType<CueIndexNode>());
        Assert.Equal(new[] { "01", "01:02:03" }, index01.Command.Arguments);
        Assert.Same(unknown, file.Tracks[0].Entries.Single(node => node is CueCommandNode command && command.Command == "REM"));
    }

    [Fact]
    public void AddTrack_falls_back_to_first_file_when_audio_path_does_not_match()
    {
        var document = Parse(MultiFileCue);

        CueDocumentEditor.AddTrack(document, new CueTrackEdit
        {
            TrackNumber = 4,
            TrackType = "AUDIO",
            Title = "Fallback Song",
            Performer = "Fallback Artist",
            Songwriter = string.Empty,
            Index00 = string.Empty,
            Index01 = "00:01:00"
        }, "missing.flac");

        Assert.Equal(3, document.Files[0].Tracks.Count);
        Assert.Single(document.Files[1].Tracks);
        Assert.Equal("Fallback Song", CueModel.GetTrackText(document.Files[0].Tracks[2], "TITLE"));
        Assert.Equal("00:01:00", CueModel.GetIndex(document.Files[0].Tracks[2], 1)?.Command.Arguments[1]);
    }

    [Fact]
    public void AddTrack_creates_non_synthetic_file_when_document_is_empty()
    {
        var document = new CueDocument
        {
            NewLine = "\n",
            EndsWithNewLine = true
        };

        CueDocumentEditor.AddTrack(document, new CueTrackEdit
        {
            TrackNumber = 1,
            TrackType = "AUDIO",
            Title = "First Song",
            Performer = "First Artist",
            Songwriter = string.Empty,
            Index00 = string.Empty,
            Index01 = "00:00:00"
        }, "album.flac");

        var file = Assert.IsType<CueFileNode>(Assert.Single(CueDocumentEditor.GetFiles(document)));
        Assert.False(file.IsSynthetic);
        Assert.Equal("album.flac", file.FilePath);
        Assert.Equal("FLAC", file.FileType);
        Assert.Single(file.Tracks);
        Assert.Equal("First Song", CueModel.GetTrackText(file.Tracks[0], "TITLE"));
        Assert.Equal("FILE album.flac FLAC\nTRACK 01 AUDIO\nTITLE \"First Song\"\nPERFORMER \"First Artist\"\nSONGWRITER \"\"\nINDEX 01 00:00:00\n",
            CueWriter.Write(document));
    }

    [Fact]
    public void AddTrack_creates_real_file_before_synthetic_file_tracks()
    {
        var document = Parse("TRACK 01 AUDIO\r\nINDEX 01 00:00:00\r\n");

        CueDocumentEditor.AddTrack(document, new CueTrackEdit
        {
            TrackNumber = 2,
            TrackType = "AUDIO",
            Title = "New Song",
            Performer = string.Empty,
            Songwriter = string.Empty,
            Index00 = string.Empty,
            Index01 = "00:01:00"
        }, "album.wav");

        var realFile = Assert.IsType<CueFileNode>(Assert.Single(CueDocumentEditor.GetFiles(document)));
        Assert.False(realFile.IsSynthetic);
        Assert.Equal("album.wav", realFile.FilePath);
        Assert.Equal("WAVE", realFile.FileType);
        Assert.Equal(0, document.Files.IndexOf(realFile));
        Assert.Single(realFile.Tracks);
        Assert.True(document.Files.Single(file => file.IsSynthetic).Tracks.Single().TrackNumber == 1);
        Assert.StartsWith("FILE album.wav WAVE", CueWriter.Write(document));
    }

    [Fact]
    public void AddTrack_preserves_existing_file_header_and_trailing_entries()
    {
        var document = Parse(
            "FILE \"album.flac\" FLAC\r\n" +
            "REM file header\r\n" +
            "TRACK 01 AUDIO\r\n" +
            "TITLE First\r\n" +
            "INDEX 01 00:00:00\r\n" +
            "REM file trailer\r\n");

        CueDocumentEditor.AddTrack(document, new CueTrackEdit
        {
            TrackNumber = 2,
            TrackType = "AUDIO",
            Title = "Second",
            Performer = string.Empty,
            Songwriter = string.Empty,
            Index00 = string.Empty,
            Index01 = "00:01:00"
        }, "other.flac");

        var file = document.Files.Single();
        Assert.Equal(2, file.Tracks.Count);
        Assert.Equal("REM file header", Assert.Single(file.HeaderNodes).RawText);
        Assert.Equal("REM file trailer", file.Tracks[0].Entries.Single(node => node.RawText == "REM file trailer").RawText);
        Assert.Equal("Second", CueModel.GetTrackText(file.Tracks[1], "TITLE"));
    }

    [Fact]
    public void DeleteTrack_removes_only_globally_selected_track()
    {
        var document = Parse(MultiFileCue);

        CueDocumentEditor.DeleteTrack(document, 1);

        Assert.Equal(new[] { 1, 3 }, CueDocumentEditor.GetTracks(document).Select(track => track.TrackNumber));
        Assert.Single(document.Files[0].Tracks);
        Assert.Single(document.Files[1].Tracks);
        Assert.Equal("First Song", CueModel.GetTrackText(document.Files[0].Tracks[0], "TITLE"));
        Assert.Equal("Third Song", CueModel.GetTrackText(document.Files[1].Tracks[0], "TITLE"));
    }

    [Fact]
    public void DeleteTrack_ignores_invalid_index()
    {
        var document = Parse(MultiFileCue);

        CueDocumentEditor.DeleteTrack(document, -1);
        CueDocumentEditor.DeleteTrack(document, 3);

        Assert.Equal(3, CueDocumentEditor.GetTracks(document).Count);
    }

    [Fact]
    public void MoveTrack_negative_offset_moves_track_earlier_within_same_file()
    {
        var document = Parse(MultiFileCue);
        var moved = document.Files[0].Tracks[1];

        CueDocumentEditor.MoveTrack(document, 1, -1);

        Assert.Same(moved, document.Files[0].Tracks[0]);
        Assert.Equal(new[] { 2, 1 }, document.Files[0].Tracks.Select(track => track.TrackNumber));
        Assert.Single(document.Files[1].Tracks);
    }

    [Fact]
    public void MoveTrack_positive_offset_moves_track_later_within_same_file()
    {
        var document = Parse(
            "FILE \"first.flac\" WAVE\r\n" +
            "TRACK 01 AUDIO\r\n" +
            "INDEX 01 00:00:00\r\n" +
            "FILE \"second.flac\" FLAC\r\n" +
            "TRACK 02 AUDIO\r\n" +
            "INDEX 01 00:00:00\r\n" +
            "TRACK 03 AUDIO\r\n" +
            "INDEX 01 00:01:00\r\n");
        var moved = document.Files[1].Tracks[0];

        CueDocumentEditor.MoveTrack(document, 1, 1);

        Assert.Same(moved, document.Files[1].Tracks[1]);
        Assert.Single(document.Files[0].Tracks);
        Assert.Equal(new[] { 3, 2 }, document.Files[1].Tracks.Select(track => track.TrackNumber));
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(1, 2)]
    public void MoveTrack_ignores_movement_outside_file_boundary(int offset, int trackIndex)
    {
        var document = Parse(MultiFileCue);
        var first = document.Files[0].Tracks[0];
        var last = document.Files[1].Tracks[0];

        CueDocumentEditor.MoveTrack(document, trackIndex, offset);

        Assert.Same(first, document.Files[0].Tracks[0]);
        Assert.Same(last, document.Files[1].Tracks[0]);
        Assert.Equal(2, document.Files[0].Tracks.Count);
        Assert.Single(document.Files[1].Tracks);
    }

    [Fact]
    public void MoveTrack_moves_track_entries_with_track()
    {
        var document = Parse(
            "FILE \"album.flac\" FLAC\r\n" +
            "TRACK 01 AUDIO\r\n" +
            "TITLE First\r\n" +
            "INDEX 01 00:00:00\r\n" +
            "TRACK 02 AUDIO\r\n" +
            "REM second\r\n" +
            "INDEX 01 00:01:00\r\n");

        var moved = document.Files[0].Tracks[1];

        CueDocumentEditor.MoveTrack(document, 1, -1);

        Assert.Same(moved, document.Files[0].Tracks[0]);
        Assert.Equal("REM second", moved.Entries.Single(node => node is CueCommandNode).RawText);
        Assert.Equal(new CueTime(0, 1, 0), CueModel.GetIndex(moved, 1)?.Time);
    }

    [Fact]
    public void GetAlbumText_prefers_preamble_then_reads_file_header()
    {
        var document = Parse(
            "TITLE Preamble Album\r\n" +
            "FILE \"album.flac\" FLAC\r\n" +
            "TITLE Header Album\r\n" +
            "TRACK 01 AUDIO\r\n" +
            "TITLE Song\r\n" +
            "INDEX 01 00:00:00\r\n");
        Assert.Equal("Preamble Album", CueDocumentEditor.GetAlbumText(document, "TITLE"));

        document.PreambleNodes.Clear();
        Assert.Equal("Header Album", CueDocumentEditor.GetAlbumText(document, "title"));

        var track = document.Files[0].Tracks[0];
        track.Entries.Insert(0, new CueCommandNode(99, string.Empty, "TITLE", new[] { "Track Album" }, true));
        Assert.Equal("Header Album", CueDocumentEditor.GetAlbumText(document, "TITLE"));
    }

    [Fact]
    public void GetAlbumText_returns_null_when_command_is_missing()
    {
        var document = Parse(
            "FILE \"album.flac\" FLAC\r\n" +
            "TRACK 01 AUDIO\r\n" +
            "INDEX 01 00:00:00\r\n");

        Assert.Null(CueDocumentEditor.GetAlbumText(document, "PERFORMER"));
    }

    [Fact]
    public void SetAlbumText_updates_existing_preamble_command_in_place()
    {
        var document = Parse(
            "TITLE Old Album\r\n" +
            "REM unrelated\r\n" +
            "FILE \"album.flac\" FLAC\r\n" +
            "TITLE Header Album\r\n" +
            "TRACK 01 AUDIO\r\n" +
            "INDEX 01 00:00:00\r\n");

        var preambleTitle = document.PreambleNodes.OfType<CueCommandNode>().First();
        var headerTitle = document.Files[0].HeaderNodes.OfType<CueCommandNode>().First();

        CueDocumentEditor.SetAlbumText(document, "TITLE", "New Album");

        Assert.Same(preambleTitle, document.PreambleNodes.OfType<CueCommandNode>().First());
        Assert.Equal(new[] { "New Album" }, preambleTitle.Arguments);
        Assert.Equal("Header Album", headerTitle.Arguments[0]);
        Assert.Equal("REM unrelated", document.PreambleNodes[1].RawText);
    }

    [Fact]
    public void SetAlbumText_updates_header_command_before_first_track()
    {
        var document = Parse(
            "REM preamble\r\n" +
            "FILE \"album.flac\" FLAC\r\n" +
            "PERFORMER Header Artist\r\n" +
            "TRACK 01 AUDIO\r\n" +
            "PERFORMER Track Artist\r\n" +
            "INDEX 01 00:00:00\r\n");

        var headerPerformer = document.Files[0].HeaderNodes.OfType<CueCommandNode>().First();

        CueDocumentEditor.SetAlbumText(document, "PERFORMER", "Album Artist");

        Assert.Same(headerPerformer, document.Files[0].HeaderNodes.OfType<CueCommandNode>().First());
        Assert.Equal(new[] { "Album Artist" }, headerPerformer.Arguments);
        Assert.DoesNotContain(document.PreambleNodes.OfType<CueCommandNode>(), node => node.Command == "PERFORMER");
    }

    [Fact]
    public void SetAlbumText_creates_missing_command_in_preamble()
    {
        var document = Parse(
            "REM preamble\r\n" +
            "FILE \"album.flac\" FLAC\r\n" +
            "TRACK 01 AUDIO\r\n" +
            "INDEX 01 00:00:00\r\n");
        var unrelated = document.PreambleNodes.Single();

        CueDocumentEditor.SetAlbumText(document, "PERFORMER", "Album Artist");

        var created = Assert.IsType<CueCommandNode>(document.PreambleNodes[1]);
        Assert.Same(unrelated, document.PreambleNodes[0]);
        Assert.Equal("PERFORMER", created.Command);
        Assert.Equal(new[] { "Album Artist" }, created.Arguments);
    }

    [Fact]
    public void GetAlbumText_reads_only_first_file_header_in_multi_file_document()
    {
        var document = Parse(
            "FILE \"first.flac\" WAVE\r\n" +
            "PERFORMER First Header Artist\r\n" +
            "TRACK 01 AUDIO\r\n" +
            "INDEX 01 00:00:00\r\n" +
            "FILE \"second.flac\" FLAC\r\n" +
            "PERFORMER Second Header Artist\r\n" +
            "TRACK 02 AUDIO\r\n" +
            "INDEX 01 00:00:00\r\n");
        Assert.Equal("First Header Artist", CueDocumentEditor.GetAlbumText(document, "PERFORMER"));

        document.Files[0].HeaderNodes.Clear();
        Assert.Null(CueDocumentEditor.GetAlbumText(document, "PERFORMER"));
    }

    [Fact]
    public void SetAlbumText_ignores_later_file_headers_and_creates_in_preamble()
    {
        var document = Parse(
            "FILE \"first.flac\" WAVE\r\n" +
            "TRACK 01 AUDIO\r\n" +
            "INDEX 01 00:00:00\r\n" +
            "FILE \"second.flac\" FLAC\r\n" +
            "TITLE Later Album\r\n" +
            "TRACK 02 AUDIO\r\n" +
            "INDEX 01 00:00:00\r\n");
        var laterTitle = document.Files[1].HeaderNodes.OfType<CueCommandNode>().Single();

        CueDocumentEditor.SetAlbumText(document, "TITLE", "New Album");

        var created = Assert.IsType<CueCommandNode>(Assert.Single(document.PreambleNodes));
        Assert.Equal("TITLE", created.Command);
        Assert.Equal(new[] { "New Album" }, created.Arguments);
        Assert.Equal(new[] { "Later Album" }, laterTitle.Arguments);
    }

    [Fact]
    public void AddTrack_without_file_rejects_blank_path_and_creates_file_for_valid_path()
    {
        var rejectedDocument = Parse("TRACK 01 AUDIO\r\nINDEX 01 00:00:00\r\n");
        foreach (var audioPath in new[] { null, string.Empty, "   " })
        {
            Assert.Throws<ArgumentException>(() => CueDocumentEditor.AddTrack(
                rejectedDocument,
                new CueTrackEdit { TrackNumber = 2, TrackType = "AUDIO" },
                audioPath));
        }

        var document = Parse("TRACK 01 AUDIO\r\nINDEX 01 00:00:00\r\n");
        CueDocumentEditor.AddTrack(document, new CueTrackEdit
        {
            TrackNumber = 2,
            TrackType = "AUDIO",
            Title = "New Song",
            Performer = string.Empty,
            Songwriter = string.Empty,
            Index00 = string.Empty,
            Index01 = "00:01:00"
        }, "album.flac");

        var file = Assert.IsType<CueFileNode>(Assert.Single(CueDocumentEditor.GetFiles(document)));
        Assert.False(file.IsSynthetic);
        Assert.Equal("album.flac", file.FilePath);
        Assert.Equal("FLAC", file.FileType);
        Assert.Equal(0, document.Files.IndexOf(file));
        Assert.Single(file.Tracks);
        Assert.Equal(new[] { 2, 1 }, CueDocumentEditor.GetTracks(document).Select(track => track.TrackNumber));
    }

    [Fact]
    public void Editor_rejects_invalid_required_arguments()
    {
        var document = Parse(MultiFileCue);

        Assert.Throws<ArgumentNullException>(() => CueDocumentEditor.GetFiles(null!));
        Assert.Throws<ArgumentNullException>(() => CueDocumentEditor.GetTracks(null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => CueDocumentEditor.GetTrackEdit(document, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => CueDocumentEditor.GetTrackRow(document, 3));
        Assert.Throws<ArgumentNullException>(() => CueDocumentEditor.UpdateTrack(document, 0, null!));
        Assert.Throws<ArgumentNullException>(() => CueDocumentEditor.AddTrack(document, null!));
        Assert.Throws<ArgumentNullException>(() => CueDocumentEditor.SetAlbumText(document, null!, "value"));
    }

    private static CueDocument Parse(string text)
    {
        return CueParser.ParseText(text).Document;
    }
}
