using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using LXMusicAccessible.Core.MusicApi;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace LXMusicAccessible.Tests;

public class AppleMusicSearchServiceTests
{
    [Fact]
    public async Task Search_maps_itunes_song_to_apple_music_info()
    {
        var handler = new CaptureHandler(
            "{\"resultCount\":1,\"results\":[{"
            + "\"trackId\":123456,"
            + "\"trackName\":\"晴天\","
            + "\"artistName\":\"周杰伦\","
            + "\"collectionName\":\"叶惠美\","
            + "\"trackTimeMillis\":269000,"
            + "\"artworkUrl100\":\"https://is1.mzstatic.com/image/100x100bb.jpg\""
            + "}]}");
        using var http = new HttpClient(handler);
        var service = new AppleMusicSearchService(http, NullLogger.Instance);

        var result = await service.SearchAsync("晴天", 1, 20, "song", CancellationToken.None);

        var song = Assert.Single(result.Items);
        Assert.Equal("123456", song.Id);
        Assert.Equal("晴天", song.Title);
        Assert.Equal("周杰伦", song.Artist);
        Assert.Equal("叶惠美", song.Album);
        Assert.Equal("04:29", song.Duration);
        Assert.Equal("apple", song.Source);
        Assert.Contains("300x300bb", song.CoverUrl);
        Assert.Equal(1, result.TotalItems);
        Assert.False(result.HasMore);
        Assert.Contains("term=%E6%99%B4%E5%A4%A9", handler.Urls[0]);
        Assert.Contains("entity=song", handler.Urls[0]);
        Assert.Contains("limit=20", handler.Urls[0]);
        Assert.Contains("offset=0", handler.Urls[0]);
    }

    [Fact]
    public async Task Search_uses_offset_for_later_pages_and_reports_more()
    {
        var handler = new CaptureHandler(
            "{\"resultCount\":20,\"results\":["
            + "{\"trackId\":1,\"trackName\":\"A\",\"artistName\":\"B\",\"trackTimeMillis\":1000},"
            + "{\"trackId\":2,\"trackName\":\"C\",\"artistName\":\"D\",\"trackTimeMillis\":2000}"
            + "]}");
        using var http = new HttpClient(handler);
        var service = new AppleMusicSearchService(http, NullLogger.Instance);

        var result = await service.SearchAsync("test", 3, 2, "song", CancellationToken.None);

        Assert.Contains("offset=4", handler.Urls[0]);
        Assert.Equal(2, result.Items.Count);
        Assert.Equal(6, result.TotalItems);
        Assert.True(result.HasMore);
    }

    [Fact]
    public async Task Failed_response_returns_empty_page()
    {
        var handler = new CaptureHandler("{}", HttpStatusCode.InternalServerError);
        using var http = new HttpClient(handler);
        var service = new AppleMusicSearchService(http, NullLogger.Instance);

        var result = await service.SearchAsync("test", 1, 20, "song", CancellationToken.None);

        Assert.Empty(result.Items);
        Assert.False(result.HasMore);
    }

    [Fact]
    public async Task Non_song_search_type_does_not_call_itunes()
    {
        var handler = new CaptureHandler("{\"results\":[]}");
        using var http = new HttpClient(handler);
        var service = new AppleMusicSearchService(http, NullLogger.Instance);

        var result = await service.SearchAsync("test", 1, 20, "album", CancellationToken.None);

        Assert.Empty(result.Items);
        Assert.Empty(handler.Urls);
    }

    private sealed class CaptureHandler(string body, HttpStatusCode status = HttpStatusCode.OK)
        : HttpMessageHandler
    {
        public List<string> Urls { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Urls.Add(request.RequestUri!.AbsoluteUri);
            return Task.FromResult(new HttpResponseMessage(status)
            {
                Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json")
            });
        }
    }
}
