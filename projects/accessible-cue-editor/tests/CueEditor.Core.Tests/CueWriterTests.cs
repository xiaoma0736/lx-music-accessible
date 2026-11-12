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
}