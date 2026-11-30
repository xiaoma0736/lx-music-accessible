using System;
using System.IO;
using System.Linq;
using System.Text;
using CueEditor.Core.SongText;
using Xunit;

namespace CueEditor.Core.Tests.SongText;

public sealed class SongTextStorageTests
{
    [Fact]
    public void Read_detects_utf8_with_bom()
    {
        var path = TemporaryPath(".txt");
        try
        {
            var encoding = new UTF8Encoding(true);
            File.WriteAllBytes(path, encoding.GetPreamble().Concat(encoding.GetBytes("标题")).ToArray());

            var file = SongTextStorage.Read(path);

            Assert.Equal("标题", file.Text);
            Assert.Equal("UTF-8 BOM", file.Encoding.Name);
        }
        finally
        {
            Cleanup(path);
        }
    }

    [Fact]
    public void Read_detects_gb18030()
    {
        var path = TemporaryPath(".txt");
        try
        {
            File.WriteAllBytes(path, Encoding.GetEncoding("GB18030").GetBytes("中文列表"));

            var file = SongTextStorage.Read(path);

            Assert.Equal("中文列表", file.Text);
            Assert.Equal("GB18030", file.Encoding.Name);
        }
        finally
        {
            Cleanup(path);
        }
    }

    [Fact]
    public void Read_detects_utf16_le_with_bom()
    {
        var path = TemporaryPath(".txt");
        try
        {
            File.WriteAllBytes(path, Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes("文本")).ToArray());

            var file = SongTextStorage.Read(path);

            Assert.Equal("文本", file.Text);
            Assert.Equal("UTF-16 LE", file.Encoding.Name);
        }
        finally
        {
            Cleanup(path);
        }
    }

    [Fact]
    public void Read_rejects_invalid_text_instead_of_replacing_characters()
    {
        var path = TemporaryPath(".txt");
        try
        {
            File.WriteAllBytes(path, new byte[] { 0xFF, 0xFE, 0x00 });

            Assert.ThrowsAny<DecoderFallbackException>(() => SongTextStorage.Read(path));
        }
        finally
        {
            Cleanup(path);
        }
    }

    [Fact]
    public void Read_requires_a_path()
    {
        Assert.Throws<ArgumentException>(() => SongTextStorage.Read(" "));
    }

    private static string TemporaryPath(string extension)
    {
        return Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + extension);
    }

    private static void Cleanup(params string[] paths)
    {
        foreach (var path in paths)
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }
}
