using System;

namespace CueEditor.Core.SongText;

public enum SongTextFormat
{
    Txt = 0,
    Lrc = 1,
    Csv = 2,
    Tsv = 3
}

public static class SongTextParsers
{
    public static ISongTextParser Resolve(SongTextFormat format)
    {
        return format switch
        {
            SongTextFormat.Txt => new TxtSongListParser(),
            SongTextFormat.Lrc => new LrcSongListParser(),
            SongTextFormat.Csv => DelimitedSongListParser.Csv,
            SongTextFormat.Tsv => DelimitedSongListParser.Tsv,
            _ => throw new ArgumentOutOfRangeException(nameof(format))
        };
    }

    public static bool TryResolveFromExtension(string? extension, out SongTextFormat format)
    {
        format = SongTextFormat.Txt;
        if (string.IsNullOrWhiteSpace(extension)) return false;

        switch (extension!.TrimStart('.').ToLowerInvariant())
        {
            case "txt":
                format = SongTextFormat.Txt;
                return true;
            case "lrc":
                format = SongTextFormat.Lrc;
                return true;
            case "csv":
                format = SongTextFormat.Csv;
                return true;
            case "tsv":
                format = SongTextFormat.Tsv;
                return true;
            default:
                return false;
        }
    }
}
