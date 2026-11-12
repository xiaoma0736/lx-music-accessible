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
}
