namespace CueEditor.Core.SongText;

/// <summary>
/// A single song description entry parsed from a song text document. The
/// optional start time is already normalized to the CUE MM:SS:FF format.
/// </summary>
public sealed class SongTextEntry
{
    public string Title { get; init; } = string.Empty;

    public string Performer { get; init; } = string.Empty;

    public string? StartTime { get; init; }

    public int SourceLineNumber { get; init; }
}
