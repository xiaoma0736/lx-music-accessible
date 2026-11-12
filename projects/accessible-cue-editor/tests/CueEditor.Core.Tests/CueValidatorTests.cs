using System.IO;
using System.Linq;
using CueEditor.Core;
using Xunit;

namespace CueEditor.Core.Tests;

public sealed class CueValidatorTests
{
    private static string TemporaryCuePath()
    {
        return Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".cue");
    }

    [Fact]
    public void Validate_reports_missing_file_and_index()
    {
        const string text = "FILE \"missing.flac\" FLAC\r\nTRACK 01 AUDIO\r\nTITLE Broken\r\n";
        var result = CueValidator.Validate(CueParser.ParseText(text).Document, TemporaryCuePath());

        Assert.Contains(result, issue => issue.Code == "VAL001");
        Assert.Contains(result, issue => issue.Code == "VAL003");
    }

    [Fact]
    public void Validate_reports_duplicate_track_numbers()
    {
        const string text = @"FILE ""a.flac"" FLAC
TRACK 01 AUDIO
INDEX 01 00:00:00
TRACK 01 AUDIO
INDEX 01 01:00:00";

        var result = CueValidator.Validate(CueParser.ParseText(text).Document, TemporaryCuePath());

        Assert.Contains(result, issue => issue.Code == "VAL005");
    }

    [Fact]
    public void Validate_reports_reverse_index_times()
    {
        const string text = @"FILE ""a.flac"" FLAC
TRACK 01 AUDIO
INDEX 00 00:02:00
INDEX 01 00:01:00";

        var result = CueValidator.Validate(CueParser.ParseText(text).Document, TemporaryCuePath());

        Assert.Contains(result, issue => issue.Code == "VAL007");
    }

    [Fact]
    public void Validate_accepts_valid_track()
    {
        var audioPath = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".flac");
        File.WriteAllText(audioPath, "not audio");

        try
        {
            var text = $"FILE \"{Path.GetFileName(audioPath)}\" FLAC\r\nTRACK 01 AUDIO\r\nTITLE Good\r\nINDEX 01 00:00:00\r\n";
            var result = CueValidator.Validate(CueParser.ParseText(text).Document, TemporaryCuePath());

            Assert.DoesNotContain(result, issue => issue.Severity == CueIssueSeverity.Error);
        }
        finally
        {
            if (File.Exists(audioPath)) File.Delete(audioPath);
        }
    }
}
