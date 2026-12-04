using System.Net;
using System.Reflection;
using System.Linq;
using LXMusicAccessible.Core.MusicApi;
using LXMusicAccessible.Models;
using LXMusicAccessible.Services;
using LXMusicAccessible.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace LXMusicAccessible.Tests;

public sealed class SourceCompatibilityTests
{
    [Fact]
    public void Qishui_aliases_from_paid_scripts_are_normalized()
    {
        using var source = new ScriptMusicSource(NullLogger<ScriptMusicSource>.Instance);
        const string script = """
            /*! @name alias probe @version v1 */
            const MUSIC_QUALITY = { qs: ['128k', 'flac'], sd: ['320k'] };
            """;

        var staged = source.StageFromContent(script, "alias-probe", "fixture", true);

        Assert.NotNull(staged);
        Assert.Contains("qishui", staged!.SupportedSources);
        Assert.Contains("128k", staged.QualityMap["qishui"]);
        Assert.Contains("flac", staged.QualityMap["qishui"]);
        Assert.Contains("320k", staged.QualityMap["qishui"]);
    }

    [Fact]
    public void IKUN_style_action_map_accepts_both_lx_and_application_source_ids()
    {
        var method = typeof(LxScriptEngine).GetMethod(
            "IsActionDeclared",
            BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(method);

        var script = new LxScriptInfo { RawScript = "fixture" };

        script.ActionMap.Clear();
        script.ActionMap["qs"] = ["musicUrl"];
        Assert.True(Invoke(method!, script, "qishui"));

        script.ActionMap.Clear();
        script.ActionMap["qishui"] = ["musicUrl"];
        Assert.True(Invoke(method!, script, "qishui"));

        script.ActionMap.Clear();
        script.ActionMap["qs"] = ["lyric"];
        Assert.False(Invoke(method!, script, "qishui"));
    }

    private static bool Invoke(MethodInfo method, LxScriptInfo script, string source)
        => Assert.IsType<bool>(method.Invoke(null, [script, "musicUrl", source]));

    [Fact]
    public async Task Qishui_search_maps_track_metadata()
    {
        using var handler = new QishuiFixtureHandler(
            "/search/mixed",
            """
            {"code":0,"data":{"tracks":[{
              "id":"track-1","name":"晴天","duration":205000,
              "artists":[{"id":"1","name":"周杰伦"},{"id":"2","name":"伙伴"}],
              "album":{"id":"9","name":"叶惠美","cover_url":"https://img.test/a.jpg"}
            }]}}
            """);
        var service = CreateService(handler);

        var result = await service.SearchAsync("晴天", 1, 20, "song");

        var song = Assert.Single(result.Items);
        Assert.Equal("track-1", song.Id);
        Assert.Equal("晴天", song.Title);
        Assert.Equal("周杰伦/伙伴", song.Artist);
        Assert.Equal("叶惠美", song.Album);
        Assert.Equal("03:25", song.Duration);
        Assert.Equal("qishui", song.Source);
        Assert.Equal("https://img.test/a.jpg", song.CoverUrl);
    }

    [Fact]
    public async Task Qishui_playback_returns_direct_url()
    {
        using var handler = new QishuiFixtureHandler(
            "/audio/info",
            """
            {"code":0,"data":{"audio_url":"https://audio.test/track.m4a","has_spade_a":false}}
            """);
        var service = CreateService(handler);

        var url = await service.GetPlayUrlAsync("track-1", "128k");

        Assert.Equal("https://audio.test/track.m4a", url);
    }

    [Fact]
    public async Task Qishui_catalog_falls_back_to_public_api_without_local_runtime()
    {
        using var handler = new QishuiCatalogHandler(new Dictionary<string, string>
        {
            ["/luna/discover/mix"] = """
                {"inner_block":[{"resources":[{"entity":{"playlist":{"id":"pl1","title":"推荐一","desc":"推荐描述"}}}]}]}
                """,
            ["/luna/discover"] = """
                {"blocks":[{"inner_block":[{"type":"discover_radio","resources":[
                  {"resource_id":"7401","style":{"title":"电台一","desc":"电台描述"}}
                ]}]}]}
                """,
            ["/luna/playlist/detail"] = """
                {"playlist":{"count_tracks":1},"media_resources":[{"entity":{"track_wrapper":{"track":
                  {"id":"t1","name":"歌一","duration":180000,"artists":[{"name":"歌手"}],"album":{"name":"专辑"}}
                }}}]}
                """,
            ["/luna/feed/radio/tracks"] = """
                {"has_more":false,"items":[{"entity":{"track_wrapper":{"track":
                  {"id":"t2","name":"电台歌","duration":120000,"artists":[{"name":"电台歌手"}],"album":{"name":"电台专辑"}}
                }}}]}
                """
        });
        var service = CreateService(handler, new FailingQishuiHost());

        var categories = await service.GetPlaylistCategoriesAsync();
        Assert.Equal(new[] { "推荐歌单", "汽水电台" }, categories.Select(item => item.Name));

        var recommend = await service.GetPlaylistsByCategoryAsync("recommend");
        Assert.Equal("qishui_pl1", Assert.Single(recommend.Items).Id);
        Assert.Equal("推荐一", recommend.Items[0].Name);

        var radio = await service.GetPlaylistsByCategoryAsync("radio");
        Assert.Equal("qishui_radio_7401", Assert.Single(radio.Items).Id);
        Assert.Equal("电台一", radio.Items[0].Name);

        var playlistSongs = await service.GetPlaylistDetailAsync("pl1");
        Assert.Equal("t1", Assert.Single(playlistSongs.Items).Id);

        var radioSongs = await service.GetPlaylistDetailAsync("radio_7401");
        Assert.Equal("电台歌", Assert.Single(radioSongs.Items).Title);
    }

    [Fact]
    public async Task Qishui_catalog_reports_failure_when_both_local_and_public_requests_fail()
    {
        using var handler = new QishuiCatalogHandler(new Dictionary<string, string>());
        var service = CreateService(handler, new FailingQishuiHost());

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.GetPlaylistsByCategoryAsync("recommend"));
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.GetPlaylistDetailAsync("pl1"));
    }

    private const string PaidScriptTemplate = """
        /*! @name paid probe @version v1 */
        const API_URL = "https://paid.invalid/api";
        const API_KEY = "KEY-FROM-SCRIPT";
        const SCRIPT_MD5 = "md5-fixture";
        const MUSIC_QUALITY = { tx: ['128k'] };
        const requestUrl = `${API_URL}/music/url?source=${source}&songId=${songId}&quality=${quality}`;
        const updateUrl = `${API_URL}/script?checkUpdate=${SCRIPT_MD5}&key=${API_KEY}&type=lx`;
        """;

    private static ScriptNetworkClient PublicNetwork(HttpMessageHandler handler)
    {
        Func<string, CancellationToken, Task<IPAddress[]>> resolver =
            (_, _) => Task.FromResult(new[] { IPAddress.Parse("93.184.216.34") });
        return new ScriptNetworkClient(handler, resolver);
    }

    private static LxScriptInfo StageAndRegister(
        ScriptMusicSource source,
        string script,
        string id,
        string location)
    {
        var staged = Assert.IsType<LxScriptInfo>(source.StageFromContent(script, id, location, true));
        Assert.True(source.RegisterVerified(staged, ScriptMusicSource.ComputeSha256(staged.RawScript!)));
        return staged;
    }

    [Fact]
    public void Paid_script_key_is_read_from_script_and_import_url()
    {
        using var source = new ScriptMusicSource(NullLogger<ScriptMusicSource>.Instance);
        var staged = source.StageFromContent(PaidScriptTemplate, "paid-script", "https://paid.invalid/script.js", true);
        Assert.Equal("KEY-FROM-SCRIPT", staged!.ApiKey);

        var withoutConstant = PaidScriptTemplate.Replace("const API_KEY = \"KEY-FROM-SCRIPT\";", "");
        var fromUrl = source.StageFromContent(
            withoutConstant,
            "paid-url",
            "https://paid.invalid/script.js?key=KEY-FROM-URL",
            true);
        Assert.Equal("KEY-FROM-URL", fromUrl!.ApiKey);
    }

    [Fact]
    public async Task Fast_path_uses_paid_script_endpoint_and_rejects_license_errors()
    {
        using var handler = new RejectingHttpMessageHandler();
        handler.RegisterText(
            HttpMethod.Get,
            new Uri("https://paid.invalid/api/music/url?source=tx&songId=song1&quality=128k"),
            """{"code":200,"url":"https://media.invalid/a.mp3"}""");
        handler.Register(
            HttpMethod.Get,
            new Uri("https://paid.invalid/api/music/url?source=tx&songId=song2&quality=128k"),
            () => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"code\":401,\"message\":\"下载插件需要有效卡密\"}")
            });
        using var source = new ScriptMusicSource(NullLogger<ScriptMusicSource>.Instance, PublicNetwork(handler));
        StageAndRegister(source, PaidScriptTemplate, "paid-script", "https://paid.invalid/script.js");

        var url = await source.GetPlayUrlAsync("paid-script", "song1", "qq", "128k");

        Assert.True(
            url is not null,
            $"failure={source.LastFailureCode}; requests={string.Join(",", handler.Requests.Select(item => item.Uri))}");
        Assert.Equal("https://media.invalid/a.mp3", url);
        Assert.Contains(handler.Requests, item => item.Uri.Contains("/api/music/url?", StringComparison.Ordinal));

        Assert.Null(await source.GetPlayUrlAsync("paid-script", "song2", "qq", "128k"));
        Assert.Equal("script_license_required", source.LastFailureCode);
    }

    [Fact]
    public async Task License_check_distinguishes_valid_invalid_and_missing_key()
    {
        using var handler = new RejectingHttpMessageHandler();
        handler.RegisterText(
            HttpMethod.Get,
            new Uri("https://paid.invalid/api/script?checkUpdate=md5-fixture&key=KEY-FROM-SCRIPT&type=lx"),
            """{"code":200,"data":null}""");
        handler.Register(
            HttpMethod.Get,
            new Uri("https://paid.invalid/api/script?checkUpdate=md5-fixture&key=INVALID&type=lx"),
            () => new HttpResponseMessage(HttpStatusCode.Unauthorized)
            {
                Content = new StringContent("{\"code\":401,\"message\":\"下载插件需要有效卡密\"}")
            });
        using var source = new ScriptMusicSource(NullLogger<ScriptMusicSource>.Instance, PublicNetwork(handler));
        var staged = source.StageFromContent(PaidScriptTemplate, "paid-script", "fixture", true);
        var invalid = source.StageFromContent(
            PaidScriptTemplate.Replace("KEY-FROM-SCRIPT", "INVALID"),
            "invalid-key",
            "fixture",
            true);
        var withoutKey = source.StageFromContent(
            PaidScriptTemplate.Replace("const API_KEY = \"KEY-FROM-SCRIPT\";", ""),
            "no-key",
            "fixture",
            true);

        Assert.Equal(ScriptLicenseStatus.Valid, await source.CheckLicenseAsync(staged!));
        Assert.Equal(ScriptLicenseStatus.Invalid, await source.CheckLicenseAsync(invalid!));
        Assert.Equal(ScriptLicenseStatus.NotConfigured, await source.CheckLicenseAsync(withoutKey!));
    }

    private static QishuiMusicService CreateService(
        HttpMessageHandler handler,
        IQishuiServiceHost? host = null)
        => new(
            NullLogger<QishuiMusicService>.Instance,
            new MusicHttpClient(NullLogger<MusicHttpClient>.Instance, handler),
            host ?? new FixtureQishuiHost("http://qishui.test"),
            new FixtureSessionProvider(),
            null);

    private sealed class FixtureQishuiHost(string baseUrl) : IQishuiServiceHost
    {
        public string BaseUrl => baseUrl;
        public bool IsAvailable => true;
        public Task<string> EnsureStartedAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(baseUrl);
        public void Stop() { }
    }

    [Fact]
    public void License_failure_text_is_recognized_without_swallowing_normal_errors()
    {
        Assert.True(LxScriptEngine.IsLicenseFailure("卡密额度已用完"));
        Assert.True(LxScriptEngine.IsLicenseFailure("鉴权失败"));
        Assert.True(LxScriptEngine.IsLicenseFailure("请先购买卡密后使用"));
        Assert.True(LxScriptEngine.IsLicenseFailure("license expired"));
        Assert.False(LxScriptEngine.IsLicenseFailure("请求过速，请稍后再试"));
        Assert.False(LxScriptEngine.IsLicenseFailure("网络请求失败"));
        Assert.False(LxScriptEngine.IsLicenseFailure(null));
    }

    [Fact]
    public void Update_alert_with_license_text_is_suppressed_but_version_update_survives()
    {
        var engine = new LxScriptEngine(NullLogger<LxScriptEngine>.Instance);
        var alerts = new List<LxScriptUpdateAlertEventArgs>();
        engine.UpdateAlert += (_, e) => alerts.Add(e);
        var method = typeof(LxScriptEngine).GetMethod(
            "NativeUpdateAlert",
            BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.NotNull(method);

        method!.Invoke(engine, ["""{"log":"购买卡密"}"""]);
        method.Invoke(engine, ["""{"log":"音源更新：请先购买卡密"}"""]);
        Assert.Empty(alerts);

        method.Invoke(engine, ["""{"log":"版本 v4 已发布","updateUrl":"https://example.com/s.js"}"""]);
        var alert = Assert.Single(alerts);
        Assert.Equal("版本 v4 已发布", alert.Log);
    }

    [Fact]
    public async Task Playback_fallback_keeps_only_platform_ids()
    {
        using var host = await TestApplicationHost.StartAsync();
        var adapter = host.Services.GetRequiredService<IPlaybackSourceAdapter>();

        var ids = adapter.GetAlternativeSourceIds("qq");

        Assert.Contains("netease", ids);
        Assert.Contains("kg", ids);
        Assert.DoesNotContain("ikun", ids);
        Assert.All(ids, id => Assert.Contains(id, new[] { "netease", "qq", "kg", "kw", "migu", "qishui" }));
    }

    private sealed class FixtureSessionProvider : IQishuiSessionProvider
    {
        public Task<string?> GetSessionidAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<string?>(null);
    }

    private sealed class QishuiFixtureHandler(string path, string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Assert.Contains(path, request.RequestUri?.AbsolutePath ?? string.Empty);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body)
            });
        }
    }

    private sealed class FailingQishuiHost : IQishuiServiceHost
    {
        public string BaseUrl => string.Empty;
        public bool IsAvailable => false;

        public Task<string> EnsureStartedAsync(CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("汽水音乐本地服务不可用");

        public void Stop() { }
    }

    private sealed class QishuiCatalogHandler(Dictionary<string, string> responses) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var status = responses.TryGetValue(request.RequestUri?.AbsolutePath ?? string.Empty, out var body)
                ? HttpStatusCode.OK
                : HttpStatusCode.NotFound;
            return Task.FromResult(new HttpResponseMessage(status)
            {
                Content = new StringContent(body ?? string.Empty)
            });
        }
    }
}
