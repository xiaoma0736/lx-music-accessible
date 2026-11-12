using System.Linq;
using System.Text;
using CueEditor.Core;
using Xunit;

namespace CueEditor.Core.Tests;

public sealed class CueTextEncodingTests
{
    [Fact]
    public void Detect_recognizes_utf8_bom()
    {
        var bytes = new UTF8Encoding(true).GetPreamble().Concat(new UTF8Encoding(true).GetBytes("FILE \"a.flac\" WAVE\r\n")).ToArray();
        var encoding = CueTextEncoding.Detect(bytes);

        Assert.Equal("UTF-8 BOM", encoding.Name);
        Assert.True(encoding.HasBom);
    }

    [Fact]
    public void Detect_reads_strict_utf8_without_bom()
    {
        var bytes = new UTF8Encoding(false).GetBytes("TITLE 中文歌名\r\n");
        var encoding = CueTextEncoding.Detect(bytes);

        Assert.Equal("UTF-8", encoding.Name);
        Assert.False(encoding.HasBom);
    }

    [Fact]
    public void Detect_falls_back_to_gb18030()
    {
        var bytes = Encoding.GetEncoding("GB18030").GetBytes("TITLE 中文歌名\r\n");
        var encoding = CueTextEncoding.Detect(bytes);

        Assert.Equal("GB18030", encoding.Name);
        Assert.False(encoding.HasBom);
    }

    [Fact]
    public void GetBytesWithoutBom_removes_recognized_bom()
    {
        var source = new UTF8Encoding(true).GetPreamble().Concat(new UTF8Encoding(true).GetBytes("TITLE 中文歌名\r\n")).ToArray();
        var encoding = CueTextEncoding.Detect(source);
        var content = CueTextEncoding.GetBytesWithoutBom(source, encoding);

        Assert.Equal(source.Length - 3, content.Length);
    }
}
