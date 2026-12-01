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

    [Fact]
    public void Album_document_template_extracts_tracks_and_album_metadata()
    {
        var content = "唱片名称：光辉岁月-流行至尊精选CD1\r\n"
            + "唱片类别：精选集\r\n"
            + "唱片介质: 24K金碟\r\n"
            + "香港殿堂级摇滚乐队：BEYOND\r\n"
            + "资源格式：整轨WAV +套图+ LOG\r\n"
            + "音乐风格：摇滚 Rock & Roll\r\n"
            + "语种：粤语\r\n"
            + "版本：原版引进\r\n"
            + "唱片出版发行公司：河北音像出版社出版发行\r\n"
            + "发行时间：2001年03月04日\r\n"
            + "光盘内圈码：12-01-364 HDCD IFPI EDC-215\r\n"
            + "唱片编码：ISRC CN-C12-01-364-00/A.J6\r\n"
            + "唱片证书出版编号: 9/787885/130428 ISBN 7-88513-042-8\r\n"
            + "\r\n"
            + "唱片简介：\r\n"
            + "\r\n"
            + "~~~~怀念家驹~~~~\r\n"
            + "\r\n"
            + "BEYOND * * * * *永恒光辉岁月摇滚音乐流行至尊精选集！* * * * *\r\n"
            + "\r\n"
            + "\r\n"
            + "唱片曲目：\r\n"
            + "\r\n"
            + "01 旧日的足跡\r\n"
            + "02 孤单一吻\r\n"
            + "03 过去与今天\r\n"
            + "04 赤红热血\r\n"
            + "05 秘密警察\r\n"
            + "06 战胜心魔\r\n"
            + "07 爆裂都市\r\n"
            + "08 现代舞台\r\n"
            + "09 未知赛事的长跑\r\n"
            + "10 冲开一切\r\n"
            + "11 东方宝藏\r\n"
            + "12 迷离境界\r\n"
            + "13 亚拉伯跳舞女郎\r\n"
            + "14 心内心外\r\n"
            + "15 继续沉醉\r\n"
            + "16 再见理想\r\n"
            + "17 我是愤怒\r\n";

        var result = new TxtSongListParser().Parse(content);

        Assert.Equal(17, result.Entries.Count);
        Assert.Equal("旧日的足跡", result.Entries[0].Title);
        Assert.Equal("孤单一吻", result.Entries[1].Title);
        Assert.Equal("我是愤怒", result.Entries[16].Title);
        Assert.All(result.Entries, entry =>
        {
            Assert.Equal(string.Empty, entry.Performer);
            Assert.Null(entry.StartTime);
        });
        Assert.Equal(24, result.Entries[0].SourceLineNumber);
        Assert.Equal("光辉岁月-流行至尊精选CD1", result.AlbumTitle);
        Assert.Equal("BEYOND", result.AlbumPerformer);
        Assert.Empty(result.Issues);
    }

    [Fact]
    public void Album_template_accepts_plain_and_tracklist_separators()
    {
        var plain = new TxtSongListParser().Parse("唱片名称：X\r\n曲目\r\n01 A\r\n02 B\r\n");
        Assert.Equal(2, plain.Entries.Count);
        Assert.Equal("A", plain.Entries[0].Title);
        Assert.Equal("X", plain.AlbumTitle);

        var tracklist = new TxtSongListParser().Parse("曲目列表\r\n01 A\r\n");
        var entry = Assert.Single(tracklist.Entries);
        Assert.Equal("A", entry.Title);

        var english = new TxtSongListParser().Parse("Album: X\r\nTrack List\r\n01 A\r\n");
        Assert.Single(english.Entries);
        Assert.Equal("X", english.AlbumTitle);
    }

    [Fact]
    public void Space_numbered_lines_split_entries_even_without_separator()
    {
        var result = new TxtSongListParser().Parse("01 旧日的足跡\r\n02 孤单一吻\r\n");

        Assert.Equal(2, result.Entries.Count);
        Assert.Equal("旧日的足跡", result.Entries[0].Title);
        Assert.Equal("孤单一吻", result.Entries[1].Title);
        Assert.Empty(result.Issues);
    }

    [Fact]
    public void Dash_numbered_prefix_is_stripped()
    {
        var result = new TxtSongListParser().Parse("01 - 旧日的足跡\r\n");

        var entry = Assert.Single(result.Entries);
        Assert.Equal("旧日的足跡", entry.Title);
        Assert.Empty(result.Issues);
    }

    [Fact]
    public void Metadata_area_drops_noise_but_track_area_keeps_colon_titles()
    {
        var content = "唱片名称：X\r\n唱片类别：精选集\r\n曲目：\r\n夜曲：钢琴版\r\n";

        var result = new TxtSongListParser().Parse(content);

        var entry = Assert.Single(result.Entries);
        Assert.Equal("夜曲：钢琴版", entry.Title);
        Assert.Equal("X", result.AlbumTitle);
        Assert.Empty(result.Issues);
    }

    [Fact]
    public void Performer_labels_in_metadata_area_become_album_performer()
    {
        var content = "唱片名称：X\r\n歌手：某人\r\n曲目：\r\n01 A\r\n";

        var result = new TxtSongListParser().Parse(content);

        var entry = Assert.Single(result.Entries);
        Assert.Equal("A", entry.Title);
        Assert.Equal(string.Empty, entry.Performer);
        Assert.Equal("某人", result.AlbumPerformer);
    }

    [Fact]
    public void Numbered_track_lines_support_performer_split()
    {
        var content = "唱片曲目：\r\n01 周杰伦 - 夜曲\r\n02 周杰伦 - 晴天\r\n";

        var result = new TxtSongListParser().Parse(content);

        Assert.Equal(2, result.Entries.Count);
        Assert.Equal("夜曲", result.Entries[0].Title);
        Assert.Equal("周杰伦", result.Entries[0].Performer);
        Assert.Equal("晴天", result.Entries[1].Title);
        Assert.Empty(result.Issues);
    }

    [Fact]
    public void Vinyl_album_doc_extracts_bracket_titles_and_ignores_trailer()
    {
        var content = "\r\n"
            + "专辑：《西游记》电视剧插曲\r\n"
            + "演唱：群星\r\n"
            + "出版：中国录音录像出版总社\r\n"
            + "\r\n"
            + " 曲目： \r\n"
            + "\r\n"
            + "A01-《敢问路在何方》（阎肃作词，许镜清作曲，蒋大为演唱）：主题歌暨片尾曲\r\n"
            + "A02-《天竺少女》（阎肃作词，许镜清作曲，李玲玉演唱）：第二十四集插曲\r\n"
            + "A03-《晴空月儿明》（阎肃作词，许镜清作曲，叶矛演唱）：第十八集插曲\r\n"
            + "\r\n"
            + "多年老卡带，难免音质有瑕疵，请斟酌下载。\r\n"
            + "版权所有 翻录必究 数字音乐论坛\r\n";

        var result = new TxtSongListParser().Parse(content);

        Assert.Equal(3, result.Entries.Count);
        Assert.Equal("敢问路在何方", result.Entries[0].Title);
        Assert.Equal("天竺少女", result.Entries[1].Title);
        Assert.Equal("晴空月儿明", result.Entries[2].Title);
        Assert.All(result.Entries, entry =>
        {
            Assert.Equal(string.Empty, entry.Performer);
            Assert.Null(entry.StartTime);
        });
        Assert.Equal("《西游记》电视剧插曲", result.AlbumTitle);
        Assert.Equal("群星", result.AlbumPerformer);
        var issue = Assert.Single(result.Issues);
        Assert.Equal("TXT005", issue.Code);
    }

    [Fact]
    public void Bracket_title_on_single_line_is_extracted()
    {
        var result = new TxtSongListParser().Parse("《夜曲》\r\n");

        var entry = Assert.Single(result.Entries);
        Assert.Equal("夜曲", entry.Title);
        Assert.Empty(result.Issues);
    }

    [Theory]
    [InlineData("CD1曲目：")]
    [InlineData("CD 1 曲目")]
    [InlineData("Disc2曲目")]
    [InlineData("碟1曲目")]
    public void Cd_prefixed_track_separators_are_recognized(string separator)
    {
        var result = new TxtSongListParser().Parse("唱片名称：X\r\n" + separator + "\r\n01 A\r\n02 B\r\n");

        Assert.Equal(2, result.Entries.Count);
        Assert.Equal("A", result.Entries[0].Title);
        Assert.Equal("X", result.AlbumTitle);
        Assert.Empty(result.Issues);
    }
}
