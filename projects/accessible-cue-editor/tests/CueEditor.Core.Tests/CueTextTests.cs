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

    [Fact]
    public void FormatCommand_quotes_each_argument_for_round_trip()
    {
        Assert.Equal(
            "TITLE \"My Edited Song\"",
            CueText.FormatCommand("TITLE", new[] { "My Edited Song" }));
        Assert.Equal(
            "FILE \"D:\\Music Files\\\u4e13\u8f91.flac\" FLAC",
            CueText.FormatCommand(
                "FILE",
                new[] { "D:\\Music Files\\\u4e13\u8f91.flac", "FLAC" }));
    }

    [Fact]
    public void Command_arguments_accept_null_lists()
    {
        var command = new CueCommandNode(
            1,
            "TITLE",
            "TITLE",
            null!,
            true);

        Assert.Empty(command.Arguments);
        command.Arguments = null!;
        Assert.Empty(command.Arguments);
        Assert.Equal("TITLE", command.RawText);
    }
    [Fact]
    public void Quote_arguments_round_trip_with_embedded_quotes()
    {
        const string value = "He said \"Hi\"";

        Assert.Equal("\"He said \"\"Hi\"\"\"", CueText.FormatArgument(value));
        Assert.Equal(new[] { "TITLE", value }, CueText.SplitArguments("TITLE " + CueText.FormatArgument(value)));
    }
}
