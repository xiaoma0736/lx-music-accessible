using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using LXMusicAccessible.Core.MusicApi;
using LXMusicAccessible.Models;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace LXMusicAccessible.Tests;

public class KunyinMediaBackendTests
{
    private static LxScriptInfo IkunScript() => new()
    {
        Id = "script_ikun",
        Name = "ikun音源[赞助][永久]",
        Author = "ikunshare",
        SourceUrl = "https://c.wwwweb.top/script/lxmusic?key=IKM-TEST",
        ApiUrl = "https://c.wwwweb.top",
        ApiKey = "IKM-TEST",
        SupportedSources = ["kg", "kw", "qq", "netease"]
    };

    private static LxScriptInfo LinglanScript() => new()
    {
        Id = "script_linglan",
        Name = "聆澜音源(赞助版)[永久]",
        Author = "时迁酱",
        SourceUrl = "https://source.shiqianjiang.cn/api/script/lx?key=CERU-TEST",
        ApiUrl = "https://source.shiqianjiang.cn/api",
        ApiKey = "CERU-TEST",
        SupportedSources = ["qq", "netease"]
    };

    [Fact]
    public void Endpoints_are_recognized_only_for_kunyin_family()
    {
        Assert.NotNull(KunyinMediaBackend.GetEndpoints(IkunScript()));
        Assert.Null(KunyinMediaBackend.GetEndpoints(LinglanScript()));
        Assert.True(KunyinMediaBackend.CanResolve(IkunScript()));
        Assert.False(KunyinMediaBackend.CanResolve(LinglanScript()));
    }

    [Theory]
    [InlineData("qq", "qq")]
    [InlineData("tx", "qq")]
    [InlineData("kg", "kugou")]
    [InlineData("netease", "wyy")]
    [InlineData("wy", "wyy")]
    [InlineData("kw", "kuwo")]
    [InlineData("apple", "apple")]
    [InlineData("am", "apple")]
    [InlineData("qishui", "qishui")]
    [InlineData("qs", "qishui")]
    [InlineData("sd", "qishui")]
    [InlineData("migu", null)]
    public void Platform_mapping_matches_app_protocol(string source, string? expected)
    {
        Assert.Equal(expected, KunyinMediaBackend.PlatformId(source));
    }

    [Fact]
    public void Quality_mapping_falls_back_to_320k()
    {
        Assert.Equal("128k", KunyinMediaBackend.QualityId("128k"));
        Assert.Equal("flac", KunyinMediaBackend.QualityId("FLAC"));
        Assert.Equal("320k", KunyinMediaBackend.QualityId("weird"));
    }

    [Fact]
    public void Music_id_uses_platform_specific_field()
    {
        var music = new MusicInfo
        {
            Id = "fallback-id",
            Songmid = "qq-songmid",
            Hash = "kugou-hash",
            Source = "qq"
        };
        Assert.Equal("qq-songmid", KunyinMediaBackend.MusicId(music, music.Id, "qq"));
        Assert.Equal("kugou-hash", KunyinMediaBackend.MusicId(music, music.Id, "kg"));
        Assert.Equal("fallback-id", KunyinMediaBackend.MusicId(music, music.Id, "netease"));
        Assert.Equal("12345", KunyinMediaBackend.MusicId(
            new MusicInfo { Id = "MUSIC_12345", Source = "kw" }, "MUSIC_12345", "kw"));
        Assert.Equal("6849381964508596226", KunyinMediaBackend.MusicId(
            new MusicInfo { Id = "6849381964508596226", Source = "qishui" },
            "6849381964508596226", "qishui"));
        Assert.Equal("apple-track-1", KunyinMediaBackend.MusicId(
            new MusicInfo { Id = "apple-track-1", Source = "apple" }, "apple-track-1", "apple"));
    }

