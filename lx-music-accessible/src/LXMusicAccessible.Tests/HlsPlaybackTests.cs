using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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

public class HlsPlaybackTests
{
    private const string MediaUrl = "https://aod.example.test/a.mp4";
    private const string PlaylistUrl = "https://aod.example.test/a.m3u8";

    /// <summary>0..99 初始化段，100..299 第一片，300..599 第二片。</summary>
    private static byte[] MediaBytes()
    {
        var bytes = new byte[600];
        for (var i = 0; i < bytes.Length; i++) bytes[i] = (byte)(i % 251);
        return bytes;
    }

    private const string PlainManifest = """
        #EXTM3U
        #EXT-X-VERSION:7
        #EXT-X-TARGETDURATION:15
        #EXT-X-PLAYLIST-TYPE:VOD
        #EXT-X-MAP:URI="a.mp4",BYTERANGE="100@0"
        #EXTINF:15.0,
        #EXT-X-BYTERANGE:200@100
        a.mp4
        #EXTINF:15.0,
        #EXT-X-BYTERANGE:300@300
        a.mp4
        #EXT-X-ENDLIST
        """;

    private const string FairPlayManifest = """
        #EXTM3U
        #EXT-X-VERSION:7
        #EXT-X-MAP:URI="a.mp4",BYTERANGE="100@0"
        #EXT-X-KEY:METHOD=SAMPLE-AES,URI="skd://itunes.apple.com/p1480088512/c6",KEYFORMAT="com.apple.streamingkeydelivery",KEYFORMATVERSIONS="1"
        #EXTINF:15.0,
        #EXT-X-BYTERANGE:200@100
        a.mp4
        #EXT-X-ENDLIST
        """;

    [Fact]
    public void Manifest_parses_variants_and_is_master()
    {
        const string text = """
            #EXTM3U
            #EXT-X-STREAM-INF:BANDWIDTH=64000,CODECS="mp4a.40.5"
            low.m3u8
            #EXT-X-STREAM-INF:BANDWIDTH=256000,CODECS="mp4a.40.2"
            high.m3u8
            """;

        var manifest = HlsManifest.Parse(text, new Uri(PlaylistUrl));

        Assert.True(manifest.IsMaster);
        Assert.Equal(2, manifest.Variants.Count);
        Assert.Equal("https://aod.example.test/high.m3u8", manifest.Variants[1].Uri.AbsoluteUri);
        Assert.Equal(256000, manifest.Variants[1].Bandwidth);
    }

    [Fact]
    public void Variant_selection_follows_requested_quality()
    {
        var manifest = HlsManifest.Parse("""
            #EXTM3U
            #EXT-X-STREAM-INF:BANDWIDTH=64000
            a.m3u8
            #EXT-X-STREAM-INF:BANDWIDTH=256000
            b.m3u8
            #EXT-X-STREAM-INF:BANDWIDTH=1024000
            c.m3u8
            """, new Uri(PlaylistUrl));

        Assert.Equal(64000, HlsPlayback.SelectVariant(manifest, "128k")!.Bandwidth);
        Assert.Equal(256000, HlsPlayback.SelectVariant(manifest, "320k")!.Bandwidth);
        Assert.Equal(1024000, HlsPlayback.SelectVariant(manifest, "flac")!.Bandwidth);
    }

    [Fact]
    public void Media_manifest_collects_byte_ranges_without_encryption()
    {
        var manifest = HlsManifest.Parse(PlainManifest, new Uri(PlaylistUrl));

        Assert.False(manifest.IsMaster);
        Assert.Equal(HlsEncryptionKind.None, manifest.Encryption);
        Assert.True(manifest.IsFragmentedMp4);
        Assert.Equal(100, manifest.InitLength);
        Assert.Equal(0, manifest.InitOffset);
        Assert.Equal(2, manifest.Segments.Count);
        Assert.Equal(100, manifest.Segments[0].Offset);
        Assert.Equal(200, manifest.Segments[0].Length);
        Assert.Equal(300, manifest.Segments[1].Offset);
        Assert.Equal(300, manifest.Segments[1].Length);
    }

