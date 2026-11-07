using System.Collections.Generic;
using System;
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

    [Fact]
    public void Search_job_created_serializes_and_deserializes_snake_case_payload()
    {
        var created = new SearchJobCreated
        {
            SearchJobId = "job/1?x= y",
            State = "running"
        };

        string json = JsonConvert.SerializeObject(created);
        SearchJobCreated deserialized = JsonConvert.DeserializeObject<SearchJobCreated>(
            "{\"search_job_id\":\"job/1?x= y\",\"state\":\"running\"}");

        Assert.Equal("{\"search_job_id\":\"job/1?x= y\",\"state\":\"running\"}", json);
        Assert.Equal("job/1?x= y", deserialized.SearchJobId);
        Assert.Equal("running", deserialized.State);
    }

    [Fact]
    public void Search_job_source_status_serializes_with_null_error_message_by_default()
    {
        string json = JsonConvert.SerializeObject(new SearchJobSourceStatus());

        Assert.Equal(
            "{\"source\":\"\",\"status\":\"\",\"result_count\":0,\"cancel_requested\":false,\"display_name\":\"\",\"error_message\":null}",
            json);
    }

    [Fact]
    public void Search_job_source_status_serializes_and_deserializes_cancellation_and_display_name()
    {
        var status = new SearchJobSourceStatus
        {
            Source = "MiguMusicClient",
            Status = "searching",
            ResultCount = 2,
            CancelRequested = true,
            DisplayName = "咪咕音乐",
            ErrorMessage = null
        };

        string json = JsonConvert.SerializeObject(status);
        SearchJobSourceStatus deserialized = JsonConvert.DeserializeObject<SearchJobSourceStatus>(
            "{\"source\":\"MiguMusicClient\",\"status\":\"searching\",\"result_count\":2,\"cancel_requested\":true,\"display_name\":\"咪咕音乐\",\"error_message\":null}");

        Assert.Equal(
            "{\"source\":\"MiguMusicClient\",\"status\":\"searching\",\"result_count\":2,\"cancel_requested\":true,\"display_name\":\"咪咕音乐\",\"error_message\":null}",
            json);
        Assert.True(deserialized.CancelRequested);
        Assert.Equal("咪咕音乐", deserialized.DisplayName);
    }

    [Theory]
    [InlineData("{\"source\":\"MiguMusicClient\",\"status\":\"queued\",\"result_count\":0}", null)]
    [InlineData("{\"source\":\"MiguMusicClient\",\"status\":\"searching\",\"result_count\":0,\"error_message\":null}", null)]
    [InlineData("{\"source\":\"MiguMusicClient\",\"status\":\"failed\",\"result_count\":0,\"error_message\":\"source failed\"}", "source failed")]
    public void Search_job_source_status_error_message_follows_json_null_semantics(
        string json,
        string expectedErrorMessage)
    {
        SearchJobSourceStatus status = JsonConvert.DeserializeObject<SearchJobSourceStatus>(json);

        Assert.Equal("MiguMusicClient", status.Source);
        Assert.Equal(expectedErrorMessage, status.ErrorMessage);
    }

    [Fact]
    public void Search_job_status_serializes_with_stable_defaults()
    {
        string json = JsonConvert.SerializeObject(new SearchJobStatus());

        Assert.Equal(
            "{\"search_job_id\":\"\",\"keyword\":\"\",\"state\":\"\",\"cancel_requested\":false,\"sources\":[],\"results\":{},\"failures\":[],\"completed_source_count\":0,\"total_source_count\":0,\"result_count\":0}",
            json);
    }

    [Fact]
    public void Search_job_status_deserializes_grouped_results_failures_and_counts()
    {
        const string json = "{\"search_job_id\":\"job 1\",\"keyword\":\"hello\",\"state\":\"completed\",\"cancel_requested\":true,\"sources\":[{\"source\":\"MiguMusicClient\",\"status\":\"completed\",\"result_count\":2,\"cancel_requested\":true,\"display_name\":\"咪咕音乐\",\"error_message\":null}],\"results\":{\"MiguMusicClient\":[{\"song_id\":\"song-1\",\"source\":\"MiguMusicClient\",\"title\":\"Song One\"}]},\"failures\":[{\"source\":\"QQMusicClient\",\"code\":\"source_search_failed\",\"message\":\"blocked\"}],\"completed_source_count\":1,\"total_source_count\":2,\"result_count\":1}";
        SearchJobStatus status = JsonConvert.DeserializeObject<SearchJobStatus>(json);

        Assert.Equal("job 1", status.SearchJobId);
        Assert.Equal("hello", status.Keyword);
        Assert.Equal("completed", status.State);
        Assert.True(status.CancelRequested);
        Assert.Equal(StringComparer.Ordinal, status.Results.Comparer);
        KeyValuePair<string, Song[]> groupedResults = Assert.Single(status.Results);
        Assert.Equal("MiguMusicClient", groupedResults.Key);
        Song result = Assert.Single(groupedResults.Value);
        Assert.Equal("song-1", result.SongId);
        Assert.Equal("MiguMusicClient", result.Source);
        Assert.Equal("Song One", result.Title);
        SearchJobSourceStatus source = Assert.Single(status.Sources);
        Assert.Equal("MiguMusicClient", source.Source);
        Assert.Equal("completed", source.Status);
        Assert.Equal(2, source.ResultCount);
        Assert.True(source.CancelRequested);
        Assert.Equal("咪咕音乐", source.DisplayName);
        Assert.Null(source.ErrorMessage);
        SourceFailure failure = Assert.Single(status.Failures);
        Assert.Equal("QQMusicClient", failure.Source);
        Assert.Equal("source_search_failed", failure.Code);
        Assert.Equal("blocked", failure.Message);
        Assert.Equal(1, status.CompletedSourceCount);
        Assert.Equal(2, status.TotalSourceCount);
        Assert.Equal(1, status.ResultCount);
    }

    [Fact]
    public void Search_job_status_keeps_collections_non_null_for_explicit_json_nulls()
    {
        const string json = "{\"sources\":null,\"results\":null,\"failures\":null}";
        SearchJobStatus status = JsonConvert.DeserializeObject<SearchJobStatus>(json);

        Assert.NotNull(status.Sources);
        Assert.Empty(status.Sources);
        Assert.NotNull(status.Results);
        Assert.Empty(status.Results);
        Assert.NotNull(status.Failures);
        Assert.Empty(status.Failures);
    }
}


public static class DownloadDirectoryTestPaths
{
    public const string LegacyDefaultRelativeToUserProfile = "Music\\MusicDLAccessible";
    public const string LocalDefaultRelativeToLocalAppData = "MusicDLAccessible\\Downloads";
}
