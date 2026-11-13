using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CueEditor.Core.Audio;

/// <summary>
/// Validates CUE INDEX times against the parsed audio duration. Durations and
/// INDEX times are compared in CDDA frames (75 frames per second) so that
/// sub-second precision matches the CUE sheet format.
/// </summary>
public static class CueAudioValidator
{
    public const string DurationErrorCode = "AUDIO001";
    public const string IndexOverDurationCode = "AUDIO002";

    public static IEnumerable<CueIssue> Validate(CueDocument document, AudioInfo audio)
    {
        if (document is null)
        {
            throw new ArgumentNullException(nameof(document));
        }

        if (audio is null)
        {
            throw new ArgumentNullException(nameof(audio));
        }

        var issues = new List<CueIssue>();

        if (audio.Duration <= TimeSpan.Zero)
        {
            issues.Add(new CueIssue(
                0,
                DurationErrorCode,
                CueIssueSeverity.Error,
                BuildDurationMessage(audio)));
            return issues;
        }

        var audioTotalFrames = ToFrames(audio.Duration);

        foreach (var track in document.Files.SelectMany(file => file.Tracks))
        {
            foreach (var index in track.Entries.OfType<CueIndexNode>())
            {
                if (!index.HasValidTime)
                {
                    continue;
                }

                var indexFrames = index.Time.TotalFrames;
                if (indexFrames > audioTotalFrames)
                {
                    issues.Add(new CueIssue(
                        index.Command.LineNumber,
                        IndexOverDurationCode,
                        CueIssueSeverity.Error,
                        BuildIndexOverDurationMessage(
                            track.TrackNumber,
                            index.IndexNumber,
                            index.Time,
                            audio.Duration)));
                }
            }
        }

        return issues;
    }

    private static long ToFrames(TimeSpan duration)
    {
        return (long)Math.Round(duration.TotalSeconds * CueTime.FramesPerSecond);
    }

    private static string BuildDurationMessage(AudioInfo audio)
    {
        return "音频时长无效或为零：" + FormatDuration(audio.Duration) +
            "。请确认音频文件完整或在“文件 > 音频设置”中检查 ffprobe 配置。";
    }

    private static string BuildIndexOverDurationMessage(
        int trackNumber,
        int indexNumber,
        CueTime time,
        TimeSpan duration)
    {
        return "曲目 " + trackNumber.ToString(CultureInfo.InvariantCulture) +
            " 的 INDEX " + indexNumber.ToString("00", CultureInfo.InvariantCulture) +
            " 时间 " + time.ToString() + " 超出音频时长 " + FormatDuration(duration) + "。";
    }

    private static string FormatDuration(TimeSpan duration)
    {
        return duration.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture) + " 秒";
    }
}