    [Fact]
    public void Byteless_range_continues_from_previous_segment()
    {
        var manifest = HlsManifest.Parse("""
            #EXTM3U
            #EXT-X-MAP:URI="a.mp4",BYTERANGE="100@0"
            #EXT-X-BYTERANGE:200@100
            a.mp4
            #EXT-X-BYTERANGE:300
            a.mp4
            """, new Uri(PlaylistUrl));

        Assert.Equal(100, manifest.Segments[0].Offset);
        Assert.Equal(300, manifest.Segments[1].Offset);
    }

    [Fact]
    public void FairPlay_key_is_recognised_as_drm()
    {
        var manifest = HlsManifest.Parse(FairPlayManifest, new Uri(PlaylistUrl));

        Assert.Equal(HlsEncryptionKind.FairPlay, manifest.Encryption);
        Assert.Equal("skd://itunes.apple.com/p1480088512/c6", manifest.EncryptionUri);
    }

    [Theory]
    [InlineData("METHOD=AES-128,URI=\"https://keys.example.test/k\"", HlsEncryptionKind.Aes128)]
    [InlineData("METHOD=SAMPLE-AES,URI=\"https://keys.example.test/k\"", HlsEncryptionKind.SampleAes)]
    public void Other_encryption_methods_are_classified(string keyLine, HlsEncryptionKind expected)
    {
        var manifest = HlsManifest.Parse(
            "#EXTM3U\r\n#EXT-X-KEY:" + keyLine + "\r\n#EXTINF:15,\r\na.mp4\r\n",
            new Uri(PlaylistUrl));

        Assert.Equal(expected, manifest.Encryption);
    }

    [Fact]
    public async Task Probe_reports_fairplay_without_downloading_media()
    {
        var handler = new HlsHandler(PlainManifest, MediaBytes(), FairPlayManifest);
        using var http = new HttpClient(handler);

        var probe = await HlsPlayback.ProbeAsync(
            PlaylistUrl + "?fairplay=1", http, NullLogger.Instance, CancellationToken.None);

        Assert.NotNull(probe);
        Assert.True(probe!.IsHls);
        Assert.True(probe.IsDrm);
        Assert.False(probe.CanMaterialize);
        Assert.DoesNotContain(handler.Requests, url => url.Contains("a.mp4"));
    }

    [Fact]
    public async Task Probe_returns_not_hls_for_direct_audio_url()
    {
        using var http = new HttpClient(new HlsHandler(PlainManifest, MediaBytes(), FairPlayManifest));

        var probe = await HlsPlayback.ProbeAsync(
            "https://media.example.test/song.mp3", http, NullLogger.Instance, CancellationToken.None);

        Assert.NotNull(probe);
        Assert.False(probe!.IsHls);
    }

    [Fact]
    public async Task Plain_hls_is_assembled_into_local_file_for_playback()
    {
        var handler = new HlsHandler(PlainManifest, MediaBytes(), FairPlayManifest);
        using var http = new HttpClient(handler);

        var path = await HlsPlayback.MaterializeAsync(
            PlaylistUrl,
            "track-" + Guid.NewGuid().ToString("N"),
            "320k",
            http,
            NullLogger.Instance,
            CancellationToken.None);

        Assert.NotNull(path);
        try
        {
            Assert.True(File.Exists(path));
            Assert.Equal(MediaBytes(), File.ReadAllBytes(path!));
        }
        finally
        {
            if (path is not null) File.Delete(path);
        }
    }

    [Fact]
    public async Task Fairplay_hls_is_never_assembled()
    {
        var handler = new HlsHandler(PlainManifest, MediaBytes(), FairPlayManifest);
        using var http = new HttpClient(handler);

        var path = await HlsPlayback.MaterializeAsync(
            PlaylistUrl + "?fairplay=1",
            "drm-" + Guid.NewGuid().ToString("N"),
            "320k",
            http,
            NullLogger.Instance,
            CancellationToken.None);

        Assert.Null(path);
        Assert.DoesNotContain(handler.Requests, url => url.Contains("a.mp4"));
    }

