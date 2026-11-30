using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace CueEditor.Core.SongText;

/// <summary>
/// Parses CSV or TSV song lists. When the first row contains at least two
/// recognized header keywords (Chinese or English), it is treated as a header
/// row and columns are mapped by name; otherwise the default order is
/// title, performer, start time. Quoted fields follow RFC 4180 (doubled
/// quotes are escapes, delimiters and line breaks may appear inside quotes).
/// </summary>
public sealed class DelimitedSongListParser : ISongTextParser
{
    private sealed record Row(int StartLine, IReadOnlyList<string> Fields);

    private sealed class ColumnMap
    {
        public int? Title { get; set; }
        public int? Performer { get; set; }
        public int? Time { get; set; }
        public int? CueIndex { get; set; }
    }

    private enum ColumnKind
    {
        None,
        Title,
        Performer,
        Time,
        CueIndex
    }

    private static readonly HashSet<string> TitleHeaders =
        new(StringComparer.OrdinalIgnoreCase) { "标题", "歌名", "歌曲", "曲目", "title", "song", "track" };

    private static readonly HashSet<string> PerformerHeaders =
        new(StringComparer.OrdinalIgnoreCase) { "表演者", "歌手", "演唱", "艺人", "artist", "performer", "singer" };

    private static readonly HashSet<string> TimeHeaders =
        new(StringComparer.OrdinalIgnoreCase) { "开始", "时间", "时长", "start", "time", "duration" };

    private static readonly HashSet<string> CueIndexHeaders =
        new(StringComparer.OrdinalIgnoreCase) { "index", "cue", "index01", "索引" };

    private readonly char delimiter;

    public DelimitedSongListParser(char delimiter)
    {
        this.delimiter = delimiter;
    }

    public static DelimitedSongListParser Csv { get; } = new(',');

    public static DelimitedSongListParser Tsv { get; } = new('\t');

    public SongTextParseResult Parse(string content)
    {
        if (content == null) throw new ArgumentNullException(nameof(content));

        var entries = new List<SongTextEntry>();
        var issues = new List<SongTextIssue>();
        var rows = ParseRows(content);
        if (rows.Count == 0)
        {
            return new SongTextParseResult(entries, issues);
        }

        var headerColumns = TryMapHeader(rows[0].Fields);
        IReadOnlyList<Row> dataRows;
        int titleColumn;
        int? performerColumn;
        int? timeColumn;
        int? cueIndexColumn;

        if (headerColumns != null && headerColumns.Title.HasValue)
        {
            dataRows = rows.Skip(1).ToList();
            titleColumn = headerColumns.Title.Value;
            performerColumn = headerColumns.Performer;
            timeColumn = headerColumns.Time;
            cueIndexColumn = headerColumns.CueIndex;
        }
        else
        {
            if (headerColumns != null)
            {
                issues.Add(new SongTextIssue(
                    SongTextIssueSeverity.Warning,
                    "DEL004",
                    rows[0].StartLine,
                    $"第 {rows[0].StartLine} 行：表头缺少标题列，已按无表头格式处理全部行。"));
            }

            dataRows = rows;
            titleColumn = 0;
            performerColumn = rows[0].Fields.Count > 1 ? 1 : null;
            timeColumn = rows[0].Fields.Count > 2 ? 2 : null;
            cueIndexColumn = null;
        }

        foreach (var row in dataRows)
        {
            ParseDataRow(
                row,
                titleColumn,
                performerColumn,
                timeColumn,
                cueIndexColumn,
                entries,
                issues);
        }

        return new SongTextParseResult(entries, issues);
    }

