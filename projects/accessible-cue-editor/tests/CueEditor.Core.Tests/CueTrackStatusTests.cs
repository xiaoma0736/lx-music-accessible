using System.Linq;
using CueEditor.Core;
using Xunit;

namespace CueEditor.Core.Tests;

public sealed class CueTrackStatusTests
{
    [Fact]
    public void Status_includes_error_on_index_entry()
    {
        const string text = @"FILE ""a.flac"" FLAC
TRACK 01 AUDIO
INDEX 01 invalid
";

        var document = CueParser.ParseText(text).Document;

        Assert.Equal("1 error", CueTrackStatus.GetSummary(document, 0, document.Issues));
    }

    [Fact]
    public void Status_stops_at_track_boundary()
    {
        const string text = @"FILE ""a.flac"" FLAC
TRACK 01 AUDIO
INDEX 01 invalid
TRACK 02 AUDIO
INDEX 01 00:01:00
";

        var document = CueParser.ParseText(text).Document;

        Assert.Equal("1 error", CueTrackStatus.GetSummary(document, 0, document.Issues));
        Assert.Equal("OK", CueTrackStatus.GetSummary(document, 1, document.Issues));
    }

    [Fact]
    public void Status_stops_at_file_boundary()
    {
        const string text = @"FILE ""a.flac"" FLAC
TRACK 01 AUDIO
INDEX 01 invalid
FILE ""b.flac"" FLAC
TRACK 02 AUDIO
INDEX 01 00:01:00
";

        var document = CueParser.ParseText(text).Document;

        Assert.Equal("1 error", CueTrackStatus.GetSummary(document, 0, document.Issues));
        Assert.Equal("OK", CueTrackStatus.GetSummary(document, 1, document.Issues));
    }

    [Fact]
    public void Status_includes_owner_file_diagnostic()
    {
        const string text = @"FILE ""a.flac"" FLAC
TRACK 01 AUDIO
INDEX 01 00:00:00
";

        var document = CueParser.ParseText(text).Document;
        document.Issues.Add(new CueIssue(1, "TEST", CueIssueSeverity.Error, "File issue."));

        Assert.Equal("1 error", CueTrackStatus.GetSummary(document, 0, document.Issues));
    }

    [Fact]
    public void Status_reports_errors_before_warnings()
    {
        const string text = @"FILE ""a.flac"" FLAC
TRACK 01 AUDIO
INDEX 01 00:00:00
";

        var document = CueParser.ParseText(text).Document;
        document.Issues.Add(new CueIssue(2, "TEST", CueIssueSeverity.Warning, "Warning issue."));
        document.Issues.Add(new CueIssue(2, "TEST", CueIssueSeverity.Error, "Error issue."));

        Assert.Equal("1 error, 1 warning", CueTrackStatus.GetSummary(document, 0, document.Issues));
    }
}
