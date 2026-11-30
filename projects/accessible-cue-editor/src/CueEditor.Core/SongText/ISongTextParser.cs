namespace CueEditor.Core.SongText;

/// <summary>Parses decoded song text content into entries and diagnostics.</summary>
public interface ISongTextParser
{
    SongTextParseResult Parse(string content);
}
