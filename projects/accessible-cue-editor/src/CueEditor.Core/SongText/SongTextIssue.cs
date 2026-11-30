namespace CueEditor.Core.SongText;

public enum SongTextIssueSeverity
{
    Warning = 0,
    Error = 1
}

/// <summary>A diagnostic produced while parsing a song text document.</summary>
public sealed class SongTextIssue
{
    public SongTextIssueSeverity Severity { get; }
    public string Code { get; }
    public int LineNumber { get; }
    public string Message { get; }

    public SongTextIssue(
        SongTextIssueSeverity severity,
        string code,
        int lineNumber,
        string message)
    {
        Severity = severity;
        Code = code;
        LineNumber = lineNumber;
        Message = message;
    }
}