    [Theory]
    [InlineData("qq", "qq")]
    [InlineData("kg", "kugou")]
    [InlineData("kw", "kuwo")]
    [InlineData("netease", "wyy")]
    [InlineData("apple", "apple")]
    [InlineData("qishui", "qishui")]
    public async Task GetUrl_uses_correct_platform_for_every_supported_source(string source, string platform)
    {
        var handler = new QueueHandler(
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    "{\"code\":200,\"url\":\"http://media.example.test/song.mp3\"}", Encoding.UTF8)
            });
        using var http = new HttpClient(handler);

        var url = await KunyinMediaBackend.TryResolveAsync(
            IkunScript(),
            new MusicInfo { Id = "song-1", Songmid = "song-1", Hash = "song-1", Source = source },
            "song-1", source, "128k",
            http,
            NullLogger.Instance,
            CancellationToken.None);

        Assert.Equal("http://media.example.test/song.mp3", url);
        Assert.Contains($"\"platform\":\"{platform}\"", handler.Bodies[0]);
        Assert.Contains("\"authst\":\"IKM-TEST\"", handler.Bodies[0]);
    }

    [Fact]
    public async Task Unsupported_platform_is_not_sent_to_getUrl()
    {
        var handler = new QueueHandler(
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"code\":200,\"url\":\"http://media.example.test/song.mp3\"}")
            });
        using var http = new HttpClient(handler);

        var url = await KunyinMediaBackend.TryResolveAsync(
            IkunScript(),
            new MusicInfo { Id = "song-1", Source = "migu" },
            "song-1", "migu", "128k",
            http,
            NullLogger.Instance,
            CancellationToken.None);

        Assert.Null(url);
        Assert.Empty(handler.Bodies);
    }

    [Fact]
    public async Task GetUrl_request_uses_authst_and_returns_real_audio_url()
    {
        var handler = new QueueHandler(
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    "{\"code\":200,\"url\":\"http://media.example.test/song.mp3\",\"quality\":\"128k\",\"message\":\"成功\"}",
                    Encoding.UTF8)
            });
        using var http = new HttpClient(handler);

        var url = await KunyinMediaBackend.TryResolveAsync(
            IkunScript(),
            new MusicInfo { Id = "song-1", Songmid = "song-1", Source = "qq" },
            "song-1", "qq", "128k",
            http,
            NullLogger.Instance,
            CancellationToken.None);

        Assert.Equal("http://media.example.test/song.mp3", url);
        var body = handler.Bodies[0];
        Assert.Contains("\"authst\":\"IKM-TEST\"", body);
        Assert.Contains("\"platform\":\"qq\"", body);
        Assert.Contains("\"musicId\":\"song-1\"", body);
        Assert.Contains("\"quality\":\"128k\"", body);
        Assert.Equal("https://c.wwwweb.top/app/getUrl", handler.Urls[0]);
    }

    [Fact]
    public async Task License_failure_returns_null_without_falling_back_to_notice_script()
    {
        var handler = new QueueHandler(
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"code\":401,\"message\":\"卡密无效\"}", Encoding.UTF8)
            });
        using var http = new HttpClient(handler);

        var url = await KunyinMediaBackend.TryResolveAsync(
            IkunScript(),
            new MusicInfo { Id = "song-1", Songmid = "song-1", Source = "qq" },
            "song-1", "qq", "128k",
            http,
            NullLogger.Instance,
            CancellationToken.None);

        Assert.Null(url);
        Assert.Single(handler.Bodies);
    }

    [Fact]
    public async Task Rate_limited_response_is_retried()
    {
        var handler = new QueueHandler(
            new HttpResponseMessage((HttpStatusCode)429)
            {
                Content = new StringContent("{\"code\":429,\"message\":\"请求频繁\"}", Encoding.UTF8)
            },
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    "{\"code\":200,\"url\":\"http://media.example.test/song.mp3\"}", Encoding.UTF8)
            });
        using var http = new HttpClient(handler);

        var url = await KunyinMediaBackend.TryResolveAsync(
            IkunScript(),
            new MusicInfo { Id = "song-2", Songmid = "song-2", Source = "qq" },
            "song-2", "qq", "320k",
            http,
            NullLogger.Instance,
            CancellationToken.None);

        Assert.Equal("http://media.example.test/song.mp3", url);
        Assert.Equal(2, handler.Bodies.Count);
    }

    private sealed class QueueHandler(params HttpResponseMessage[] responses) : HttpMessageHandler
    {
        public List<string> Bodies { get; } = [];
        public List<string> Urls { get; } = [];
        private int _index;

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Urls.Add(request.RequestUri!.ToString());
            Bodies.Add(request.Content is null ? "" : await request.Content.ReadAsStringAsync());
            return responses[Math.Min(_index++, responses.Length - 1)];
        }
    }
}
