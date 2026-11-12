using System;
using System.Linq;
using System.Text;

namespace CueEditor.Core;

public sealed record CueEncodingInfo(
    string Name,
    Encoding Encoding,
    bool HasBom)
{
    public static CueEncodingInfo Utf8WithBom { get; } =
        new("UTF-8 BOM", new UTF8Encoding(true), true);

    public static CueEncodingInfo Utf8WithoutBom { get; } =
        new("UTF-8", new UTF8Encoding(false), false);

    public static CueEncodingInfo Gb18030 { get; } =
        new("GB18030", Encoding.GetEncoding("GB18030"), false);

    public static CueEncodingInfo Ansi { get; } =
        new("Windows ANSI", Encoding.Default, false);
}

public static class CueTextEncoding
{
    public static CueEncodingInfo Detect(byte[] bytes)
    {
        if (bytes == null) throw new ArgumentNullException(nameof(bytes));

        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            return CueEncodingInfo.Utf8WithBom;
        }

        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
        {
            return new CueEncodingInfo("UTF-16 LE", new UnicodeEncoding(false, true), true);
        }

        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
        {
            return new CueEncodingInfo("UTF-16 BE", new UnicodeEncoding(true, false), true);
        }

        try
        {
            var strictUtf8 = new UTF8Encoding(false, true);
            strictUtf8.GetString(bytes);
            return CueEncodingInfo.Utf8WithoutBom;
        }
        catch (DecoderFallbackException)
        {
            return CueEncodingInfo.Gb18030;
        }
    }

    public static byte[] GetBytesWithoutBom(byte[] bytes, CueEncodingInfo encoding)
    {
        if (bytes == null) throw new ArgumentNullException(nameof(bytes));
        if (encoding == null) throw new ArgumentNullException(nameof(encoding));
        if (!encoding.HasBom) return bytes.ToArray();

        var preambleLength = encoding.Encoding.GetPreamble().Length;
        if (bytes.Length < preambleLength) return bytes.ToArray();

        var content = new byte[bytes.Length - preambleLength];
        Array.Copy(bytes, preambleLength, content, 0, content.Length);
        return content;
    }
}