    [Fact]
    public async Task Kunyin_marks_apple_fairplay_as_drm_instead_of_source_failure()
    {
        var handler = new KunyinHandler(FairPlayManifest);
        using var http = new HttpClient(handler);

        var resolution = await KunyinMediaBackend.ResolveAsync(
            IkunScript(),
            new MusicInfo { Id = "1721464906", Source = "apple" },
            "1721464906", "apple", "128k",
            http,
            NullLogger.Instance,
            CancellationToken.None);

        Assert.Null(resolution.Url);
        Assert.Equal(KunyinMediaBackend.KunyinOutcome.DrmProtected, resolution.Outcome);
        Assert.DoesNotContain(handler.Requests, url => url.Contains("a.mp4"));
    }

    [Fact]
    public async Task Kunyin_returns_local_file_for_plain_apple_hls()
    {
        var handler = new KunyinHandler(PlainManifest);
        using var http = new HttpClient(handler);
        var id = "plain-" + Guid.NewGuid().ToString("N");

        var resolution = await KunyinMediaBackend.ResolveAsync(
            IkunScript(),
            new MusicInfo { Id = id, Source = "apple" },
            id, "apple", "320k",
            http,
            NullLogger.Instance,
            CancellationToken.None);

        Assert.Equal(KunyinMediaBackend.KunyinOutcome.Resolved, resolution.Outcome);
        Assert.NotNull(resolution.Url);
        try
        {
            Assert.True(File.Exists(resolution.Url));
        }
        finally
        {
            if (resolution.Url is not null && File.Exists(resolution.Url)) File.Delete(resolution.Url);
        }
    }

    [Fact]
    public async Task Kunyin_keeps_direct_url_for_non_hls_apple_response()
    {
        var handler = new KunyinHandler(PlainManifest, directUrl: "https://media.example.test/song.mp3");
        using var http = new HttpClient(handler);

        var resolution = await KunyinMediaBackend.ResolveAsync(
            IkunScript(),
            new MusicInfo { Id = "song-1", Source = "apple" },
            "song-1", "apple", "128k",
            http,
            NullLogger.Instance,
            CancellationToken.None);

        Assert.Equal(KunyinMediaBackend.KunyinOutcome.Resolved, resolution.Outcome);
        Assert.Equal("https://media.example.test/song.mp3", resolution.Url);
    }

    /// <summary>
    /// 服务端用 kind 声明这是 HLS、但地址没有 .m3u8 后缀时，清单必须被真正读取并合成。
    /// 只看扩展名会把清单当成普通音频交给播放器，表现为 Apple Music 歌曲永远无法播放。
    /// </summary>
    [Fact]
    public async Task Kunyin_reads_manifest_when_server_declares_hls_without_extension()
    {
        const string manifestUrl = "https://aod.example.test/stream?track=1";
        var handler = new KunyinHandler(PlainManifest, playlistUrl: manifestUrl);
        using var http = new HttpClient(handler);
        var id = "noext-" + Guid.NewGuid().ToString("N");

        var resolution = await KunyinMediaBackend.ResolveAsync(
            IkunScript(),
            new MusicInfo { Id = id, Source = "apple" },
            id, "apple", "320k",
            http,
            NullLogger.Instance,
            CancellationToken.None);

        Assert.Equal(KunyinMediaBackend.KunyinOutcome.Resolved, resolution.Outcome);
        Assert.NotNull(resolution.Url);
        Assert.Contains(handler.Requests, url => url.Contains("/stream?track=1"));
        try
        {
            Assert.True(File.Exists(resolution.Url));
            Assert.Equal(MediaBytes(), File.ReadAllBytes(resolution.Url!));
        }
        finally
        {
            if (resolution.Url is not null && File.Exists(resolution.Url)) File.Delete(resolution.Url);
        }
    }

