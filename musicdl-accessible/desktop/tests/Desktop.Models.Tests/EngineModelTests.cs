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
    public void Search_request_serializes_and_deserializes_snake_case_sources()
    {
        var request = new SearchRequest
        {
            Keyword = "hello",
            LimitPerSource = 5,
            Sources = new[] { "MiguMusicClient", "NeteaseMusicClient" }
        };

        string json = JsonConvert.SerializeObject(request);
        SearchRequest deserialized = JsonConvert.DeserializeObject<SearchRequest>(
            "{\"keyword\":\"hello\",\"limit_per_source\":5,\"sources\":[\"MiguMusicClient\",\"NeteaseMusicClient\"]}");

        Assert.Contains("\"sources\":[\"MiguMusicClient\",\"NeteaseMusicClient\"]", json);
        Assert.Equal(new[] { "MiguMusicClient", "NeteaseMusicClient" }, deserialized.Sources);
    }

    [Fact]
    public void Search_request_omits_null_sources_for_backward_compatibility()
    {
        string json = JsonConvert.SerializeObject(
            new SearchRequest { Keyword = "hello", LimitPerSource = 5 });

        Assert.DoesNotContain("\"sources\"", json);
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
