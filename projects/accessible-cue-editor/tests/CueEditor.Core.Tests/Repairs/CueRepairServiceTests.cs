using System;
using System.Linq;
using CueEditor.Core;
using CueEditor.Core.Repairs;
using Xunit;

namespace CueEditor.Core.Tests.Repairs;

public sealed class CueRepairServiceTests
{
    private const string ThreeTrackCue = @"FILE ""album.flac"" FLAC
  TRACK 01 AUDIO
    INDEX 01 00:00:00
  TRACK 02 AUDIO
    INDEX 01 01:00:00
  TRACK 04 AUDIO
    INDEX 01 02:00:00
";

    [Fact]
    public void Analyze_canonicalizes_non_padded_track_number()
    {
        const string cue = "FILE \"album.flac\" FLAC\n"
            + "  TRACK 1 AUDIO\n"
            + "    INDEX 01 00:00:00\n";
        var parsed = CueParser.ParseText(cue);

        var analysis = CueRepairService.Analyze(parsed.Document);

        var proposal = Assert.Single(analysis.Proposals);
        Assert.Equal(1, proposal.TargetNumber);
        Assert.Contains("TRACK 01 AUDIO", proposal.RepairedText, StringComparison.Ordinal);
    }

    [Fact]
    public void Analyze_returns_no_proposals_for_valid_sequence()
    {
        var parsed = CueParser.ParseText(ValidCue);

        var analysis = CueRepairService.Analyze(parsed.Document);

        Assert.Empty(analysis.Proposals);
        Assert.Empty(parsed.Document.Issues);
    }

    [Fact]
    public void Analyze_does_not_mutate_document()
    {
        var parsed = CueParser.ParseText(ThreeTrackCue);
        var before = CueWriter.Write(parsed.Document);

        CueRepairService.Analyze(parsed.Document);

        Assert.Equal(before, CueWriter.Write(parsed.Document));
    }

    [Fact]
    public void Analyze_repairs_global_sequence_discontinuity()
    {
        var parsed = CueParser.ParseText(ThreeTrackCue);

        var analysis = CueRepairService.Analyze(parsed.Document);

        var proposal = Assert.Single(analysis.Proposals);
        Assert.Equal(6, proposal.LineNumber);
        Assert.Equal(2, proposal.TrackIndex);
        Assert.Equal(3, proposal.TargetNumber);
        Assert.Contains("TRACK 04 AUDIO", proposal.OriginalText, StringComparison.Ordinal);
        Assert.Contains("TRACK 03 AUDIO", proposal.RepairedText, StringComparison.Ordinal);
        Assert.Contains("曲目编号不连续", proposal.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Analyze_repairs_duplicate_numbers_without_changing_unique_leading_tracks()
    {
        const string cue = @"FILE ""album.flac"" FLAC
  TRACK 01 AUDIO
    INDEX 01 00:00:00
  TRACK 02 AUDIO
    INDEX 01 01:00:00
  TRACK 02 AUDIO
    INDEX 01 02:00:00
  TRACK 03 AUDIO
    INDEX 01 03:00:00
";
        var parsed = CueParser.ParseText(cue);

        var analysis = CueRepairService.Analyze(parsed.Document);

        Assert.Equal(new[] { 3, 4 }, analysis.Proposals.Select(proposal => proposal.TargetNumber).ToArray());
        Assert.Equal(new[] { 6, 8 }, analysis.Proposals.Select(proposal => proposal.LineNumber).ToArray());
    }

    [Fact]
    public void Analyze_repairs_missing_track_type_and_renumber()
    {
        const string cue = @"FILE ""album.flac"" FLAC
  TRACK 03 AUDIO
    INDEX 01 00:00:00
  TRACK 05
    INDEX 01 01:00:00
";
        var parsed = CueParser.ParseText(cue);

        var analysis = CueRepairService.Analyze(parsed.Document);

        Assert.Equal(2, analysis.Proposals.Count);
        Assert.Equal(1, analysis.Proposals[0].TargetNumber);
        Assert.Contains("TRACK 01 AUDIO", analysis.Proposals[0].RepairedText, StringComparison.Ordinal);
        Assert.Equal(2, analysis.Proposals[1].TargetNumber);
        Assert.Contains("TRACK 02 AUDIO", analysis.Proposals[1].RepairedText, StringComparison.Ordinal);
        Assert.Contains("TRACK 行必须", analysis.Proposals[1].Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Apply_updates_only_proposed_track_lines_and_writer_output()
    {
        var parsed = CueParser.ParseText(ThreeTrackCue);
        var analysis = CueRepairService.Analyze(parsed.Document);

        CueRepairService.Apply(parsed.Document, analysis.Proposals);

        var tracks = CueDocumentEditor.GetTracks(parsed.Document);
        Assert.Equal(new[] { 1, 2, 3 }, tracks.Select(track => track.TrackNumber).ToArray());
        Assert.Contains("  TRACK 03 AUDIO", CueWriter.Write(parsed.Document), StringComparison.Ordinal);
        Assert.DoesNotContain("TRACK 04 AUDIO", CueWriter.Write(parsed.Document), StringComparison.Ordinal);
    }

    [Fact]
    public void Apply_with_empty_proposals_is_noop()
    {
        var parsed = CueParser.ParseText(ValidCue);
        var before = CueWriter.Write(parsed.Document);

        CueRepairService.Apply(parsed.Document, Array.Empty<CueRepairProposal>());

        Assert.Equal(before, CueWriter.Write(parsed.Document));
    }

    [Fact]
    public void Apply_rejects_all_proposals_before_mutating_when_any_is_stale()
    {
        var parsed = CueParser.ParseText(ThreeTrackCue);
        var before = CueWriter.Write(parsed.Document);
        var analysis = CueRepairService.Analyze(parsed.Document);
        var stale = new CueRepairProposal(
            2,
            "曲目编号",
            "测试",
            "过期内容",
            "TRACK 01 AUDIO",
            1,
            0);

        Assert.Throws<InvalidOperationException>(
            () => CueRepairService.Apply(parsed.Document, analysis.Proposals.Concat(new[] { stale }).ToArray()));

        Assert.Equal(before, CueWriter.Write(parsed.Document));
    }

    [Fact]
    public void Apply_rejects_stale_proposal()
    {
        var parsed = CueParser.ParseText(ValidCue);
        var proposal = new CueRepairProposal(
            2,
            "曲目编号",
            "测试",
            "TRACK 99 AUDIO",
            "TRACK 01 AUDIO",
            1,
            0);

        Assert.Throws<InvalidOperationException>(
            () => CueRepairService.Apply(parsed.Document, new[] { proposal }));
    }

    private const string ValidCue = @"FILE ""album.flac"" FLAC
  TRACK 01 AUDIO
    INDEX 01 00:00:00
  TRACK 02 AUDIO
    INDEX 01 01:00:00
";
}
