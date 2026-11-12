public sealed record CueTrackRow(
    int TrackNumber,
    string Title,
    string Performer,
    string StartTime,
    string AudioFilePath,
    string Status);

public sealed class CueTrackEdit
{
    public int TrackNumber { get; set; } = 1;
    public string TrackType { get; set; } = "AUDIO";
    public string Title { get; set; } = string.Empty;
    public string Performer { get; set; } = string.Empty;
    public string Songwriter { get; set; } = string.Empty;
    public string Index00 { get; set; } = string.Empty;
    public string Index01 { get; set; } = "00:00:00";
}
