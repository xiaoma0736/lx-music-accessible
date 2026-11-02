using Desktop.Models;
using Newtonsoft.Json;
using Xunit;

public sealed class EngineModelTests
{
    [Fact]
    public void Song_deserializes_snake_case_payload()
    {
        const string json = "{\"song_id\":\"abc\",\"source\":\"NeteaseMusicClient\",\"title\":\"Title\",\"artists\":[\"Artist\"],\"album\":\"Album\",\"ext\":\".mp3\",\"quality\":\"320kbps\",\"file_size_bytes\":123,\"duration_s\":180,\"downloadable\":true}";
        var song = JsonConvert.DeserializeObject<Song>(json);

        Assert.Equal("abc", song.SongId);
        Assert.Equal(123, song.FileSizeBytes);
        Assert.True(song.Downloadable);
    }

    [Fact]
    public void Search_response_deserializes_partial_failure()
    {
        const string json = "{\"keyword\":\"hello\",\"results\":{\"MiguMusicClient\":[]},\"failures\":[{\"source\":\"QQMusicClient\",\"code\":\"source_search_failed\",\"message\":\"blocked\"}]}";
        var response = JsonConvert.DeserializeObject<SearchResponse>(json);

        Assert.Equal("hello", response.Keyword);
        Assert.Equal("QQMusicClient", response.Failures[0].Source);
    }
}
