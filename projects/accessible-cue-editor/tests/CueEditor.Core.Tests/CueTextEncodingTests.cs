using System.IO;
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
    [Fact]
    public void Detect_rejects_invalid_utf8_after_bom()
    {
        var bytes = new byte[] { 0xEF, 0xBB, 0xBF, 0xC3, 0x28 };

        var exception = Assert.Throws<DecoderFallbackException>(
            () => CueTextEncoding.Detect(bytes));

        Assert.Contains("UTF-8 BOM", exception.Message);
        Assert.Contains("Manual encoding selection", exception.Message);
    }

    [Theory]
    [InlineData("UTF-16 LE")]
    [InlineData("UTF-16 BE")]
    public void Detect_rejects_odd_length_utf16_bom_payload(string encodingName)
    {
        var encoding = encodingName == "UTF-16 LE"
            ? new CueEncodingInfo(encodingName, Encoding.Unicode, true)
            : new CueEncodingInfo(encodingName, Encoding.BigEndianUnicode, true);
        var bytes = encoding.Encoding.GetPreamble().Concat(new byte[] { 0x41 }).ToArray();

        var exception = Assert.Throws<DecoderFallbackException>(
            () => CueTextEncoding.Detect(bytes));

        Assert.Contains(encodingName, exception.Message);
        Assert.Contains("odd byte count", exception.Message);
        Assert.Contains("Manual encoding selection", exception.Message);
    }

    [Theory]
    [InlineData("UTF-16 LE")]
    [InlineData("UTF-16 BE")]
    public void Detect_rejects_malformed_utf16_bom_payload(string encodingName)
    {
        var encoding = encodingName == "UTF-16 LE"
            ? new CueEncodingInfo(encodingName, Encoding.Unicode, true)
            : new CueEncodingInfo(encodingName, Encoding.BigEndianUnicode, true);
        var bytes = encoding.Encoding.GetPreamble()
            .Concat(new[]
            {
                encodingName == "UTF-16 LE" ? (byte)0x00 : (byte)0xD8,
                encodingName == "UTF-16 LE" ? (byte)0xD8 : (byte)0x00,
            })
            .ToArray();

        var exception = Assert.Throws<DecoderFallbackException>(
            () => CueTextEncoding.Detect(bytes));

        Assert.Contains(encodingName, exception.Message);
        Assert.Contains("invalid UTF-16", exception.Message);
        Assert.Contains("Manual encoding selection", exception.Message);
    }

    [Fact]
    public void Detect_rejects_bytes_that_cannot_be_decoded_without_replacement()
    {
        // This sequence is not strict UTF-8 or strict GB18030.
        Assert.ThrowsAny<DecoderFallbackException>(
            () => CueTextEncoding.Detect(new byte[] { 0x81, 0x30, 0x41 }));
    }

    [Fact]
    public void Detect_uses_windows_ansi_after_strict_gb18030_fails()
    {
        var windowsAnsi = new CueEncodingInfo(
            "Windows ANSI",
            Encoding.GetEncoding(1252),
            false);

        // The first byte is invalid strict UTF-8 and starts an incomplete GB18030
        // sequence; it is valid (but reserved) in Windows-1252.
        var encoding = CueTextEncoding.Detect(new byte[] { 0x81, 0x30 }, windowsAnsi);

        Assert.Same(windowsAnsi, encoding);
    }

    [Fact]
    public void Ansi_encoding_round_trips_non_ascii_content()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".cue");
        const string text = "TITLE ?? ANSI\r\nFILE \"??.flac\" FLAC\r\nTRACK 01 AUDIO\r\nTITLE ANSI ??\r\nINDEX 01 00:00:00\r\n";
        var document = CueParser.ParseText(text).Document;

        try
        {
            CueStorage.Save(document, path, CueEncodingInfo.Ansi, true);
            var bytes = File.ReadAllBytes(path);

            Assert.Equal(CueEncodingInfo.Ansi.Encoding.GetBytes(text), bytes);
            Assert.Equal(
                "ANSI ??",
                CueModel.GetTrackText(
                    CueParser.ParseText(CueEncodingInfo.Ansi.Encoding.GetString(bytes))
                        .Document.Files[0].Tracks[0],
                    "TITLE"));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }
}
