using System;
using System.Linq;
using CueEditor.Core;
using CueEditor.Core.Audio;
using Xunit;

namespace CueEditor.Core.Tests.Audio;

public sealed class CueAudioValidatorTests
{
    [Fact]
    public void Validate_returns_no_issues_when_all_indexes_within_duration()
    {
        var document = Parse("FILE \"a.wav\" WAVE\r\nTRACK 01 AUDIO\r\nINDEX 01 00:01:00\r\n");
        var audio = NewAudio(TimeSpan.FromSeconds(120));

        var issues = CueAudioValidator.Validate(document, audio);

        Assert.Empty(issues);
    }

    [Fact]
    public void Validate_boundary_equality_is_not_an_error()
    {
        // 60 seconds == 60 * 75 = 4500 frames. INDEX at exactly 00:01:00 equals duration.
        var document = Parse("FILE \"a.wav\" WAVE\r\nTRACK 01 AUDIO\r\nINDEX 01 00:01:00\r\n");
        var audio = NewAudio(TimeSpan.FromSeconds(60));

        var issues = CueAudioValidator.Validate(document, audio);

        Assert.Empty(issues);
    }

    [Fact]
    public void Validate_index_01_over_duration_is_audio002_error()
    {
        var document = Parse("FILE \"a.wav\" WAVE\r\nTRACK 01 AUDIO\r\nINDEX 01 00:02:00\r\n");
        var audio = NewAudio(TimeSpan.FromSeconds(60));

        var issues = CueAudioValidator.Validate(document, audio).ToList();

        var issue = Assert.Single(issues);
        Assert.Equal("AUDIO002", issue.Code);
        Assert.Equal(CueIssueSeverity.Error, issue.Severity);
        Assert.Contains("曲目 1", issue.Message, StringComparison.Ordinal);
        Assert.Contains("INDEX 01", issue.Message, StringComparison.Ordinal);
        Assert.Contains("00:02:00", issue.Message, StringComparison.Ordinal);
        Assert.Contains("60 秒", issue.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Validate_index_00_over_duration_is_audio002_error()
    {
        var document = Parse("FILE \"a.wav\" WAVE\r\nTRACK 01 AUDIO\r\nINDEX 00 00:02:00\r\nINDEX 01 00:02:02\r\n");
        var audio = NewAudio(TimeSpan.FromSeconds(60));

        var issues = CueAudioValidator.Validate(document, audio).ToList();

        Assert.Equal(2, issues.Count);
        Assert.All(issues, issue => Assert.Equal("AUDIO002", issue.Code));
        Assert.Contains(issues, issue => issue.Message.IndexOf("INDEX 00", StringComparison.Ordinal) >= 0);
        Assert.Contains(issues, issue => issue.Message.IndexOf("INDEX 01", StringComparison.Ordinal) >= 0);
    }

    [Fact]
    public void Validate_reports_each_over_duration_index_across_tracks()
    {
        var document = Parse(
            "FILE \"a.wav\" WAVE\r\n" +
            "TRACK 01 AUDIO\r\nINDEX 01 00:00:30\r\n" +
            "TRACK 02 AUDIO\r\nINDEX 01 00:03:00\r\n" +
            "TRACK 03 AUDIO\r\nINDEX 01 00:04:00\r\n");
        var audio = NewAudio(TimeSpan.FromSeconds(120));

        var issues = CueAudioValidator.Validate(document, audio).ToList();

        Assert.Equal(2, issues.Count);
        Assert.Contains(issues, issue => issue.Message.IndexOf("曲目 2", StringComparison.Ordinal) >= 0);
        Assert.Contains(issues, issue => issue.Message.IndexOf("曲目 3", StringComparison.Ordinal) >= 0);
    }

    [Fact]
    public void Validate_non_positive_duration_is_audio001_error()
    {
        var document = Parse("FILE \"a.wav\" WAVE\r\nTRACK 01 AUDIO\r\nINDEX 01 00:00:00\r\n");
        var audio = NewAudio(TimeSpan.Zero);

        var issues = CueAudioValidator.Validate(document, audio).ToList();

        var issue = Assert.Single(issues);
        Assert.Equal("AUDIO001", issue.Code);
        Assert.Equal(CueIssueSeverity.Error, issue.Severity);
        Assert.Contains("音频时长", issue.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Validate_non_positive_duration_skips_index_checks()
    {
        var document = Parse("FILE \"a.wav\" WAVE\r\nTRACK 01 AUDIO\r\nINDEX 01 99:99:99\r\n");
        var audio = NewAudio(TimeSpan.Zero);

        var issues = CueAudioValidator.Validate(document, audio).ToList();

        // Only the duration error; no AUDIO002 for the (invalid) index.
        var issue = Assert.Single(issues);
        Assert.Equal("AUDIO001", issue.Code);
    }

    [Fact]
    public void Validate_skips_invalid_index_time_without_diagnostics()
    {
        var document = Parse("FILE \"a.wav\" WAVE\r\nTRACK 01 AUDIO\r\nINDEX 01 99:99:99\r\n");
        var audio = NewAudio(TimeSpan.FromSeconds(60));

        var issues = CueAudioValidator.Validate(document, audio);

        Assert.Empty(issues);
    }

    [Fact]
    public void Validate_null_arguments_throw()
    {
        var audio = NewAudio(TimeSpan.FromSeconds(60));
        Assert.Throws<ArgumentNullException>(() => CueAudioValidator.Validate(null!, audio));
        Assert.Throws<ArgumentNullException>(() => CueAudioValidator.Validate(Parse("FILE \"a.wav\" WAVE\r\n"), null!));
    }

    private static CueDocument Parse(string text)
    {
        return CueParser.ParseText(text).Document;
    }

    private static AudioInfo NewAudio(TimeSpan duration)
    {
        return new AudioInfo(
            FilePath: @"C:\music\a.wav",
            Duration: duration,
            Title: string.Empty,
            Album: string.Empty,
            Performer: string.Empty,
            CueFileType: "WAVE",
            Source: AudioInfo.TagLibSource);
    }
}