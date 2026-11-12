using System.Linq;
using CueEditor.Core;
using Xunit;

namespace CueEditor.Core.Tests;

public sealed class CueParserTests
{
    [Fact]
    public void ParseText_reads_file_track_title_and_index()
    {
        const string text = @"FILE ""first disk.flac"" WAVE
  TRACK 01 AUDIO
    TITLE ""First Song""
    PERFORMER First Artist
    INDEX 01 00:00:00";

        var result = CueParser.ParseText(text);
        var file = result.Document.Files.Single();
        var track = file.Tracks.Single();

        Assert.False(result.HasErrors);
        Assert.Equal("first disk.flac", file.FilePath);
        Assert.Equal("WAVE", file.FileType);
        Assert.Equal(1, track.TrackNumber);
        Assert.Equal("First Song", CueModel.GetTrackText(track, "TITLE"));
        Assert.Equal("First Artist", CueModel.GetTrackText(track, "PERFORMER"));
        Assert.Equal(new CueTime(), track.Entries.OfType<CueIndexNode>().Single().Time);
    }

    [Fact]
    public void ParseText_reads_multiple_files()
    {
        const string text = @"FILE ""disk one.flac"" WAVE
  TRACK 01 AUDIO
    INDEX 01 00:00:00
  TRACK 02 AUDIO
    INDEX 01 04:12:33
FILE ""disk two.flac"" WAVE
  TRACK 03 AUDIO
    INDEX 01 00:00:00";

        var result = CueParser.ParseText(text);

        Assert.Equal(2, result.Document.Files.Count);
        Assert.Equal("disk one.flac", result.Document.Files[0].FilePath);
        Assert.Equal(2, result.Document.Files[0].Tracks.Count);
        Assert.Equal("disk two.flac", result.Document.Files[1].FilePath);
    }

    [Fact]
    public void ParseText_reports_missing_file_and_unknown_command()
    {
        const string text = @"TRACK 01 AUDIO
  TITLE First
  UNKNOWNCOMMAND alpha beta";

        var result = CueParser.ParseText(text);

        Assert.True(result.HasErrors);
        Assert.Contains(result.Issues, issue => issue.Code == "CUE001");
        Assert.Contains(result.Issues, issue => issue.Code == "CUE004");
    }

    [Fact]
    public void ParseText_treats_index_arguments_as_operands()
    {
        const string text = "FILE \"a.flac\" FLAC\r\nTRACK 01 AUDIO\r\nINDEX 01 02:03:04\r\n";

        var result = CueParser.ParseText(text);
        var index = result.Document.Files.Single().Tracks.Single().Entries.OfType<CueIndexNode>().Single();

        Assert.True(result.Document.Issues.All(issue => issue.Severity != CueIssueSeverity.Error));
        Assert.Equal(1, index.IndexNumber);
        Assert.Equal(new CueTime(2, 3, 4), index.Time);
        Assert.Equal(new[] { "01", "02:03:04" }, index.Command.Arguments);
    }
}
