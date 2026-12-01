using System.Collections.Generic;

namespace CueEditor.Core.Repairs;

public sealed record CueRepairProposal(
    int LineNumber,
    string Category,
    string Reason,
    string OriginalText,
    string RepairedText,
    int TargetNumber,
    int TrackIndex);

public sealed record CueRepairAnalysis(
    IReadOnlyList<CueRepairProposal> Proposals,
    IReadOnlyList<CueIssue> UnrepairableIssues);
