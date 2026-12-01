using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace CueEditor.Core.SongText;

/// <summary>
/// Parses plain-text song lists. Songs are separated by blank lines, or by
/// numbered prefixes such as "01 ", "01.", "1、", "[3]" inside the same block.
/// Each song accepts labeled fields (Chinese or English labels followed by
/// ":" or "：") and unlabeled lines: the first unlabeled line is the title and
/// the second one is the performer. Unlabeled lines that look like a time
/// value become the start time. A single-line song may use "歌手 - 歌名".
/// Album info documents ("专辑说明") are also supported: a line containing
/// only "唱片曲目：", "曲目：", "专辑曲目：", "CD1曲目：", "CD 1 曲目",
/// "Disc 2 曲目" or "Track List" splits the file into a metadata area before
/// it and a track area after it. The metadata area only provides album title
/// and album performer; every other line is ignored. In the track area,
/// vinyl-style prefixes ("A01-", "B08-") and bracketed titles ("《标题》…")
/// are recognized, and trailing text after the last track is reported as
/// ignored lines instead of being merged into entries.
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

    private static readonly Regex TrackSeparator = new(
        "^(?:(?:cd|disc|碟)[ \\t_]*[0-9]{1,3}[ \\t_．.、-]*)?(?:(?:唱片|歌曲|专辑)?曲目(?:列表)?|track[\\s_]?list)[:：]?[ \\t]*$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly HashSet<string> AlbumTitleLabels =
        new(StringComparer.OrdinalIgnoreCase) { "唱片名称", "专辑名称", "专辑", "唱片", "album" };

    private static readonly string[] PerformerSuffixes =
    {
        "歌手", "乐队", "艺人", "演唱", "表演者", "artist", "performer", "singer"
    };

    public SongTextParseResult Parse(string content)
    {
        if (content == null) throw new ArgumentNullException(nameof(content));

        var entries = new List<SongTextEntry>();
        var issues = new List<SongTextIssue>();
        var lines = SongTextLines.SplitLines(content);
        var albumTitle = string.Empty;
        var albumPerformer = string.Empty;

        var separatorIndex = FindTrackSeparator(lines);
        if (separatorIndex >= 0)
        {
            ExtractAlbumMetadata(lines, separatorIndex, ref albumTitle, ref albumPerformer);
            ParseTrackArea(lines.Skip(separatorIndex + 1), entries, issues);
        }
        else
        {
            ParseTrackArea(lines, entries, issues);
        }

        return new SongTextParseResult(entries, issues, albumTitle, albumPerformer);
    }

    private static int FindTrackSeparator(IReadOnlyList<(int Number, string Text)> lines)
    {
        for (var index = 0; index < lines.Count; index++)
        {
            if (TrackSeparator.IsMatch(lines[index].Text.Trim())) return index;
        }

        return -1;
    }

    private static void ExtractAlbumMetadata(
        IReadOnlyList<(int Number, string Text)> lines,
        int separatorIndex,
        ref string albumTitle,
        ref string albumPerformer)
    {
        for (var index = 0; index < separatorIndex; index++)
        {
            var trimmed = lines[index].Text.Trim();
            if (trimmed.Length == 0) continue;
            if (!TrySplitAnyLabel(trimmed, out var label, out var value)) continue;
            if (value.Length == 0) continue;

            if (AlbumTitleLabels.Contains(label))
            {
                if (albumTitle.Length == 0) albumTitle = value;
            }
            else if (PerformerLabels.Contains(label) || EndsWithPerformerSuffix(label))
            {
                if (albumPerformer.Length == 0) albumPerformer = value;
            }
        }
    }

    private void ParseTrackArea(
        IEnumerable<(int Number, string Text)> lines,
        List<SongTextEntry> entries,
        List<SongTextIssue> issues)
    {
        var block = new List<(int LineNumber, string Text)>();
        var hasEmittedEntry = false;
        var lastEmittedWasPrefixed = false;

        foreach (var line in lines)
        {
            if (string.IsNullOrWhiteSpace(line.Text))
            {
                FlushBlock(block, entries, issues, ref hasEmittedEntry, ref lastEmittedWasPrefixed);
                continue;
            }

            block.Add(line);
        }

        FlushBlock(block, entries, issues, ref hasEmittedEntry, ref lastEmittedWasPrefixed);
    }

    private static void FlushBlock(
        List<(int LineNumber, string Text)> block,
        List<SongTextEntry> entries,
        List<SongTextIssue> issues,
        ref bool hasEmittedEntry,
        ref bool lastEmittedWasPrefixed)
    {
        if (block.Count == 0) return;

        // 本地函数不能给 ref 参数赋值，使用副本并在退出点回写。
        var hasEmitted = hasEmittedEntry;
        var lastPrefixed = lastEmittedWasPrefixed;

        // 编号曲目输出后，后续未编号的散行块视为尾部文字（如“版权所有”等）。
        if (hasEmitted
            && lastPrefixed
            && !string.IsNullOrWhiteSpace(block[0].Text.Trim()))
        {
            var firstContent = StripTrackNumberPrefix(block[0].Text.Trim(), out var blockHadPrefix);
            if (!blockHadPrefix
                && firstContent.Length > 0
                && !SongTextTime.TryParse(firstContent, out _)
                && !TrySplitLabel(firstContent, out _, out _))
            {
                var lineRange = block.Count == 1
                    ? $"第 {block[0].LineNumber} 行"
                    : $"第 {block[0].LineNumber} 到 {block[block.Count - 1].LineNumber} 行";
                issues.Add(new SongTextIssue(
                    SongTextIssueSeverity.Warning,
                    "TXT005",
                    block[0].LineNumber,
                    $"{lineRange}：曲目列表之后的尾部文字已被忽略。"));
                block.Clear();
                hasEmittedEntry = hasEmitted;
                lastEmittedWasPrefixed = lastPrefixed;
                return;
            }
        }

        string? title = null;
        string? performer = null;
        CueTime? startTime = null;
        int? entryStartLine = null;
        var prefixMode = false;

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
                hasEmitted = true;
                lastPrefixed = prefixMode;
            }

            title = null;
            performer = null;
            startTime = null;
            entryStartLine = null;
            prefixMode = false;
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

            if (title == null && TryExtractBracketTitle(content, out var bracketTitle))
            {
                title = bracketTitle;
                entryStartLine ??= lineNumber;
                if (hadPrefix) prefixMode = true;
                continue;
            }

            var canSplitPerformer = hadPrefix || block.Count == 1;
            if (canSplitPerformer
                && title == null
                && performer == null
                && TrySplitPerformerTitle(content, out var splitPerformer, out var splitTitle))
            {
                performer = splitPerformer;
                title = TryExtractBracketTitle(splitTitle, out var innerTitle) ? innerTitle : splitTitle;
                entryStartLine ??= lineNumber;
                if (hadPrefix) prefixMode = true;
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
                if (hadPrefix) prefixMode = true;
            }
            else if (performer == null && !prefixMode)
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
        hasEmittedEntry = hasEmitted;
        lastEmittedWasPrefixed = lastPrefixed;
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

    /// <summary>Splits any "label: value" pair without checking known labels.</summary>
    private static bool TrySplitAnyLabel(string text, out string label, out string value)
    {
        label = string.Empty;
        value = string.Empty;
        var separatorIndex = text.IndexOfAny(new[] { ':', '：' });
        if (separatorIndex < 0) return false;

        label = text.Substring(0, separatorIndex).Trim();
        value = text.Substring(separatorIndex + 1).Trim();
        return label.Length > 0;
    }

    private static bool EndsWithPerformerSuffix(string label)
    {
        foreach (var suffix in PerformerSuffixes)
        {
            if (label.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) return true;
        }

        return false;
    }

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
        if (IsTrackIndexOnly(text)) return string.Empty;

        if (text[0] == '[')
        {
            var close = text.IndexOf(']');
            if (close > 1 && IsDigits(text, 1, close - 1))
            {
                hadPrefix = true;
                return TrimLeadingSeparators(text.Substring(close + 1));
            }
        }

        // 黑胶面别 + 编号前缀："A01-标题"、"B08.标题"、"A-01 标题"。
        if (IsAsciiLetter(text[0]))
        {
            var index = 1;
            if (index < text.Length && text[index] == '-') index++;
            var digits = CountDigits(text, index);
            if (digits > 0
                && digits <= 3
                && index + digits < text.Length
                && IsNumberPunctuation(text[index + digits]))
            {
                hadPrefix = true;
                return TrimLeadingSeparators(text.Substring(index + digits + 1));
            }
        }

        var digitsOnly = CountDigits(text, 0);
        if (digitsOnly > 0
            && digitsOnly <= 3
            && digitsOnly < text.Length
            && IsNumberPunctuation(text[digitsOnly]))
        {
            hadPrefix = true;
            return TrimLeadingSeparators(text.Substring(digitsOnly + 1));
        }

        return text;
    }

    private static string TrimLeadingSeparators(string text) =>
        text.TrimStart('.', '、', '．', ')', '）', '-', '－', '—', ' ', '\t').Trim();

    private static bool IsAsciiLetter(char character) =>
        (character >= 'A' && character <= 'Z') || (character >= 'a' && character <= 'z');

    private static int CountDigits(string text, int start)
    {
        var count = 0;
        while (start + count < text.Length && char.IsDigit(text[start + count])) count++;
        return count;
    }

    /// <summary>纯编号行（"01"、"A01"、"B12"）不参与标题解析。</summary>
    private static bool IsTrackIndexOnly(string text)
    {
        if (text.Length == 0) return false;
        var index = IsAsciiLetter(text[0]) ? 1 : 0;
        if (index >= text.Length || text.Length - index > 3) return false;
        for (var position = index; position < text.Length; position++)
        {
            if (!char.IsDigit(text[position])) return false;
        }

        return true;
    }

    /// <summary>
    /// 从以《开头的行提取书名号内的标题（如"A01-《敢问路在何方》（…）：说明"）。
    /// </summary>
    private static bool TryExtractBracketTitle(string content, out string title)
    {
        title = string.Empty;
        if (!content.StartsWith("《", StringComparison.Ordinal)) return false;

        var close = content.IndexOf('》');
        if (close < 0) return false;

        var inner = content.Substring(1, close - 1).Trim();
        if (inner.Length == 0 || inner.Length > 60) return false;

        title = inner;
        return true;
    }

    private static bool IsNumberPunctuation(char character) =>
        character is '.' or '、' or '．' or ')' or '）' or '-' or ' ';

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