    /// <summary>清单不是 fMP4（没有 EXT-X-MAP）时如实归类为“本机不支持”，不能谎报成版权保护。</summary>
    [Fact]
    public async Task Kunyin_reports_unplayable_instead_of_drm_for_non_fragmented_stream()
    {
        const string segmented = """
            #EXTM3U
            #EXT-X-TARGETDURATION:10
            #EXTINF:10.0,
            seg1.aac
            #EXT-X-ENDLIST
            """;
        var handler = new KunyinHandler(segmented);
        using var http = new HttpClient(handler);

        var resolution = await KunyinMediaBackend.ResolveAsync(
            IkunScript(),
            new MusicInfo { Id = "seg-1", Source = "apple" },
            "seg-1", "apple", "320k",
            http,
            NullLogger.Instance,
            CancellationToken.None);

        Assert.Null(resolution.Url);
        Assert.Equal(KunyinMediaBackend.KunyinOutcome.Unplayable, resolution.Outcome);
    }

    /// <summary>AES-128 是标准 HLS 加密而不是 DRM；不能把它播报成“受版权保护”。</summary>
    [Fact]
    public async Task Aes128_stream_is_unsupported_rather_than_drm()
    {
        const string aesManifest = """
            #EXTM3U
            #EXT-X-MAP:URI="a.mp4",BYTERANGE="100@0"
            #EXT-X-KEY:METHOD=AES-128,URI="https://keys.example.test/k"
            #EXTINF:15.0,
            #EXT-X-BYTERANGE:200@100
            a.mp4
            #EXT-X-ENDLIST
            """;
        var handler = new KunyinHandler(aesManifest);
        using var http = new HttpClient(handler);

        var resolution = await KunyinMediaBackend.ResolveAsync(
            IkunScript(),
            new MusicInfo { Id = "aes-1", Source = "apple" },
            "aes-1", "apple", "320k",
            http,
            NullLogger.Instance,
            CancellationToken.None);

        Assert.Null(resolution.Url);
        Assert.Equal(KunyinMediaBackend.KunyinOutcome.Unplayable, resolution.Outcome);
    }

    /// <summary>清单只读一次：探测后再重新拉一遍会让整轨合成白白多一次往返。</summary>
    [Fact]
    public async Task Prepare_reads_the_manifest_only_once()
    {
        var handler = new HlsHandler(PlainManifest, MediaBytes(), FairPlayManifest);
        using var http = new HttpClient(handler);
        var key = "once-" + Guid.NewGuid().ToString("N");

        var result = await HlsPlayback.PrepareAsync(
            PlaylistUrl, key, "320k", http, NullLogger.Instance, CancellationToken.None);

        Assert.Equal(HlsOutcome.Materialized, result.Outcome);
        Assert.Equal(1, handler.Requests.Count(url => url.Contains(".m3u8")));
        try
        {
            if (result.Path is not null && File.Exists(result.Path)) File.Delete(result.Path);
        }
        catch (IOException)
        {
            // 缓存清理失败不影响断言。
        }
    }

    /// <summary>分片必须并发拉取：整轨逐片串行下载会超出播放解析预算。</summary>
    [Fact]
    public async Task Segments_are_downloaded_concurrently()
    {
        var handler = new HlsHandler(PlainManifest, MediaBytes(), FairPlayManifest);
        using var http = new HttpClient(handler);
        var key = "parallel-" + Guid.NewGuid().ToString("N");

        var result = await HlsPlayback.PrepareAsync(
            PlaylistUrl, key, "320k", http, NullLogger.Instance, CancellationToken.None);

        Assert.Equal(HlsOutcome.Materialized, result.Outcome);
        Assert.True(
            handler.MaxConcurrent > 1,
            $"分片下载没有并发（最大并发 {handler.MaxConcurrent}）");
        try
        {
            if (result.Path is not null && File.Exists(result.Path)) File.Delete(result.Path);
        }
        catch (IOException)
        {
            // 缓存清理失败不影响断言。
        }
    }

