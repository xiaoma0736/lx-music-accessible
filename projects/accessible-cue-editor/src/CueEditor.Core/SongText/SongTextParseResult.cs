using System;
using System.Collections.Generic;
using System.Linq;

namespace CueEditor.Core.SongText;

/// <summary>
/// The outcome of parsing a song description document: the entries in source
/// order, the diagnostics collected while parsing, and optional album
/// metadata found in the source (for example LRC ti/ar tags).
/// </summary>
public sealed class SongTextParseResult
{
    public IReadOnlyList<SongTextEntry> Entries { get; }
    public IReadOnlyList<SongTextIssue> Issues { get; }
    public string AlbumTitle { get; }
    public string AlbumPerformer { get; }
    public bool HasErrors => Issues.Any(issue => issue.Severity == SongTextIssueSeverity.Error);

    public SongTextParseResult(
        IReadOnlyList<SongTextEntry> entries,
        IReadOnlyList<SongTextIssue> issues,
        string albumTitle = "",
        string albumPerformer = "")
    {
        Entries = entries ?? throw new ArgumentNullException(nameof(entries));
        Issues = issues ?? throw new ArgumentNullException(nameof(issues));
        AlbumTitle = albumTitle ?? throw new ArgumentNullException(nameof(albumTitle));
        AlbumPerformer = albumPerformer ?? throw new ArgumentNullException(nameof(albumPerformer));
    }
}
