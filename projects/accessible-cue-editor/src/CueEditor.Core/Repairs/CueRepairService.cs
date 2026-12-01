using System;
using System.Collections.Generic;
using System.Linq;

namespace CueEditor.Core.Repairs;

public static class CueRepairService
{
    public static CueRepairAnalysis Analyze(CueDocument document)
    {
        RequireDocument(document);
        var tracks = CueDocumentEditor.GetTracks(document).ToArray();
        var proposals = new List<CueRepairProposal>();
        if (tracks.Length <= 99)
        {
            for (var index = 0; index < tracks.Length; index++)
            {
                var proposal = AnalyzeTrack(tracks, index, index + 1);
                if (proposal != null) proposals.Add(proposal);
            }
        }

        return new CueRepairAnalysis(
            proposals,
            GetUnrepairableIssues(document, proposals));
    }

    public static void Apply(CueDocument document, IReadOnlyList<CueRepairProposal> proposals)
    {
        RequireDocument(document);
        if (proposals == null) throw new ArgumentNullException(nameof(proposals));
        if (proposals.Count == 0) return;

        var tracks = CueDocumentEditor.GetTracks(document);

        // 先整体校验，避免列表中后面的过期建议造成部分应用。
        foreach (var proposal in proposals)
        {
            ValidateProposal(tracks, proposal);
        }

        foreach (var proposal in proposals)
        {
            ApplyProposal(tracks, proposal);
        }
    }

    private static CueRepairProposal? AnalyzeTrack(
        IReadOnlyList<CueTrackNode> tracks,
        int trackIndex,
        int targetNumber)
    {
        var track = tracks[trackIndex];
        var arguments = track.Command.Arguments;
        var parsedNumber = track.TrackNumber;
        var targetNumberText = targetNumber.ToString("00", System.Globalization.CultureInfo.InvariantCulture);
        var trackType = arguments.Count > 1 && !string.IsNullOrWhiteSpace(arguments[1])
            ? arguments[1].Trim()
            : GetDefaultTrackType(tracks, trackIndex);
        var hasInvalidNumber = parsedNumber != targetNumber;
        var hasMalformedFormat = arguments.Count != 2
            || !string.Equals(arguments[0], targetNumberText, StringComparison.Ordinal)
            || !string.Equals(arguments[1], trackType, StringComparison.Ordinal);
        if (!hasMalformedFormat && !hasInvalidNumber)
        {
            return null;
        }

        var repairedArguments = new[]
        {
            targetNumberText,
            trackType
        };
        var indentation = GetLeadingWhitespace(track.Command.RawText);
        var reasons = new List<string>();
        if (hasInvalidNumber)
        {
            reasons.Add("曲目编号不连续、重复或无效。");
        }

        if (hasMalformedFormat)
        {
            reasons.Add("TRACK 行必须只包含曲目编号和曲目类型。");
        }

        return new CueRepairProposal(
            track.Command.LineNumber,
            hasMalformedFormat ? "TRACK 行格式" : "曲目编号",
            string.Join(string.Empty, reasons),
            track.Command.RawText,
            indentation + CueText.FormatCommand("TRACK", repairedArguments),
            targetNumber,
            trackIndex);
    }

    private static string GetDefaultTrackType(IReadOnlyList<CueTrackNode> tracks, int trackIndex)
    {
        for (var index = trackIndex - 1; index >= 0; index--)
        {
            var previousType = tracks[index].TrackType;
            if (!string.IsNullOrWhiteSpace(previousType)) return previousType.Trim();
        }

        return "AUDIO";
    }

    private static void ValidateProposal(
        IReadOnlyList<CueTrackNode> tracks,
        CueRepairProposal? proposal)
    {
        if (proposal == null) throw new ArgumentNullException(nameof(proposal));
        if (proposal.TrackIndex < 0 || proposal.TrackIndex >= tracks.Count)
        {
            throw new InvalidOperationException("修复建议已过期：找不到目标曲目。");
        }

        var track = tracks[proposal.TrackIndex];
        if (track.Command.LineNumber != proposal.LineNumber
            || !string.Equals(track.Command.RawText, proposal.OriginalText, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"修复建议已过期：第 {proposal.LineNumber} 行内容已变化。");
        }
    }

    private static void ApplyProposal(
        IReadOnlyList<CueTrackNode> tracks,
        CueRepairProposal proposal)
    {
        ValidateProposal(tracks, proposal);
        var track = tracks[proposal.TrackIndex];
        var arguments = CueText.SplitArguments(proposal.RepairedText);
        if (arguments.Count != 3
            || !string.Equals(arguments[0], "TRACK", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("修复建议格式无效。");
        }

        track.Command.Arguments = new[] { arguments[1], arguments[2] };
        track.RawText = track.Command.RawText;
    }

    private static IReadOnlyList<CueIssue> GetUnrepairableIssues(
        CueDocument document,
        IReadOnlyList<CueRepairProposal> proposals)
    {
        var repairedLines = proposals.Select(proposal => proposal.LineNumber).ToHashSet();
        return document.Issues
            .Concat(CueValidator.Validate(document, document.SourcePath))
            .Where(issue => !repairedLines.Contains(issue.LineNumber))
            .Where(issue => issue.Code is not ("CUE002" or "VAL004" or "VAL005" or "VAL010"))
            .Distinct()
            .ToArray();
    }

    private static string GetLeadingWhitespace(string value)
    {
        var count = 0;
        while (count < value.Length && char.IsWhiteSpace(value[count])) count++;
        return count == 0 ? string.Empty : value.Substring(0, count);
    }

    private static void RequireDocument(CueDocument document)
    {
        if (document == null) throw new ArgumentNullException(nameof(document));
    }
}