    [Theory]
    [InlineData("apple", true)]
    [InlineData("am", true)]
    [InlineData("Apple", true)]
    [InlineData("qq", false)]
    [InlineData("qishui", false)]
    [InlineData("migu", false)]
    public void Apple_requires_a_local_assembly_budget(string source, bool expected)
    {
        Assert.Equal(expected, KunyinMediaBackend.RequiresLocalAssembly(source));
    }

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

    /// <summary>按 URL 提供清单与媒体字节，并支持 Range 请求。</summary>
    private sealed class HlsHandler(
        string plainManifest,
        byte[] media,
        string fairPlayManifest,
        string? extraManifestUrl = null) : HttpMessageHandler
    {
        private readonly object _gate = new();
        private int _inFlight;
        private int _maxInFlight;

        public List<string> Requests { get; } = [];

        /// <summary>观测到的最大并发请求数；用来证明分片是并发拉取而不是逐片串行。</summary>
        public int MaxConcurrent => Volatile.Read(ref _maxInFlight);

        internal void Record(string url)
        {
            lock (_gate) Requests.Add(url);
        }

        internal Task<HttpResponseMessage> HandleAsync(
            HttpRequestMessage request, CancellationToken cancellationToken) =>
            SendAsync(request, cancellationToken);

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.ToString();
            Record(url);
            var current = Interlocked.Increment(ref _inFlight);
            int observed;
            while (current > (observed = Volatile.Read(ref _maxInFlight)))
            {
                if (Interlocked.CompareExchange(ref _maxInFlight, current, observed) == observed) break;
            }

            try
            {
                // 让同一批次里的并发请求确实重叠，MaxConcurrent 才能反映真实行为。
                await Task.Delay(15, cancellationToken);
                if (url.Contains(".m3u8")
                    || (extraManifestUrl is not null
                        && string.Equals(url, extraManifestUrl, StringComparison.Ordinal)))
                {
                    var body = url.Contains("fairplay=1") ? fairPlayManifest : plainManifest;
                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent(body, Encoding.UTF8, "application/vnd.apple.mpegurl")
                    };
                }

                var range = request.Headers.Range?.Ranges.FirstOrDefault();
                if (range is null)
                {
                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new ByteArrayContent(media)
                    };
                }

                var start = (int)(range.From ?? 0);
                var end = (int)Math.Min(range.To ?? media.Length - 1, media.Length - 1);
                var slice = media.Skip(start).Take(end - start + 1).ToArray();
                var response = new HttpResponseMessage(HttpStatusCode.PartialContent)
                {
                    Content = new ByteArrayContent(slice)
                };
                response.Content.Headers.ContentRange =
                    new System.Net.Http.Headers.ContentRangeHeaderValue(start, end, media.Length);
                return response;
            }
            finally
            {
                Interlocked.Decrement(ref _inFlight);
            }
        }
    }

    /// <summary>先应答 /app/getUrl，再按清单地址返回 HLS 内容。</summary>
    private sealed class KunyinHandler(string manifest, string? directUrl = null, string? playlistUrl = null)
        : HttpMessageHandler
    {
        private readonly HlsHandler _hls = new(manifest, MediaBytes(), manifest, playlistUrl);
        public List<string> Requests => _hls.Requests;
        public int MaxConcurrent => _hls.MaxConcurrent;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.ToString();
            if (url.Contains("/app/getUrl"))
            {
                _hls.Record(url);
                var payload = directUrl is null
                    ? "{\"code\":200,\"kind\":\"apple-hls\",\"quality\":\"128k\",\"url\":\""
                        + (playlistUrl ?? PlaylistUrl) + "\"}"
                    : "{\"code\":200,\"kind\":\"\",\"quality\":\"128k\",\"url\":\"" + directUrl + "\"}";
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(payload, Encoding.UTF8, "application/json")
                });
            }

            return _hls.HandleAsync(request, cancellationToken);
        }
    }
}
