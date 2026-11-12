using CueEditor.Core;
using Xunit;

namespace CueEditor.Core.Tests;

public sealed class CueTimeTests
{
    [Fact]
    public void TryParse_reads_cdda_time()
    {
        var ok = CueTime.TryParse("04:12:33", out var value);

        Assert.True(ok);
        Assert.Equal(4, value.Minutes);
        Assert.Equal(12, value.Seconds);
        Assert.Equal(33, value.Frames);
    }

    [Fact]
    public void ToString_formats_two_digits()
    {
        Assert.Equal("04:02:03", new CueTime(4, 2, 3).ToString());
    }

    [Fact]
    public void TryParse_rejects_bad_frames()
    {
        Assert.False(CueTime.TryParse("04:12:75", out _));
    }

    [Theory]
    [InlineData("00:00:00", 0, 0, 0)]
    [InlineData("9:8:7", 9, 8, 7)]
    [InlineData("100:00:00", 100, 0, 0)]
    public void TryParse_accepts_valid_values(string text, int minutes, int seconds, int frames)
    {
        Assert.True(CueTime.TryParse(text, out var value));
        Assert.Equal(new CueTime(minutes, seconds, frames), value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1:2")]
    [InlineData("01:60:00")]
    [InlineData("-1:00:00")]
    public void TryParse_rejects_invalid_values(string? text)
    {
        Assert.False(CueTime.TryParse(text, out _));
    }

    [Fact]
    public void Times_compare_by_total_frames()
    {
        var earlier = new CueTime(1, 0, 0);
        var later = new CueTime(1, 1, 0);

        Assert.True(earlier < later);
        Assert.Equal(75, (later - earlier).TotalFrames);
    }
}
