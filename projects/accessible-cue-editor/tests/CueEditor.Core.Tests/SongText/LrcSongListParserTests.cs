using CueEditor.Core.SongText;
using Xunit;

namespace CueEditor.Core.Tests.SongText;

public sealed class LrcSongListParserTests
{
    [Fact]
    public void Parses_timestamps_metadata_and_performer_split()
    {
        var content = "[ti:精选集]\n"
            + "[ar:群星]\n"
            + "[00:12.50]周杰伦 - 夜曲\n"
            + "[00:45]前奏\n";

        var result = new LrcSongListParser().Parse(content);

        Assert.Equal("精选集", result.AlbumTitle);
        Assert.Equal("群星", result.AlbumPerformer);
        Assert.Equal(2, result.Entries.Count);
        Assert.Equal("夜曲", result.Entries[0].Title);
        Assert.Equal("周杰伦", result.Entries[0].Performer);
        Assert.Equal("00:12:38", result.Entries[0].StartTime);
        Assert.Equal(3, result.Entries[0].SourceLineNumber);
        Assert.Equal("前奏", result.Entries[1].Title);
        Assert.Equal(string.Empty, result.Entries[1].Performer);
        Assert.Equal("00:45:00", result.Entries[1].StartTime);
        Assert.Empty(result.Issues);
    }

    [Fact]
    public void Multiple_timestamps_produce_multiple_entries()
    {
        var result = new LrcSongListParser().Parse("[00:01.00][00:05.00]副歌\n");

        Assert.Equal(2, result.Entries.Count);
        Assert.Equal("00:01:00", result.Entries[0].StartTime);
        Assert.Equal("00:05:00", result.Entries[1].StartTime);
        Assert.All(result.Entries, entry => Assert.Equal("副歌", entry.Title));
        Assert.Empty(result.Issues);
    }

    [Fact]
    public void Millisecond_fractions_convert_to_frames()
    {
        var result = new LrcSongListParser().Parse("[01:23.456]歌\n");

        var entry = Assert.Single(result.Entries);
        Assert.Equal("01:23:34", entry.StartTime);
        Assert.Empty(result.Issues);
    }

    [Fact]
    public void Word_level_timestamps_are_stripped()
    {
        var result = new LrcSongListParser().Parse("[00:10.00]<00:10.50>字<00:11.00>词\n");

        var entry = Assert.Single(result.Entries);
        Assert.Equal("字词", entry.Title);
        Assert.Equal("00:10:00", entry.StartTime);
        Assert.Empty(result.Issues);
    }

    [Fact]
    public void Line_without_timestamp_warns()
    {
        var result = new LrcSongListParser().Parse("纯文本\n");

        Assert.Empty(result.Entries);
        var issue = Assert.Single(result.Issues);
        Assert.Equal("LRC001", issue.Code);
        Assert.Equal(1, issue.LineNumber);
    }

    [Fact]
    public void Invalid_timestamp_warns_and_skips_entry()
    {
        var result = new LrcSongListParser().Parse("[99:99.99]歌\n");

        Assert.Empty(result.Entries);
        var issue = Assert.Single(result.Issues);
        Assert.Equal("LRC002", issue.Code);
    }

    [Fact]
    public void Em_dash_splits_performer_and_title()
    {
        var result = new LrcSongListParser().Parse("[00:10.00]周杰伦—夜曲\n");

        var entry = Assert.Single(result.Entries);
        Assert.Equal("周杰伦", entry.Performer);
        Assert.Equal("夜曲", entry.Title);
        Assert.Empty(result.Issues);
    }
}
