using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CueEditor.Core.SongText;

/// <summary>
/// Parses plain-text song lists. Songs are separated by blank lines, or by
/// numbered prefixes such as "01.", "1、", "[3]" inside the same block. Each
/// song accepts labeled fields (Chinese or English labels followed by ":" or
/// "：") and unlabeled lines: the first unlabeled line is the title and the
/// second one is the performer. Unlabeled lines that look like a time value
/// become the start time. A single-line song may use the "歌手 - 歌名" form.
/// </summary>
public sealed class TxtSongListParser : ISongTextParser
{
    private static readonly HashSet<string> TitleLabels =
        new(StringComparer.OrdinalIgnoreCase) { "标题", "歌名", "歌曲", "曲目", "title", "track", "song" };

    private static readonly HashSet<string> PerformerLabels =
        new(StringComparer.OrdinalIgnoreCase) { "表演者", "歌手", "演唱", "艺人", "artist", "performer", "singer" };

    private static readonly HashSet<string> TimeLabels =
        new(StringComparer.OrdinalIgnoreCase) { "开始", "时间", "时长", "start", "time", "duration" };

    private static readonly HashSet<string> CueIndexLabels =
        new(StringComparer.OrdinalIgnoreCase) { "index", "cue", "索引" };

    public SongTextParseResult Parse(string content)
    {
        if (content == null) throw new ArgumentNullException(nameof(content));

        var entries = new List<SongTextEntry>();
        var issues = new List<SongTextIssue>();
        var block = new List<(int LineNumber, string Text)>();

        foreach (var line in SongTextLines.SplitLines(content))
        {
            if (string.IsNullOrWhiteSpace(line.Text))
            {
                FlushBlock(block, entries, issues);
                continue;
            }

            block.Add(line);
        }

        FlushBlock(block, entries, issues);
        return new SongTextParseResult(entries, issues);
    }

    private static void FlushBlock(
        List<(int LineNumber, string Text)> block,
        List<SongTextEntry> entries,
        List<SongTextIssue> issues)
    {
        if (block.Count == 0) return;

        string? title = null;
        string? performer = null;
        CueTime? startTime = null;
        int? entryStartLine = null;

        void EmitPending(int warningLine)
        {
            if (title == null && performer == null && startTime == null) return;
            if (string.IsNullOrWhiteSpace(title))
            {
                issues.Add(new SongTextIssue(
                    SongTextIssueSeverity.Warning,
                    "TXT003",
                    warningLine,
                    $"第 {warningLine} 行：条目缺少标题，已跳过。"));
            }
            else
            {
                entries.Add(new SongTextEntry
                {
                    Title = title!.Trim(),
                    Performer = (performer ?? string.Empty).Trim(),
                    StartTime = startTime?.ToString(),
                    SourceLineNumber = entryStartLine ?? block[0].LineNumber
                });
            }

            title = null;
            performer = null;
            startTime = null;
            entryStartLine = null;
        }

        foreach (var (lineNumber, text) in block)
        {
            var trimmed = text.Trim();
            var isLabeled = TrySplitLabel(trimmed, out var label, out var value)
                || TrySplitSpaceLabel(trimmed, out label, out value);
            if (isLabeled)
            {
                if (TitleLabels.Contains(label))
                {
                    title ??= value;
                    entryStartLine ??= lineNumber;
                    continue;
                }

                if (PerformerLabels.Contains(label))
                {
                    performer ??= value;
                    entryStartLine ??= lineNumber;
                    continue;
                }

                if (TimeLabels.Contains(label))
                {
                    AssignTime(value, lineNumber, flexible: true, ref startTime, ref entryStartLine, issues);
                    continue;
                }

                if (CueIndexLabels.Contains(label))
                {
                    AssignTime(value, lineNumber, flexible: false, ref startTime, ref entryStartLine, issues);
                    continue;
                }
            }

            var content = StripTrackNumberPrefix(trimmed, out var hadPrefix);
            if (content.Length == 0) continue;

            if (hadPrefix) EmitPending(lineNumber);

            var canSplitPerformer = hadPrefix || block.Count == 1;
            if (canSplitPerformer
                && title == null
                && performer == null
                && TrySplitPerformerTitle(content, out var splitPerformer, out var splitTitle))
            {
                performer = splitPerformer;
                title = splitTitle;
                entryStartLine ??= lineNumber;
                continue;
            }

            if (SongTextTime.TryParse(content, out var parsedTime))
            {
                if (startTime.HasValue)
                {
                    issues.Add(new SongTextIssue(
                        SongTextIssueSeverity.Warning,
                        "TXT004",
                        lineNumber,
                        $"第 {lineNumber} 行：重复的时间值“{content}”已被忽略。"));
                }
                else
                {
                    startTime = parsedTime;
                    entryStartLine ??= lineNumber;
                }

                continue;
            }

            if (title == null)
            {
                title = content;
                entryStartLine ??= lineNumber;
            }
            else if (performer == null)
            {
                performer = content;
            }
            else
            {
                issues.Add(new SongTextIssue(
                    SongTextIssueSeverity.Warning,
                    "TXT001",
                    lineNumber,
                    $"第 {lineNumber} 行：多余的文本行“{content}”已被忽略。"));
            }
        }

        EmitPending(block[0].LineNumber);
        block.Clear();
    }

