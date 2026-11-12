using System.Linq;
using CueEditor.Core;
using Xunit;

namespace CueEditor.Core.Tests;

public sealed class CueTextTests
{
    [Fact]
    public void SplitArguments_reads_quoted_text_with_spaces()
    {
        var values = CueText.SplitArguments(@"TITLE ""My Best Song""");

        Assert.Equal(2, values.Count);
        Assert.Equal("TITLE", values[0]);
        Assert.Equal("My Best Song", values[1]);
    }

    [Fact]
    public void SplitArguments_reads_unquoted_words()
    {
        Assert.Equal(new[] { "FILE", "music.flac", "WAVE" }, CueText.SplitArguments("FILE music.flac WAVE"));
    }

    [Fact]
    public void FormatArgument_quotes_values_containing_spaces()
    {
        Assert.Equal("", CueText.FormatArgument(null));
        Assert.Equal(@"""""", CueText.FormatArgument(""));
        Assert.Equal("title", CueText.FormatArgument("title"));
        Assert.Equal(@"""my title""", CueText.FormatArgument("my title"));
    }

    [Fact]
    public void SplitArguments_preserves_empty_quoted_argument()
    {
        Assert.Equal(new[] { "TITLE", "" }, CueText.SplitArguments(@"TITLE """""));
    }

    [Fact]
    public void SplitArguments_does_not_split_spaces_inside_quotes()
    {
        var values = CueText.SplitArguments(@"FILE ""D:\Music Files\first disk.flac"" WAVE");

        Assert.Equal(
            new[] { "FILE", @"D:\Music Files\first disk.flac", "WAVE" },
            values.ToArray());
    }
}
