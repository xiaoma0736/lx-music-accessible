using System.Linq;
using CueEditor.Core.SongText;
using Xunit;

namespace CueEditor.Core.Tests.SongText;

public sealed class DelimitedSongListParserTests
{
    [Fact]
    public void Csv_header_with_chinese_columns_maps_by_name()
    {
        var content = "表演者,标题,时长\n周杰伦,夜曲,03:45\n";

        var result = DelimitedSongListParser.Csv.Parse(content);

        var entry = Assert.Single(result.Entries);
        Assert.Equal("夜曲", entry.Title);
        Assert.Equal("周杰伦", entry.Performer);
        Assert.Equal("03:45:00", entry.StartTime);
        Assert.Equal(2, entry.SourceLineNumber);
        Assert.Empty(result.Issues);
    }

    [Fact]
    public void Csv_header_with_english_columns_and_hours()
    {
        var content = "Title,Artist,Time\nSong A,Artist A,1:02:03\n";

        var result = DelimitedSongListParser.Csv.Parse(content);

        var entry = Assert.Single(result.Entries);
        Assert.Equal("Song A", entry.Title);
        Assert.Equal("Artist A", entry.Performer);
        Assert.Equal("62:03:00", entry.StartTime);
        Assert.Empty(result.Issues);
    }

    [Fact]
    public void Headerless_rows_use_default_column_order()
    {
        var result = DelimitedSongListParser.Csv.Parse("夜曲,周杰伦,03:45\n");

        var entry = Assert.Single(result.Entries);
        Assert.Equal("夜曲", entry.Title);
        Assert.Equal("周杰伦", entry.Performer);
        Assert.Equal("03:45:00", entry.StartTime);
        Assert.Empty(result.Issues);
    }

    [Fact]
    public void Tsv_parses_tab_delimited_rows()
    {
        var content = "标题\t表演者\nA\tB\n";

        var result = DelimitedSongListParser.Tsv.Parse(content);

        var entry = Assert.Single(result.Entries);
        Assert.Equal("A", entry.Title);
        Assert.Equal("B", entry.Performer);
        Assert.Empty(result.Issues);
    }

    [Fact]
    public void Quoted_fields_keep_delimiters_and_escaped_quotes()
    {
        var content = "标题,表演者\n"
            + "\"含,逗号\",\"说\"\"嗨\"\"\"\n";

        var result = DelimitedSongListParser.Csv.Parse(content);

        var entry = Assert.Single(result.Entries);
        Assert.Equal("含,逗号", entry.Title);
        Assert.Equal("说\"嗨\"", entry.Performer);
        Assert.Empty(result.Issues);
    }

    [Fact]
    public void Quoted_newlines_stay_inside_one_row()
    {
        var content = "标题,表演者\n"
            + "\"多\n行\",B\n";

        var result = DelimitedSongListParser.Csv.Parse(content);

        var entry = Assert.Single(result.Entries);
        Assert.Equal("多\n行", entry.Title);
        Assert.Equal("B", entry.Performer);
        Assert.Equal(2, entry.SourceLineNumber);
        Assert.Empty(result.Issues);
    }

    [Fact]
    public void Missing_columns_report_error_and_skip_row()
    {
        var result = DelimitedSongListParser.Csv.Parse("标题,表演者,时长\nA,B\n");

        Assert.Empty(result.Entries);
        Assert.True(result.HasErrors);
        var issue = Assert.Single(result.Issues);
        Assert.Equal("DEL001", issue.Code);
        Assert.Equal(2, issue.LineNumber);
    }

    [Fact]
    public void Invalid_time_warns_and_keeps_entry_without_time()
    {
        var result = DelimitedSongListParser.Csv.Parse("标题,表演者,时长\nA,B,abc\n");

        var entry = Assert.Single(result.Entries);
        Assert.Null(entry.StartTime);
        var issue = Assert.Single(result.Issues);
        Assert.Equal("DEL002", issue.Code);
        Assert.False(result.HasErrors);
    }

    [Fact]
    public void Row_without_title_warns_and_is_skipped()
    {
        var result = DelimitedSongListParser.Csv.Parse("标题,表演者\n,B\n");

        Assert.Empty(result.Entries);
        var issue = Assert.Single(result.Issues);
        Assert.Equal("DEL003", issue.Code);
    }

    [Fact]
    public void Empty_rows_are_skipped_silently()
    {
        var content = "标题,表演者\n\n,,\nA,B\n";

        var result = DelimitedSongListParser.Csv.Parse(content);

        var entry = Assert.Single(result.Entries);
        Assert.Equal("A", entry.Title);
        Assert.Equal("B", entry.Performer);
        Assert.Empty(result.Issues);
    }
}