    private static void AssignTime(
        string value,
        int lineNumber,
        bool flexible,
        ref CueTime? startTime,
        ref int? entryStartLine,
        List<SongTextIssue> issues)
    {
        CueTime parsedTime = default;
        var parsed = flexible
            ? SongTextTime.TryParse(value, out parsedTime)
            : SongTextTime.TryParseCue(value, out parsedTime);
        if (!parsed)
        {
            issues.Add(new SongTextIssue(
                SongTextIssueSeverity.Warning,
                "TXT002",
                lineNumber,
                $"第 {lineNumber} 行：无法识别的时间值“{value}”。"));
            return;
        }

        var time = (CueTime?)parsedTime;
        if (startTime.HasValue)
        {
            issues.Add(new SongTextIssue(
                SongTextIssueSeverity.Warning,
                "TXT004",
                lineNumber,
                $"第 {lineNumber} 行：重复的时间值“{value}”已被忽略。"));
            return;
        }

        startTime = time;
        entryStartLine ??= lineNumber;
    }

    private static bool TrySplitLabel(string text, out string label, out string value)
    {
        label = string.Empty;
        value = string.Empty;
        var separatorIndex = text.IndexOfAny(new[] { ':', '：' });
        if (separatorIndex < 0) return false;

        label = text.Substring(0, separatorIndex).Trim();
        value = text.Substring(separatorIndex + 1).Trim();
        return label.Length > 0 && IsKnownLabel(label);
    }

    private static bool IsKnownLabel(string candidate) =>
        TitleLabels.Contains(candidate)
        || PerformerLabels.Contains(candidate)
        || TimeLabels.Contains(candidate)
        || CueIndexLabels.Contains(candidate);

    /// <summary>
    /// Accepts CUE-style space-separated labels such as "INDEX 00:00:30";
    /// only the unambiguous INDEX/CUE keywords are recognized this way.
    /// </summary>
    private static bool TrySplitSpaceLabel(string text, out string label, out string value)
    {
        label = string.Empty;
        value = string.Empty;
        var spaceIndex = text.IndexOf(' ');
        if (spaceIndex <= 0) return false;

        var candidate = text.Substring(0, spaceIndex).Trim();
        if (!CueIndexLabels.Contains(candidate)) return false;

        label = candidate;
        value = text.Substring(spaceIndex + 1).Trim();
        return true;
    }

    private static bool TrySplitPerformerTitle(string text, out string performer, out string title)
    {
        performer = string.Empty;
        title = string.Empty;
        foreach (var separator in new[] { " - ", "—", "－" })
        {
            var index = text.IndexOf(separator, StringComparison.Ordinal);
            if (index <= 0) continue;

            var candidatePerformer = text.Substring(0, index).Trim();
            var candidateTitle = text.Substring(index + separator.Length).Trim();
            if (candidatePerformer.Length == 0 || candidateTitle.Length == 0) continue;

            performer = candidatePerformer;
            title = candidateTitle;
            return true;
        }

        return false;
    }

    private static string StripTrackNumberPrefix(string text, out bool hadPrefix)
    {
        hadPrefix = false;
        if (text.Length <= 3 && IsDigits(text, 0, text.Length)) return string.Empty;

        if (text[0] == '[')
        {
            var close = text.IndexOf(']');
            if (close > 1 && IsDigits(text, 1, close - 1))
            {
                hadPrefix = true;
                return text.Substring(close + 1).Trim();
            }
        }

        var digits = 0;
        while (digits < text.Length && char.IsDigit(text[digits])) digits++;
        if (digits > 0
            && digits <= 3
            && digits < text.Length
            && IsNumberPunctuation(text[digits]))
        {
            hadPrefix = true;
            return text.Substring(digits + 1).Trim();
        }

        return text;
    }

    private static bool IsNumberPunctuation(char character) =>
        character is '.' or '、' or '．' or ')' or '）' or '-';

    private static bool IsDigits(string text, int start, int length)
    {
        if (length <= 0) return false;
        for (var index = start; index < start + length; index++)
        {
            if (index >= text.Length || !char.IsDigit(text[index])) return false;
        }

        return true;
    }
}
