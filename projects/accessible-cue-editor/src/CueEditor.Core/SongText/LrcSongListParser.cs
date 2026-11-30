using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace CueEditor.Core.SongText;

/// <summary>
/// Parses LRC lyrics files as song lists. Every timestamp tag on a line
/// ([mm:ss], [mm:ss.ff] or [mm:ss.fff]) produces one entry using the text
/// after the tags; enhanced word-level tags (&lt;mm:ss.ff&gt;) are removed.
/// "ti:" and "ar:" metadata tags become the album title and performer.
/// Text in the "歌手 - 歌名" form is split into performer and title.
/// </summary>
public sealed class LrcSongListParser : ISongTextParser
{
    private static readonly Regex TimestampTag = new(
        @"^\d{1,3}:\d{1,2}(?:[.:]\d{1,3})?$",
        RegexOptions.Compiled);

    private static readonly Regex WordTimestamp = new(
        "<[^<>]*>",
        RegexOptions.Compiled);

    public SongTextParseResult Parse(string content)
    {
        if (content == null) throw new ArgumentNullException(nameof(content));

        var entries = new List<SongTextEntry>();
        var issues = new List<SongTextIssue>();
        var albumTitle = string.Empty;
        var albumPerformer = string.Empty;

        foreach (var line in SongTextLines.SplitLines(content))
        {
            var trimmed = line.Text.Trim();
            if (trimmed.Length == 0) continue;

            var timestamps = new List<string>();
            var position = 0;
            while (position < trimmed.Length && trimmed[position] == '[')
            {
                var close = trimmed.IndexOf(']', position + 1);
                if (close < 0) break;

                var tag = trimmed.Substring(position + 1, close - position - 1);
                position = close + 1;
                if (TimestampTag.IsMatch(tag))
                {
                    timestamps.Add(tag);
                    continue;
                }

                var separatorIndex = tag.IndexOf(':');
                if (separatorIndex < 0) continue;

                var key = tag.Substring(0, separatorIndex).Trim();
                var value = tag.Substring(separatorIndex + 1).Trim();
                if (string.Equals(key, "ti", StringComparison.OrdinalIgnoreCase))
                {
                    albumTitle = value;
                }
                else if (string.Equals(key, "ar", StringComparison.OrdinalIgnoreCase))
                {
                    albumPerformer = value;
                }
            }

            var remainder = trimmed.Substring(position).Trim();
            if (timestamps.Count == 0)
            {
                if (remainder.Length > 0)
                {
                    issues.Add(new SongTextIssue(
                        SongTextIssueSeverity.Warning,
                        "LRC001",
                        line.Number,
                        $"第 {line.Number} 行：没有时间戳的文本行“{remainder}”已被忽略。"));
                }

                continue;
            }

            remainder = WordTimestamp.Replace(remainder, string.Empty).Trim();
            if (remainder.Length == 0) continue;

            var (performer, title) = SplitPerformerTitle(remainder);
            foreach (var tag in timestamps)
            {
                if (!TryParseTimestamp(tag, out var time))
                {
                    issues.Add(new SongTextIssue(
                        SongTextIssueSeverity.Warning,
                        "LRC002",
                        line.Number,
                        $"第 {line.Number} 行：无法解析的时间戳“[{tag}]”，已跳过。"));
                    continue;
                }

                entries.Add(new SongTextEntry
                {
                    Title = title,
                    Performer = performer,
                    StartTime = time.ToString(),
                    SourceLineNumber = line.Number
                });
            }
        }

        return new SongTextParseResult(entries, issues, albumTitle, albumPerformer);
    }

    private static bool TryParseTimestamp(string tag, out CueTime time)
    {
        time = default;
        var colonIndex = tag.IndexOf(':');
        if (colonIndex < 0) return false;

        var styles = NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite;
        if (!int.TryParse(tag.Substring(0, colonIndex), styles, CultureInfo.InvariantCulture, out var minutes)
            || minutes < 0)
        {
            return false;
        }

        var rest = tag.Substring(colonIndex + 1);
        var separatorIndex = rest.IndexOfAny(new[] { '.', ':' });
        var secondsText = separatorIndex < 0 ? rest : rest.Substring(0, separatorIndex);
        if (!int.TryParse(secondsText, styles, CultureInfo.InvariantCulture, out var seconds)
            || seconds < 0
            || seconds > 59)
        {
            return false;
        }

        long fractionFrames = 0;
        if (separatorIndex >= 0
            && !SongTextTime.TryFractionToFrames(rest.Substring(separatorIndex + 1), out fractionFrames))
        {
            return false;
        }

        var totalFrames = ((minutes * 60L) + seconds) * CueTime.FramesPerSecond + fractionFrames;
        time = CueTime.FromTotalFrames(totalFrames);
        return true;
    }

    private static (string Performer, string Title) SplitPerformerTitle(string text)
    {
        foreach (var separator in new[] { " - ", "—", "－" })
        {
            var index = text.IndexOf(separator, StringComparison.Ordinal);
            if (index <= 0) continue;

            var performer = text.Substring(0, index).Trim();
            var title = text.Substring(index + separator.Length).Trim();
            if (performer.Length > 0 && title.Length > 0) return (performer, title);
        }

        return (string.Empty, text);
    }
}
