using System;
using System.Globalization;

namespace CueEditor.Core.SongText;

/// <summary>
/// Parses time values found in song description documents.
/// Two-part values ("MM:SS", "MM:SS.f", "MM:SS.ff", "MM:SS.fff") treat the
/// fraction as tenths of a second, centiseconds or milliseconds. Three-part
/// values ("HH:MM:SS") are treated as hours, minutes and seconds. CUE-native
/// frame values ("MM:SS:FF", 75 frames per second) must be parsed with
/// <see cref="TryParseCue"/> instead, because the two three-part forms are
/// ambiguous.
/// </summary>
public static class SongTextTime
{
    public static bool TryParse(string? text, out CueTime value)
    {
        value = default;
        if (string.IsNullOrWhiteSpace(text)) return false;

        var parts = text!.Trim().Split(':');
        if (parts.Length == 2)
        {
            return TryParseMinutesSeconds(parts[0], parts[1], out value);
        }

        if (parts.Length == 3)
        {
            return TryParseHoursMinutesSeconds(parts[0], parts[1], parts[2], out value);
        }

        return false;
    }

    /// <summary>Parses a CUE-native MM:SS:FF value (75 frames per second).</summary>
    public static bool TryParseCue(string? text, out CueTime value)
    {
        return CueTime.TryParse(text, out value);
    }

    internal static bool TryFractionToFrames(string fraction, out long fractionFrames)
    {
        fractionFrames = 0;
        if (fraction.Length == 0 || fraction.Length > 3) return false;
        foreach (var character in fraction)
        {
            if (character < '0' || character > '9') return false;
        }

        if (fraction.Length == 3)
        {
            var milliseconds = int.Parse(fraction, CultureInfo.InvariantCulture);
            fractionFrames = (milliseconds * CueTime.FramesPerSecond + 500) / 1000;
            return true;
        }

        var padded = fraction.Length == 1 ? fraction + "0" : fraction;
        var centiseconds = int.Parse(padded, CultureInfo.InvariantCulture);
        fractionFrames = (centiseconds * CueTime.FramesPerSecond + 50) / 100;
        return true;
    }

    private static bool TryParseMinutesSeconds(string minutesText, string secondsText, out CueTime value)
    {
        value = default;
        var styles = NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite;
        if (!int.TryParse(minutesText, styles, CultureInfo.InvariantCulture, out var minutes)
            || minutes < 0)
        {
            return false;
        }

        var secondsParts = secondsText.Split('.');
        if (secondsParts.Length > 2) return false;
        if (!int.TryParse(secondsParts[0], styles, CultureInfo.InvariantCulture, out var seconds)
            || seconds < 0
            || seconds > 59)
        {
            return false;
        }

        long fractionFrames = 0;
        if (secondsParts.Length == 2 && !SongTextTime.TryFractionToFrames(secondsParts[1], out fractionFrames))
        {
            return false;
        }

        var totalFrames = ((minutes * 60L) + seconds) * CueTime.FramesPerSecond + fractionFrames;
        value = CueTime.FromTotalFrames(totalFrames);
        return true;
    }

    private static bool TryParseHoursMinutesSeconds(
        string hoursText,
        string minutesText,
        string secondsText,
        out CueTime value)
    {
        value = default;
        var styles = NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite;
        if (!int.TryParse(hoursText, styles, CultureInfo.InvariantCulture, out var hours) || hours < 0)
        {
            return false;
        }

        if (!int.TryParse(minutesText, styles, CultureInfo.InvariantCulture, out var minutes)
            || minutes < 0
            || minutes > 59)
        {
            return false;
        }

        if (!int.TryParse(secondsText, styles, CultureInfo.InvariantCulture, out var seconds)
            || seconds < 0
            || seconds > 59)
        {
            return false;
        }

        var totalMinutes = (hours * 60L) + minutes;
        if (totalMinutes > int.MaxValue) return false;

        value = new CueTime((int)totalMinutes, seconds, 0);
        return true;
    }
}
