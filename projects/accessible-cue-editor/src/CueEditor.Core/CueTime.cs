using System;
using System.Globalization;

namespace CueEditor.Core;

public readonly struct CueTime : IEquatable<CueTime>, IComparable<CueTime>
{
    public const int FramesPerSecond = 75;
    public int Minutes { get; }
    public int Seconds { get; }
    public int Frames { get; }
    public long TotalFrames => ((Minutes * 60L) + Seconds) * FramesPerSecond + Frames;

    public CueTime(int minutes, int seconds, int frames)
    {
        if (minutes < 0) throw new ArgumentOutOfRangeException(nameof(minutes));
        if (seconds < 0 || seconds > 59) throw new ArgumentOutOfRangeException(nameof(seconds));
        if (frames < 0 || frames >= FramesPerSecond) throw new ArgumentOutOfRangeException(nameof(frames));

        Minutes = minutes;
        Seconds = seconds;
        Frames = frames;
    }

    public static bool TryParse(string? text, out CueTime value)
    {
        value = default;
        if (text is null || string.IsNullOrWhiteSpace(text)) return false;

        var parts = text.Split(':');
        if (parts.Length != 3) return false;

        var styles = NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite;
        if (!int.TryParse(parts[0], styles, CultureInfo.InvariantCulture, out var minutes)) return false;
        if (!int.TryParse(parts[1], styles, CultureInfo.InvariantCulture, out var seconds)) return false;
        if (!int.TryParse(parts[2], styles, CultureInfo.InvariantCulture, out var frames)) return false;

        try
        {
            value = new CueTime(minutes, seconds, frames);
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            value = default;
            return false;
        }
    }

    public int CompareTo(CueTime other) => TotalFrames.CompareTo(other.TotalFrames);
    public bool Equals(CueTime other) => TotalFrames == other.TotalFrames;
    public override bool Equals(object? obj) => obj is CueTime other && Equals(other);
    public override int GetHashCode() => TotalFrames.GetHashCode();

    public override string ToString() => string.Format(
        CultureInfo.InvariantCulture,
        "{0:00}:{1:00}:{2:00}",
        Minutes, Seconds, Frames);

    public static CueTime operator -(CueTime left, CueTime right)
    {
        var frames = left.TotalFrames - right.TotalFrames;
        if (frames < 0) throw new ArgumentOutOfRangeException(nameof(left));
        return FromTotalFrames(frames);
    }

    public static CueTime FromTotalFrames(long totalFrames)
    {
        if (totalFrames < 0) throw new ArgumentOutOfRangeException(nameof(totalFrames));

        var minutes = (int)(totalFrames / (60L * FramesPerSecond));
        var remainder = totalFrames % (60L * FramesPerSecond);
        var seconds = (int)(remainder / FramesPerSecond);
        var frames = (int)(remainder % FramesPerSecond);
        return new CueTime(minutes, seconds, frames);
    }

    public static bool operator ==(CueTime left, CueTime right) => left.Equals(right);
    public static bool operator !=(CueTime left, CueTime right) => !left.Equals(right);
    public static bool operator <(CueTime left, CueTime right) => left.CompareTo(right) < 0;
    public static bool operator <=(CueTime left, CueTime right) => left.CompareTo(right) <= 0;
    public static bool operator >(CueTime left, CueTime right) => left.CompareTo(right) > 0;
    public static bool operator >=(CueTime left, CueTime right) => left.CompareTo(right) >= 0;
}
