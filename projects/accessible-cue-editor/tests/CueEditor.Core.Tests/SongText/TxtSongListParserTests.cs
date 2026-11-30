using System.Linq;
using CueEditor.Core.SongText;
using Xunit;

namespace CueEditor.Core.Tests.SongText;

public sealed class TxtSongListParserTests
{
    [Fact]
    public void Parses_labeled_blocks_with_chinese_and_english_fields()
    {
        var content = "标题：夜曲\n"
            + "表演者：周杰伦\n"
            + "开始：03:45\n"
            + "\n"
            + "Title: Song B\n"
            + "Artist: Someone\n"
            + "时长：04:29.50\n";

        var result = new TxtSongListParser().Parse(content);

        Assert.Equal(2, result.Entries.Count);
        Assert.Equal("夜曲", result.Entries[0].Title);
        Assert.Equal("周杰伦", result.Entries[0].Performer);
        Assert.Equal("03:45:00", result.Entries[0].StartTime);
        Assert.Equal(1, result.Entries[0].SourceLineNumber);
        Assert.Equal("Song B", result.Entries[1].Title);
        Assert.Equal("Someone", result.Entries[1].Performer);
        Assert.Equal("04:29:38", result.Entries[1].StartTime);
        Assert.Equal(5, result.Entries[1].SourceLineNumber);
        Assert.Empty(result.Issues);
    }

    [Fact]
    public void Parses_unlabeled_sequence_as_title_then_performer()
    {
        var content = "第一首歌\n歌手一\n\n第二首歌\n歌手二\n";

        var result = new TxtSongListParser().Parse(content);

        Assert.Equal(2, result.Entries.Count);
        Assert.Equal("第一首歌", result.Entries[0].Title);
        Assert.Equal("歌手一", result.Entries[0].Performer);
        Assert.Null(result.Entries[0].StartTime);
        Assert.Equal(1, result.Entries[0].SourceLineNumber);
        Assert.Equal("第二首歌", result.Entries[1].Title);
        Assert.Equal("歌手二", result.Entries[1].Performer);
        Assert.Equal(4, result.Entries[1].SourceLineNumber);
        Assert.Empty(result.Issues);
    }

    [Fact]
    public void Numbered_prefixes_start_new_entries_and_split_performer()
    {
        var content = "01. 周杰伦 - 夜曲\n02. 周杰伦 - 晴天\n[3] 歌手三 - 第三首\n";

        var result = new TxtSongListParser().Parse(content);

        Assert.Equal(3, result.Entries.Count);
        Assert.Equal("夜曲", result.Entries[0].Title);
        Assert.Equal("周杰伦", result.Entries[0].Performer);
        Assert.Equal(1, result.Entries[0].SourceLineNumber);
        Assert.Equal("晴天", result.Entries[1].Title);
        Assert.Equal(2, result.Entries[1].SourceLineNumber);
        Assert.Equal("第三首", result.Entries[2].Title);
        Assert.Equal("歌手三", result.Entries[2].Performer);
        Assert.Equal(3, result.Entries[2].SourceLineNumber);
        Assert.Empty(result.Issues);
    }

    [Fact]
    public void Cue_index_label_uses_cue_frame_format()
    {
        var result = new TxtSongListParser().Parse("标题：A\nINDEX 00:00:30\n");

        var entry = Assert.Single(result.Entries);
        Assert.Equal("A", entry.Title);
        Assert.Equal("00:00:30", entry.StartTime);
        Assert.Empty(result.Issues);
    }

    [Fact]
    public void Invalid_labeled_time_warns()
    {
        var result = new TxtSongListParser().Parse("标题：A\nINDEX abc\n");

        var entry = Assert.Single(result.Entries);
        Assert.Null(entry.StartTime);
        var issue = Assert.Single(result.Issues);
        Assert.Equal("TXT002", issue.Code);
        Assert.Equal(2, issue.LineNumber);
    }

    [Fact]
    public void Duplicate_time_warns_and_keeps_first()
    {
        var result = new TxtSongListParser().Parse("标题：歌\n时间：01:00\n01:30\n");

        var entry = Assert.Single(result.Entries);
        Assert.Equal("01:00:00", entry.StartTime);
        var issue = Assert.Single(result.Issues);
        Assert.Equal("TXT004", issue.Code);
        Assert.Equal(3, issue.LineNumber);
    }

    [Fact]
    public void Extra_line_warns_and_is_ignored()
    {
        var result = new TxtSongListParser().Parse("第一首\n歌手一\n备注行\n");

        var entry = Assert.Single(result.Entries);
        Assert.Equal("第一首", entry.Title);
        Assert.Equal("歌手一", entry.Performer);
        var issue = Assert.Single(result.Issues);
        Assert.Equal("TXT001", issue.Code);
        Assert.Equal(3, issue.LineNumber);
    }

    [Fact]
    public void Block_without_title_is_skipped_with_warning()
    {
        var result = new TxtSongListParser().Parse("表演者：某人\n时间：03:00\n");

        Assert.Empty(result.Entries);
        var issue = Assert.Single(result.Issues);
        Assert.Equal("TXT003", issue.Code);
    }

    [Fact]
    public void Pure_number_line_is_ignored()
    {
        var result = new TxtSongListParser().Parse("01\n\n第一首\n");

        var entry = Assert.Single(result.Entries);
        Assert.Equal("第一首", entry.Title);
        Assert.Empty(result.Issues);
    }

    [Fact]
    public void Accepts_lf_line_endings_and_blank_content()
    {
        var parsed = new TxtSongListParser().Parse("标题：A\n表演者：B\n");
        var entry = Assert.Single(parsed.Entries);
        Assert.Equal("A", entry.Title);
        Assert.Equal("B", entry.Performer);

        var empty = new TxtSongListParser().Parse("\n\n\n");
        Assert.Empty(empty.Entries);
        Assert.Empty(empty.Issues);
    }
}
