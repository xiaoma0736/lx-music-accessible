namespace System.Runtime.CompilerServices
{
    internal static class IsExternalInit
    {
    }
}

namespace CueEditor.Core
{
    public enum CueIssueSeverity
    {
        Information = 0,
        Warning = 1,
        Error = 2
    }

    public sealed record CueIssue(
        int LineNumber,
        string Code,
        CueIssueSeverity Severity,
        string Message);
}