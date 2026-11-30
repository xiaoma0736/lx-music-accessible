using System;
using System.IO;

namespace CueEditor.Core.SongText;

/// <summary>A song text file decoded with strict encoding detection.</summary>
public sealed record SongTextFile(string Text, CueEncodingInfo Encoding);

public static class SongTextStorage
{
    /// <summary>
    /// Reads a song text file using the same strict encoding detection as CUE
    /// files. Invalid text throws instead of being decoded with replacement
    /// characters.
    /// </summary>
    public static SongTextFile Read(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException("路径不能为空。", nameof(path));
        }

        var fullPath = Path.GetFullPath(path);
        var bytes = File.ReadAllBytes(fullPath);
        var encoding = CueTextEncoding.Detect(bytes);
        var contentBytes = CueTextEncoding.GetBytesWithoutBom(bytes, encoding);
        var text = encoding.Encoding.GetString(contentBytes);
        return new SongTextFile(text, encoding);
    }
}
