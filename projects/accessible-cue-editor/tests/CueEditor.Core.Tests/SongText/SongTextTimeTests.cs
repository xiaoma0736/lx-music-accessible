using CueEditor.Core;
using CueEditor.Core.SongText;
using Xunit;

namespace CueEditor.Core.Tests.SongText;

public sealed class SongTextTimeTests
{
    [Theory]
    [InlineData("03:45", "03:45:00")]
    [InlineData("0:00", "00:00:00")]
    [InlineData("123:05", "123:05:00")]
    [InlineData("01:23.49", "01:23:37")]
    [InlineData("01:23.5", "01:23:38")]
    [InlineData("01:23.50", "01:23:38")]
    [InlineData("01:23.500", "01:23:38")]
    [InlineData("00:01.00", "00:01:00")]
    [InlineData("01:59.999", "02:00:00")]
    [InlineData("01:02:03", "62:03:00")]
    [InlineData("100:00:00", "6000:00:00")]
    public void TryParse_accepts_common_song_list_formats(string text, string expected)
    {
        Assert.True(SongTextTime.TryParse(text, out var value));
        Assert.Equal(expected, value.ToString());
    }

    [Theory]
    [InlineData("12:60")]
    [InlineData("abc")]
    [InlineData("1:2:3:4")]
    [InlineData("")]
    [InlineData("12:3.4567")]
    [InlineData("12")]
    [InlineData("12:3.5a")]
    [InlineData("01:60:00")]
    [InlineData("25:59:60")]
    [InlineData(null)]
    public void TryParse_rejects_invalid_values(string? text)
    {
        Assert.False(SongTextTime.TryParse(text, out _));
    }

    [Theory]
    [InlineData("00:03:00", "00:03:00")]
    [InlineData("01:02:03", "01:02:03")]
    public void TryParseCue_interprets_third_part_as_frames(string text, string expected)
    {
        Assert.True(SongTextTime.TryParseCue(text, out var value));
        Assert.Equal(expected, value.ToString());
    }

    [Fact]
    public void TryParseCue_rejects_frame_values_at_or_above_75()
    {
        Assert.False(SongTextTime.TryParseCue("00:00:75", out _));
    }
}