    private List<Row> ParseRows(string content)
    {
        var rows = new List<Row>();
        var fields = new List<string>();
        var field = new StringBuilder();
        var rowStartLine = 1;
        var line = 1;
        var inQuotes = false;

        for (var index = 0; index < content.Length; index++)
        {
            var character = content[index];
            if (inQuotes)
            {
                if (character == '"')
                {
                    if (index + 1 < content.Length && content[index + 1] == '"')
                    {
                        field.Append('"');
                        index++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    field.Append(character);
                }

                continue;
            }

            if (character == '"')
            {
                inQuotes = true;
            }
            else if (character == delimiter)
            {
                fields.Add(field.ToString().Trim());
                field.Clear();
            }
            else if (character == '\n' || character == '\r')
            {
                if (character == '\r'
                    && index + 1 < content.Length
                    && content[index + 1] == '\n')
                {
                    index++;
                }

                CommitRow(rows, fields, field, rowStartLine, line);
                rowStartLine = line + 1;
                line++;
            }
            else
            {
                field.Append(character);
            }
        }

        CommitRow(rows, fields, field, rowStartLine, line);
        return rows;
    }

    private static void CommitRow(
        List<Row> rows,
        List<string> fields,
        StringBuilder field,
        int rowStartLine,
        int currentLine)
    {
        if (field.Length > 0 || fields.Count > 0)
        {
            fields.Add(field.ToString().Trim());
            field.Clear();
            if (fields.Any(candidate => candidate.Length > 0))
            {
                rows.Add(new Row(rowStartLine, fields.ToList()));
            }
        }

        fields.Clear();
    }

    private static ColumnMap? TryMapHeader(IReadOnlyList<string> fields)
    {
        var map = new ColumnMap();
        var kinds = new HashSet<ColumnKind>();
        for (var index = 0; index < fields.Count; index++)
        {
            var kind = ClassifyHeader(fields[index]);
            if (kind == ColumnKind.None || !kinds.Add(kind)) continue;

            switch (kind)
            {
                case ColumnKind.Title when !map.Title.HasValue:
                    map.Title = index;
                    break;
                case ColumnKind.Performer when !map.Performer.HasValue:
                    map.Performer = index;
                    break;
                case ColumnKind.Time when !map.Time.HasValue:
                    map.Time = index;
                    break;
                case ColumnKind.CueIndex when !map.CueIndex.HasValue:
                    map.CueIndex = index;
                    break;
            }
        }

        return kinds.Count >= 2 ? map : null;
    }

    private static ColumnKind ClassifyHeader(string field)
    {
        var header = field.Trim();
        if (header.Length == 0) return ColumnKind.None;
        if (TitleHeaders.Contains(header)) return ColumnKind.Title;
        if (PerformerHeaders.Contains(header)) return ColumnKind.Performer;
        if (TimeHeaders.Contains(header)) return ColumnKind.Time;
        if (CueIndexHeaders.Contains(header)) return ColumnKind.CueIndex;
        return ColumnKind.None;
    }

    private static void ParseDataRow(
        Row row,
        int titleColumn,
        int? performerColumn,
        int? timeColumn,
        int? cueIndexColumn,
        List<SongTextEntry> entries,
        List<SongTextIssue> issues)
    {
        var fields = row.Fields;
        var requiredColumns = Math.Max(
            titleColumn + 1,
            Math.Max(
                (performerColumn ?? -1) + 1,
                Math.Max((timeColumn ?? -1) + 1, (cueIndexColumn ?? -1) + 1)));
        if (fields.Count < requiredColumns)
        {
            issues.Add(new SongTextIssue(
                SongTextIssueSeverity.Error,
                "DEL001",
                row.StartLine,
                $"第 {row.StartLine} 行：列数不足（需要 {requiredColumns} 列，实际 {fields.Count} 列），该行已跳过。"));
            return;
        }

        var title = fields[titleColumn].Trim();
        if (title.Length == 0)
        {
            issues.Add(new SongTextIssue(
                SongTextIssueSeverity.Warning,
                "DEL003",
                row.StartLine,
                $"第 {row.StartLine} 行：该行缺少标题，已跳过。"));
            return;
        }

        var performer = performerColumn.HasValue ? fields[performerColumn.Value].Trim() : string.Empty;
        string? startTime = null;
        if (cueIndexColumn.HasValue)
        {
            startTime = ParseTimeColumn(
                fields[cueIndexColumn.Value],
                row.StartLine,
                flexible: false,
                issues);
        }

        if (startTime == null && timeColumn.HasValue)
        {
            startTime = ParseTimeColumn(
                fields[timeColumn.Value],
                row.StartLine,
                flexible: true,
                issues);
        }

        entries.Add(new SongTextEntry
        {
            Title = title,
            Performer = performer,
            StartTime = startTime,
            SourceLineNumber = row.StartLine
        });
    }

    private static string? ParseTimeColumn(
        string value,
        int lineNumber,
        bool flexible,
        List<SongTextIssue> issues)
    {
        var trimmed = value.Trim();
        if (trimmed.Length == 0) return null;

        var parsed = flexible
            ? SongTextTime.TryParse(trimmed, out var time)
            : SongTextTime.TryParseCue(trimmed, out time);
        if (!parsed)
        {
            issues.Add(new SongTextIssue(
                SongTextIssueSeverity.Warning,
                "DEL002",
                lineNumber,
                $"第 {lineNumber} 行：无法识别的时间值“{trimmed}”。"));
            return null;
        }

        return time.ToString();
    }
}
