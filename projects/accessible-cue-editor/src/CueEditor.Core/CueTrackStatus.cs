using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CueEditor.Core;

public static class CueTrackStatus
{
    public static string GetSummary(
        CueDocument document,
        int trackIndex,
        IEnumerable<CueIssue> issues)
    {
        if (document == null) throw new ArgumentNullException(nameof(document));
        if (issues == null) throw new ArgumentNullException(nameof(issues));

        var tracks = document.Files.SelectMany(file => file.Tracks).ToArray();
        if (trackIndex < 0 || trackIndex >= tracks.Length)
        {
            return "OK";
        }

        var track = tracks[trackIndex];
        var owner = document.Files.FirstOrDefault(file => file.Tracks.Contains(track));
        var relevantIssues = issues
            .Where(issue => MatchesTrack(track, owner, document, issue))
            .ToArray();
        var errors = relevantIssues.Count(issue => issue.Severity == CueIssueSeverity.Error);
        var warnings = relevantIssues.Count(issue => issue.Severity == CueIssueSeverity.Warning);

        if (errors == 0 && warnings == 0)
        {
            return "OK";
        }

        var parts = new List<string>();
        if (errors > 0)
        {
            parts.Add(errors.ToString(CultureInfo.InvariantCulture) + (errors == 1 ? " error" : " errors"));
        }

        if (warnings > 0)
        {
            parts.Add(warnings.ToString(CultureInfo.InvariantCulture) + (warnings == 1 ? " warning" : " warnings"));
        }

        return string.Join(", ", parts);
    }

    private static bool MatchesTrack(
        CueTrackNode track,
        CueFileNode? owner,
        CueDocument document,
        CueIssue issue)
    {
        if (owner != null && issue.LineNumber == owner.Command.LineNumber)
        {
            return true;
        }

        var entryLines = track.Entries
            .Where(node => node.LineNumber > 0)
            .Select(node => node.LineNumber)
            .ToArray();
        if (entryLines.Length > 0)
        {
            var firstEntryLine = entryLines.Min();
            var lastEntryLine = entryLines.Max();
            if (issue.LineNumber >= firstEntryLine && issue.LineNumber <= lastEntryLine)
            {
                return true;
            }
        }

        var boundaryLine = document.Files
            .Select(file => file.Command.LineNumber)
            .Concat(document.Files.SelectMany(file => file.Tracks)
                .Select(candidate => candidate.Command.LineNumber))
            .Where(line => line > track.Command.LineNumber)
            .DefaultIfEmpty(int.MaxValue)
            .Min();

        return issue.LineNumber >= track.Command.LineNumber && issue.LineNumber < boundaryLine;
    }
}