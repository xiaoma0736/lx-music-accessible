using CueEditor.Core;
using Xunit;

namespace CueEditor.Core.Tests;

public sealed class CueWriterTests
{
    [Fact]
    public void Write_preserves_simple_document_exactly()
    {
        const string text = @"REM COMMENT ""source album""
FILE ""first disk.flac"" WAVE
  TRACK 01 AUDIO
    TITLE ""First Song""
    INDEX 01 00:00:00
";

        var parsed = CueParser.ParseText(text);

        Assert.Equal(text, CueWriter.Write(parsed.Document));
    }

    [Fact]
    public void Write_preserves_unknown_commands_blank_lines_and_line_endings()
    {
        const string text = "REM ONE\r\n\r\nUNKNOWN alpha\r\nFILE \"a.flac\" FLAC\r\n  TRACK 01 AUDIO\r\n    UNKNOWN inside beta\r\n    INDEX 01 00:02:03\r\n";

        var parsed = CueParser.ParseText(text);

        Assert.Equal(text, CueWriter.Write(parsed.Document));
    }

    [Fact]
    public void Write_respects_documents_without_final_newline()
    {
        const string text = "FILE \"a.flac\" FLAC\r\nTRACK 01 AUDIO\r\nINDEX 01 00:00:00";

        var parsed = CueParser.ParseText(text);
        var written = CueWriter.Write(parsed.Document);

        Assert.Equal(text, written);
        Assert.False(parsed.Document.EndsWithNewLine);
    }


    [Fact]
    public void SetTrackText_round_trips_quoted_and_non_ascii_edits()
    {
        const string original = "FILE \"a.flac\" FLAC\r\nTRACK 01 AUDIO\r\nTITLE Old Song\r\nINDEX 01 00:00:00\r\n";
        var parsed = CueParser.ParseText(original);
        var track = parsed.Document.Files[0].Tracks[0];

        CueModel.SetTrackText(track, "TITLE", "My Edited Song \u4e13\u8f91");
        var written = CueWriter.Write(parsed.Document);

        Assert.Contains("TITLE \"My Edited Song \u4e13\u8f91\"", written);
        var reparsed = CueParser.ParseText(written);

        Assert.Equal(
            "My Edited Song \u4e13\u8f91",
            CueModel.GetTrackText(reparsed.Document.Files[0].Tracks[0], "TITLE"));
        Assert.Equal(written, CueWriter.Write(reparsed.Document));
    }
    [Fact]
    public void Write_preserves_mixed_original_line_endings_for_unedited_documents()
    {
        const string text = "REM LF\nFILE \"a.flac\" FLAC\rTRACK 01 AUDIO\r\nTITLE Song\nINDEX 01 00:00:00";

        var parsed = CueParser.ParseText(text);

        Assert.Equal(text, CueWriter.Write(parsed.Document));
    }

    [Fact]
    public void Write_uses_document_new_line_for_added_nodes()
    {
        const string text = "FILE \"a.flac\" FLAC\nTRACK 01 AUDIO";
        var parsed = CueParser.ParseText(text);
        var track = parsed.Document.Files[0].Tracks[0];

        CueModel.SetTrackText(track, "TITLE", "Song");
        var written = CueWriter.Write(parsed.Document);

        Assert.Equal("FILE \"a.flac\" FLAC\nTRACK 01 AUDIO\nTITLE Song", written);
    }
}
