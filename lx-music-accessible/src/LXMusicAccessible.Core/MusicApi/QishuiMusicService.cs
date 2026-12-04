using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using LXMusicAccessible.Models;
using Microsoft.Extensions.Logging;

namespace LXMusicAccessible.Core.MusicApi;

/// <summary>qishui-api 统一响应信封。</summary>
public sealed class QishuiEnvelope<T>
{
    [JsonPropertyName("code")]
    public int Code { get; set; }

    [JsonPropertyName("message")]
    public string? Message { get; set; }

    [JsonPropertyName("data")]
    public T? Data { get; set; }
}

/// <summary>/audio/decrypt 返回的解密音频数据。</summary>
public sealed class QishuiDecryptedAudio
{
    [JsonPropertyName("filename")]
    public string? Filename { get; set; }

    [JsonPropertyName("content_type")]
    public string? ContentType { get; set; }

    [JsonPropertyName("audio_base64")]
    public string? AudioBase64 { get; set; }
}

/// <summary>
/// 汽水音乐服务 — 通过本地 qishui-api（Node 子进程）实现 IMusicApi。
/// 支持搜索、推荐歌单/电台/排行榜、试听，以及登录后通过官方 bdms.node 签名取整曲。
/// </summary>
public class QishuiMusicService : IMusicApi
{
    private const string TempDecryptDirectory = "LXMusicAccessible\\qishui-decrypt";
    private static readonly TimeSpan HostStartWaitTimeout = TimeSpan.FromSeconds(5);
    private const string ChartBaseUrl = "https://api.qishui.com";
    private const string TrackV2Url = "https://api.qishui.com/luna/pc/track_v2";
    private const string CatalogUserAgent = "LunaPC/3.3.0(359450208)";
    // 本地 qishui-api 不可用时，目录仍可直接读取汽水匿名公开接口（与 qishui-api 使用的上游一致）。
    private const string LunaAndroidUserAgent = "Luna/19.1.0 Android";
    private const string RecommendCategoryId = "recommend";
    private const string RadioCategoryId = "radio";
    private const int CatalogPageSize = 50;

    private static readonly (string Id, string Name, string Description, RankingType Type)[] ChartDefinitions =
    {
        ("7036274230471712007", "热歌榜", "汽水音乐每周热度最高的 50 首歌", RankingType.Hot),
        ("7060812597884869927", "新歌榜", "近期发行、热度最高的 50 首新歌", RankingType.New),
        ("7061475546400005410", "欧美榜", "汽水音乐每周热度最高的 50 首外文歌曲", RankingType.Other),
        ("7415959718721494311", "音乐人歌曲榜", "抖音音乐人开放平台每周热度榜", RankingType.Original)
    };

    private readonly ILogger<QishuiMusicService> _logger;
    private readonly MusicHttpClient _httpClient;
    private readonly IQishuiServiceHost _serviceHost;
    private readonly IQishuiSessionProvider _sessionProvider;
    private readonly IQishuiAppSigner? _appSigner;

    public string SourceId => "qishui";

    public string SourceName => "汽水音乐";

    public QishuiMusicService(
        ILogger<QishuiMusicService> logger,
        MusicHttpClient httpClient,
        IQishuiServiceHost serviceHost,
        IQishuiSessionProvider sessionProvider,
        IQishuiAppSigner? appSigner = null)
    {
        _logger = logger;
        _httpClient = httpClient;
        _serviceHost = serviceHost;
        _sessionProvider = sessionProvider;
        _appSigner = appSigner;
    }

    private async Task<string?> TryGetSignedPlayUrlAsync(string trackId, CancellationToken cancellationToken)
    {
        if (_appSigner is null || !_appSigner.IsAvailable) return null;
        var cookie = await _sessionProvider.GetSessionidAsync(cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(cookie)) return null;

        try
        {
            var identity = _appSigner.Identity;
            var body = JsonSerializer.Serialize(new
            {
                track_id = trackId,
                media_type = "track",
                queue_type = "favorite_track_playlist",
                scene_name = "library"
            });
            var url = BuildTrackV2Url(identity);
            var signHeaders = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["User-Agent"] = identity.UserAgent,
                ["Content-Type"] = "application/json; charset=utf-8",
                ["X-SS-STUB"] = Md5HexUpper(body),
                ["x-luna-background-type"] = "foreground",
                ["x-luna-is-background-req"] = "0",
                ["x-luna-is-local-user"] = "0"
            };
            if (!string.IsNullOrWhiteSpace(cookie)) signHeaders["Cookie"] = cookie.Trim();

            var signature = await _appSigner
                .SignAsync(url, body, signHeaders, cancellationToken)
                .ConfigureAwait(false);
            if (signature is null) return null;

            var httpHeaders = new Dictionary<string, string>(signHeaders, StringComparer.OrdinalIgnoreCase);
            httpHeaders.Remove("Content-Type");
            foreach (var header in signature.Headers)
                httpHeaders[header.Key] = header.Value;

            var response = await _httpClient
                .PostRawJsonAsync<JsonElement>(url, body, httpHeaders, cancellationToken)
                .ConfigureAwait(false);
            var signed = ExtractSignedPlayInfo(response);
            if (signed is null) return null;
            if (signed.IsPreview)
            {
                _logger.LogInformation("汽水音乐签名接口只返回试听片段，回退试听链路。");
                return null;
            }

            if (!string.IsNullOrWhiteSpace(signed.SpadeA))
            {
                var baseUrl = await EnsureBaseUrlAsync(cancellationToken).ConfigureAwait(false);
                var decrypted = await DecryptToTempFileAsync(
                    baseUrl, signed.SpadeA, signed.Url, trackId, cancellationToken).ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(decrypted))
                {
                    _logger.LogInformation("汽水音乐已获取签名整曲地址（解密）。");
                    return decrypted;
                }
                // 加密流解密失败时不要返回密文地址，交给试听链路兜底。
                return null;
            }

            _logger.LogInformation("汽水音乐已获取签名整曲地址。");
            return signed.Url;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogWarning("汽水音乐签名整曲获取失败: {ErrorType}", exception.GetType().Name);
            return null;
        }
    }

    private static string BuildTrackV2Url(QishuiSignerIdentity identity)
    {
        var parameters = new Dictionary<string, string>
        {
            ["aid"] = "386088",
            ["app_name"] = "luna_pc",
            ["region"] = "cn",
            ["geo_region"] = "cn",
            ["os_region"] = "cn",
            ["sim_region"] = string.Empty,
            ["device_id"] = identity.DeviceId,
            ["cdid"] = string.Empty,
            ["iid"] = identity.InstallId,
            ["version_name"] = "3.3.0",
            ["version_code"] = "30030000",
            ["channel"] = "official",
            ["build_mode"] = "master",
            ["network_carrier"] = string.Empty,
            ["ac"] = "wifi",
            ["tz_name"] = "Asia/Shanghai",
            ["resolution"] = string.Empty,
            ["device_platform"] = "windows",
            ["device_type"] = "Windows",
            ["os_version"] = "Windows 11",
            ["fp"] = identity.Fingerprint
        };
        return TrackV2Url + "?" + string.Join("&",
            parameters.Select(item => $"{Uri.EscapeDataString(item.Key)}={Uri.EscapeDataString(item.Value)}"));
    }

    private static string Md5HexUpper(string value)
    {
        using var md5 = MD5.Create();
        var hash = md5.ComputeHash(Encoding.UTF8.GetBytes(value));
        var builder = new StringBuilder(hash.Length * 2);
        foreach (var item in hash) builder.Append(item.ToString("X2", CultureInfo.InvariantCulture));
        return builder.ToString();
    }

    private sealed record SignedPlayInfo(string Url, string SpadeA, bool IsPreview);

    /// <summary>
    /// track_v2 的 video_model 可能是 JSON 字符串（甚至多重编码）。递归收集所有
    /// main_url/main_play_url，选时长/码率最高的一个；不把封面等普通 url 当音轨。
    /// </summary>
    private static SignedPlayInfo? ExtractSignedPlayInfo(JsonElement response)
    {
        if (response.ValueKind != JsonValueKind.Object) return null;
        var candidates = new List<(string Url, string SpadeA, double Duration, long Bitrate)>();
        var player = default(JsonElement);
        if (response.TryGetProperty("track_player", out player) && player.ValueKind == JsonValueKind.Object)
        {
            if (player.TryGetProperty("video_model", out var videoModel))
                CollectVideoModelCandidates(videoModel, candidates, 0);
            if (player.TryGetProperty("url_player_info", out var urlPlayerInfo))
                CollectJsonStringCandidates(urlPlayerInfo, candidates, 0);
        }

        var track = default(JsonElement);
        if (response.TryGetProperty("track", out track) && track.ValueKind == JsonValueKind.Object &&
            track.TryGetProperty("audio_info", out var audioInfo) && audioInfo.ValueKind == JsonValueKind.Object &&
            audioInfo.TryGetProperty("play_info_list", out var playInfoList) && playInfoList.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in playInfoList.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) continue;
                var url = GetString(item, "main_play_url");
                if (string.IsNullOrWhiteSpace(url)) url = GetString(item, "backup_play_url");
                if (!string.IsNullOrWhiteSpace(url))
                    candidates.Add((url, GetString(item, "play_auth"),
                        GetInt64(item, "duration"), GetInt64(item, "bitrate")));
            }
        }

        var best = candidates
            .Where(item => Uri.TryCreate(item.Url, UriKind.Absolute, out var uri) &&
                           (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
            .OrderByDescending(item => item.Duration)
            .ThenByDescending(item => item.Bitrate)
            .FirstOrDefault();
        if (string.IsNullOrWhiteSpace(best.Url)) return null;

        var streamDuration = ReadStreamDuration(player);
        var trackDuration = track.ValueKind == JsonValueKind.Object
            ? NormalizeDuration(GetDouble(track, "duration"))
            : 0;
        var isPreview = streamDuration > 0 && trackDuration > 0 &&
                        streamDuration < trackDuration * 0.8;
        return new SignedPlayInfo(best.Url, best.SpadeA ?? string.Empty, isPreview);
    }

    private static double ReadStreamDuration(JsonElement player)
    {
        if (player.ValueKind != JsonValueKind.Object ||
            !player.TryGetProperty("video_model", out var videoModel))
        {
            return 0;
        }
        return ReadDurationSeconds(videoModel, 0);
    }

    private static double ReadDurationSeconds(JsonElement element, int depth)
    {
        if (depth > 3) return 0;
        if (element.ValueKind == JsonValueKind.String)
        {
            var text = element.GetString();
            if (string.IsNullOrWhiteSpace(text)) return 0;
            try
            {
                using var document = JsonDocument.Parse(text);
                return ReadDurationSeconds(document.RootElement, depth + 1);
            }
            catch (JsonException)
            {
                return 0;
            }
        }
        if (element.ValueKind != JsonValueKind.Object) return 0;
        var duration = GetDouble(element, "video_duration");
        if (duration <= 0) duration = GetDouble(element, "duration");
        return NormalizeDuration(duration);
    }

    private static double NormalizeDuration(double value) => value > 1000 ? value / 1000 : value;

    private static void CollectJsonStringCandidates(
        JsonElement element,
        List<(string Url, string SpadeA, double Duration, long Bitrate)> candidates,
        int depth)
    {
        if (element.ValueKind != JsonValueKind.String || depth > 3) return;
        var text = element.GetString();
        if (string.IsNullOrWhiteSpace(text)) return;
        try
        {
            using var document = JsonDocument.Parse(text);
            CollectElementCandidates(document.RootElement, candidates, depth + 1);
        }
        catch (JsonException)
        {
            // 不是 JSON 字符串时忽略。
        }
    }

    private static void CollectVideoModelCandidates(
        JsonElement element,
        List<(string Url, string SpadeA, double Duration, long Bitrate)> candidates,
        int depth)
    {
        if (depth > 8) return;
        if (element.ValueKind == JsonValueKind.String)
        {
            CollectJsonStringCandidates(element, candidates, depth);
            return;
        }
        CollectElementCandidates(element, candidates, depth);
    }

    private static void CollectElementCandidates(
        JsonElement element,
        List<(string Url, string SpadeA, double Duration, long Bitrate)> candidates,
        int depth)
    {
        if (depth > 8) return;
        if (element.ValueKind == JsonValueKind.String)
        {
            CollectJsonStringCandidates(element, candidates, depth);
            return;
        }
        if (element.ValueKind == JsonValueKind.Object)
        {
            var url = GetString(element, "main_play_url");
            if (string.IsNullOrWhiteSpace(url)) url = GetString(element, "main_url");
            if (string.IsNullOrWhiteSpace(url)) url = GetString(element, "backup_play_url");
            if (string.IsNullOrWhiteSpace(url)) url = GetString(element, "backup_url");
            if (!string.IsNullOrWhiteSpace(url))
            {
                var duration = GetDouble(element, "video_duration");
                if (duration <= 0) duration = GetDouble(element, "duration");
                var bitrate = GetInt64(element, "bitrate");
                if (bitrate <= 0) bitrate = GetInt64(element, "br");
                var spadeA = GetString(element, "spade_a");
                if (string.IsNullOrWhiteSpace(spadeA)) spadeA = GetString(element, "play_auth");
                if (string.IsNullOrWhiteSpace(spadeA) &&
                    element.TryGetProperty("encrypt_info", out var encryptInfo) &&
                    encryptInfo.ValueKind == JsonValueKind.Object)
                {
                    spadeA = GetString(encryptInfo, "spade_a");
                }
                candidates.Add((url, spadeA, duration, bitrate));
            }
            foreach (var property in element.EnumerateObject())
                CollectElementCandidates(property.Value, candidates, depth + 1);
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
                CollectElementCandidates(item, candidates, depth + 1);
        }
    }

    private static double GetDouble(JsonElement element, string propertyName)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(propertyName, out var value)) return 0;
        return value.ValueKind switch
        {
            JsonValueKind.Number => value.TryGetDouble(out var number) ? number : 0,
            JsonValueKind.String => double.TryParse(value.GetString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed) ? parsed : 0,
            _ => 0
        };
    }

    private async Task<string> EnsureBaseUrlAsync(CancellationToken cancellationToken)
    {
        using var timeoutCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var startTask = _serviceHost.EnsureStartedAsync(cancellationToken);
        var timeoutTask = Task.Delay(HostStartWaitTimeout, timeoutCancellation.Token);
        var completed = await Task.WhenAny(startTask, timeoutTask).ConfigureAwait(false);
        if (completed == startTask)
        {
            timeoutCancellation.Cancel();
            return await startTask.ConfigureAwait(false);
        }

        ObserveAbandonedTask(startTask);
        if (cancellationToken.IsCancellationRequested)
            throw new OperationCanceledException(cancellationToken);
        throw new TimeoutException("汽水音乐本地服务冷启动等待超时。");
    }

    private async Task<Dictionary<string, string>?> CreateHeadersAsync(CancellationToken cancellationToken)
    {
        var credential = await _sessionProvider.GetSessionidAsync(cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(credential))
        {
            return null;
        }

        // 账号层可能保存裸 sessionid，也可能保存完整 Cookie 头（含 sid_guard 等）。
        var cookie = credential.Trim().Contains('=')
            ? credential.Trim()
            : $"sessionid={credential.Trim()}";
        return new Dictionary<string, string> { ["Cookie"] = cookie };
    }

    /// <summary>本地 qishui-api 目录请求失败时返回 null，由调用方决定是否回退公开接口。</summary>
    private async Task<JsonElement?> TryGetLocalCatalogAsync(
        string path,
        Dictionary<string, string>? parameters,
        CancellationToken cancellationToken)
    {
        try
        {
            return await GetCatalogDataAsync(path, parameters, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "汽水音乐本地目录不可用，尝试公开接口: {Path}", path);
            return null;
        }
    }

    private async Task<JsonElement?> TryPostLocalCatalogAsync(
        string path,
        object body,
        CancellationToken cancellationToken)
    {
        try
        {
            return await PostCatalogDataAsync(path, body, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "汽水音乐本地目录不可用，尝试公开接口: {Path}", path);
            return null;
        }
    }

    /// <summary>直接请求汽水公开 Luna 目录接口；返回未经 qishui-api 包装的原始 JSON。</summary>
    private async Task<JsonElement?> TryGetPublicCatalogAsync(
        string path,
        object body,
        string label,
        CancellationToken cancellationToken)
    {
        try
        {
            var headers = new Dictionary<string, string>
            {
                ["User-Agent"] = LunaAndroidUserAgent,
                ["Accept"] = "application/json"
            };
            var credentialHeaders = await CreateHeadersAsync(cancellationToken).ConfigureAwait(false);
            if (credentialHeaders is not null && credentialHeaders.TryGetValue("Cookie", out var cookie))
                headers["Cookie"] = cookie;

            var response = await _httpClient
                .PostAsync<JsonElement>($"{ChartBaseUrl}{path}", body, headers, cancellationToken)
                .ConfigureAwait(false);
            return response.Clone();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "汽水音乐公开目录请求失败: {Label}", label);
            return null;
        }
    }

    /// <summary>搜索：GET /search/mixed?keywords=&cursor=（cursor=(page-1)*pageSize 启发式，见设计文档 6.2）。</summary>
    public async Task<PagedResult<MusicInfo>> SearchAsync(string keyword, int page = 1, int pageSize = 30, string searchType = "song", CancellationToken cancellationToken = default)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(keyword))
                return PagedResult<MusicInfo>.Empty(page, pageSize);
            if (string.Equals(searchType, "album", StringComparison.OrdinalIgnoreCase))
                return PagedResult<MusicInfo>.Empty(page, pageSize);

            _logger.LogInformation("汽水音乐搜索: {Keyword}, 页码: {Page}", keyword, page);
            var baseUrl = await EnsureBaseUrlAsync(cancellationToken).ConfigureAwait(false);
            var parameters = new Dictionary<string, string>
            {
                ["keywords"] = keyword,
                ["cursor"] = ((Math.Max(1, page) - 1) * pageSize).ToString()
            };
            var headers = await CreateHeadersAsync(cancellationToken).ConfigureAwait(false);
            var response = await _httpClient.GetAsync($"{baseUrl}/search/mixed", parameters, headers, cancellationToken).ConfigureAwait(false);
            using var document = JsonDocument.Parse(response);
            var root = document.RootElement;
            if (!HasSuccessfulCode(root))
            {
                _logger.LogWarning("汽水音乐搜索响应失败: Code={Code}", GetCode(root));
                return PagedResult<MusicInfo>.Empty(page, pageSize);
            }
            var tracks = ExtractTracks(root);
            return new PagedResult<MusicInfo>
            {
                CurrentPage = page,
                PageSize = pageSize,
                TotalItems = ((Math.Max(1, page) - 1) * pageSize) + tracks.Count,
                HasMore = tracks.Count >= pageSize,
                Items = tracks
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "汽水音乐搜索失败: {Keyword}", keyword);
            return PagedResult<MusicInfo>.Empty(page, pageSize);
        }
    }

    /// <summary>播放地址决策：直链 → 解密回退（写临时文件）→ null（设计文档 FR-3）。</summary>
    public async Task<string?> GetPlayUrlAsync(string musicId, string quality = "128k", CancellationToken cancellationToken = default)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(musicId)) return null;

            // 优先走 App 端签名整曲；没有官方客户端/未登录/签名失败时回退到 qishui-api 的试听链路。
            var signedUrl = await TryGetSignedPlayUrlAsync(musicId, cancellationToken).ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(signedUrl)) return signedUrl;

            var baseUrl = await _serviceHost.EnsureStartedAsync(cancellationToken).ConfigureAwait(false);
            var headers = await CreateHeadersAsync(cancellationToken).ConfigureAwait(false);
            var response = await _httpClient.GetAsync(
                $"{baseUrl}/audio/info",
                new Dictionary<string, string> { ["track_id"] = musicId },
                headers,
                cancellationToken).ConfigureAwait(false);
            using var document = JsonDocument.Parse(response);
            var root = document.RootElement;
            if (!HasSuccessfulCode(root))
            {
                _logger.LogWarning("汽水音乐播放信息响应失败: Code={Code}", GetCode(root));
                return null;
            }
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("data", out var data) ||
                data.ValueKind != JsonValueKind.Object)
            {
                _logger.LogWarning("汽水音乐播放信息响应异常: {MusicId}", musicId);
                return null;
            }

            var audioUrl = GetString(data, "audio_url");
            if (string.IsNullOrEmpty(audioUrl))
            {
                _logger.LogInformation("汽水音乐未解析到播放地址: {MusicId}", musicId);
                return null;
            }

            if (!GetBool(data, "has_spade_a"))
                return audioUrl;

            return await DecryptToTempFileAsync(baseUrl, data, musicId, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "汽水音乐获取播放地址失败: {MusicId}", musicId);
            return null;
        }
    }

    public List<string> GetSupportedQualities() => new() { "128k" };

    /// <summary>歌词：二期实现（GET /lyric），MVP 返回空。</summary>
    public Task<Lyric?> GetLyricAsync(MusicInfo music) => Task.FromResult<Lyric?>(null);

    public Task<PagedResult<MusicInfo>> GetAlbumDetailAsync(MusicInfo album, int page = 1, int pageSize = 50, CancellationToken cancellationToken = default)
        => Task.FromResult(PagedResult<MusicInfo>.Empty(page, pageSize));

    /// <summary>汽水音乐可浏览的两个目录：推荐歌单和电台。</summary>
    public Task<List<PlaylistCategory>> GetPlaylistCategoriesAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(new List<PlaylistCategory>
        {
            new()
            {
                Id = RecommendCategoryId,
                Name = "推荐歌单",
                Tags = new List<PlaylistTag> { new() { Id = "recommend", Name = "推荐" } }
            },
            new()
            {
                Id = RadioCategoryId,
                Name = "汽水电台",
                Tags = new List<PlaylistTag> { new() { Id = "radio", Name = "电台" } }
            }
        });

    /// <summary>
    /// 推荐歌单来自 qishui-api 的 /recommend/playlist（discover/mix）；电台来自 /radio/list。
    /// 两者都先拉取一页完整目录，再在本地切片，避免依赖上游不透明的 cursor。
    /// </summary>
    public async Task<PagedResult<Playlist>> GetPlaylistsByCategoryAsync(string categoryId, int page = 1, int pageSize = 30, CancellationToken cancellationToken = default)
    {
        try
        {
            var all = string.Equals(categoryId, RadioCategoryId, StringComparison.OrdinalIgnoreCase)
                ? await GetRadioPlaylistsAsync(cancellationToken).ConfigureAwait(false)
                : await GetRecommendPlaylistsAsync(cancellationToken).ConfigureAwait(false);
            return SlicePlaylists(all, page, pageSize);
        }
        catch (Exception ex)
        {
            // 目录失败必须让浏览层播报“加载失败”，不能伪装成“没有内容”。
            _logger.LogError(ex, "汽水音乐获取歌单目录失败: {CategoryId}", categoryId);
            throw;
        }
    }

    /// <summary>歌单详情；radio_ 前缀表示电台，走 /radio/tracks，其余走 /playlist/detail。</summary>
    public async Task<PagedResult<MusicInfo>> GetPlaylistDetailAsync(string playlistId, int page = 1, int pageSize = 50, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(playlistId))
            return PagedResult<MusicInfo>.Empty(page, pageSize);

        try
        {
            var offset = (Math.Max(1, page) - 1) * Math.Max(1, pageSize);
            var cursor = offset.ToString(CultureInfo.InvariantCulture);
            if (playlistId.StartsWith("radio_", StringComparison.OrdinalIgnoreCase))
            {
                var radioId = playlistId.Substring("radio_".Length);
                var body = new { radio_id = radioId, count = Math.Max(1, pageSize), cursor };
                var local = await TryPostLocalCatalogAsync("/radio/tracks", body, cancellationToken).ConfigureAwait(false);
                var localHasShape = local is not null && local.Value.TryGetProperty("items", out var localItems)
                    && localItems.ValueKind == JsonValueKind.Array;
                var data = local;
                var usedPublic = false;
                var items = localHasShape ? ParseFeedItems(local!.Value) : new List<MusicInfo>();
                if (items.Count == 0)
                {
                    var publicData = await TryGetPublicCatalogAsync(
                        "/luna/feed/radio/tracks", body, "电台曲目", cancellationToken).ConfigureAwait(false);
                    if (publicData is not null)
                    {
                        data = publicData;
                        usedPublic = true;
                        items = ParseFeedItems(publicData.Value);
                    }
                    else if (!localHasShape)
                    {
                        throw new InvalidOperationException("汽水音乐电台曲目加载失败");
                    }
                }
                if (data is null)
                {
                    if (!localHasShape) throw new InvalidOperationException("汽水音乐电台曲目加载失败");
                    return PagedResult<MusicInfo>.Empty(page, pageSize);
                }
                if (items.Count == 0 && !usedPublic)
                    return PagedResult<MusicInfo>.Empty(page, pageSize);
                var radioTotal = GetBool(data.Value, "has_more")
                    ? (long)Math.Max(1, page) * Math.Max(1, pageSize) + 1
                    : (long)(Math.Max(1, page) - 1) * Math.Max(1, pageSize) + items.Count;
                return CreateLoadedSongPage(items, page, pageSize, radioTotal);
            }

            var detailBody = new { playlist_id = playlistId, count = Math.Max(1, pageSize), cursor };
            var detailLocal = await TryPostLocalCatalogAsync("/playlist/detail", detailBody, cancellationToken).ConfigureAwait(false);
            var detailHasShape = detailLocal is not null
                && detailLocal.Value.TryGetProperty("media_resources", out var localResources)
                && localResources.ValueKind == JsonValueKind.Array;
            var detail = detailLocal;
            var usedPublicDetail = false;
            var songs = detailHasShape ? ParseMediaResources(detailLocal!.Value) : new List<MusicInfo>();
            if (songs.Count == 0)
            {
                var publicData = await TryGetPublicCatalogAsync(
                    "/luna/playlist/detail", detailBody, "歌单详情", cancellationToken).ConfigureAwait(false);
                if (publicData is not null)
                {
                    detail = publicData;
                    usedPublicDetail = true;
                    songs = ParseMediaResources(publicData.Value);
                }
                else if (!detailHasShape)
                {
                    throw new InvalidOperationException("汽水音乐歌单详情加载失败");
                }
            }
            if (detail is null)
            {
                if (!detailHasShape) throw new InvalidOperationException("汽水音乐歌单详情加载失败");
                return PagedResult<MusicInfo>.Empty(page, pageSize);
            }
            if (songs.Count == 0 && !usedPublicDetail)
                return PagedResult<MusicInfo>.Empty(page, pageSize);
            var total = GetNestedInt64(detail.Value, "playlist", "count_tracks");
            return CreateLoadedSongPage(songs, page, pageSize, total > 0 ? total : (long)(Math.Max(1, page) - 1) * Math.Max(1, pageSize) + songs.Count);
        }
        catch (Exception ex)
        {
            // 与目录一致：真实失败交给浏览层播报，不能降级成空白列表。
            _logger.LogError(ex, "汽水音乐获取歌单详情失败: {PlaylistId}", playlistId);
            throw;
        }
    }

    /// <summary>汽水官方榜单目录；PC 端没有公开目录接口，使用官方内置榜单 ID。</summary>
    public Task<List<Ranking>> GetRankingsAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(ChartDefinitions.Select(chart => new Ranking
        {
            Id = $"qishui_{chart.Id}",
            Name = chart.Name,
            Description = chart.Description,
            Source = "qishui",
            Type = chart.Type,
            UpdateDate = DateTime.Now
        }).ToList());

    /// <summary>榜单详情直接调用汽水公开的 /luna/pc/charts/{id}，无需登录。</summary>
    public async Task<PagedResult<MusicInfo>> GetRankingDetailAsync(string rankingId, int page = 1, int pageSize = 50, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(rankingId))
            return PagedResult<MusicInfo>.Empty(page, pageSize);

        try
        {
            var url = $"{ChartBaseUrl}/luna/pc/charts/{Uri.EscapeDataString(rankingId)}" +
                      "?aid=386088&device_platform=PC&version_code=2.8.8";
            var headers = new Dictionary<string, string>
            {
                ["User-Agent"] = CatalogUserAgent,
                ["Accept"] = "application/json"
            };
            var response = await _httpClient.GetAsync(url, null, headers, cancellationToken).ConfigureAwait(false);
            using var document = JsonDocument.Parse(response);
            if (!document.RootElement.TryGetProperty("chart", out var chart) ||
                chart.ValueKind != JsonValueKind.Object)
            {
                _logger.LogWarning("汽水音乐榜单响应异常: {RankingId}", rankingId);
                return PagedResult<MusicInfo>.Empty(page, pageSize);
            }

            var songs = new List<MusicInfo>();
            if (chart.TryGetProperty("track_ranks", out var ranks) && ranks.ValueKind == JsonValueKind.Array)
            {
                foreach (var rank in ranks.EnumerateArray())
                {
                    if (rank.ValueKind != JsonValueKind.Object ||
                        !rank.TryGetProperty("track", out var track) ||
                        track.ValueKind != JsonValueKind.Object)
                    {
                        continue;
                    }
                    var music = MapTrack(track);
                    if (music is not null) songs.Add(music);
                }
            }

            return CreateSongPageFromFullList(songs, page, pageSize, songs.Count);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "汽水音乐获取榜单详情失败: {RankingId}", rankingId);
            return PagedResult<MusicInfo>.Empty(page, pageSize);
        }
    }

    private async Task<List<Playlist>> GetRecommendPlaylistsAsync(CancellationToken cancellationToken)
    {
        var parameters = new Dictionary<string, string> { ["count"] = CatalogPageSize.ToString(CultureInfo.InvariantCulture) };
        var local = await TryGetLocalCatalogAsync("/recommend/playlist", parameters, cancellationToken).ConfigureAwait(false);
        var localHasShape = local is not null && local.Value.TryGetProperty("playlists", out var localItems)
            && localItems.ValueKind == JsonValueKind.Array;
        var playlists = new List<Playlist>();
        if (localHasShape)
            CollectRecommendPlaylists(local!.Value, playlists);

        if (playlists.Count == 0)
        {
            var publicData = await TryGetPublicCatalogAsync(
                "/luna/discover/mix",
                new { count = CatalogPageSize },
                "推荐歌单",
                cancellationToken).ConfigureAwait(false);
            if (publicData is null)
            {
                if (!localHasShape) throw new InvalidOperationException("汽水音乐推荐歌单加载失败");
                return playlists;
            }
            CollectRecommendPlaylists(publicData.Value, playlists);
        }
        return playlists;
    }

    private async Task<List<Playlist>> GetRadioPlaylistsAsync(CancellationToken cancellationToken)
    {
        var local = await TryGetLocalCatalogAsync("/radio/list", null, cancellationToken).ConfigureAwait(false);
        var localHasShape = local is not null && local.Value.ValueKind == JsonValueKind.Object
            && (local.Value.TryGetProperty("radios", out _) || local.Value.TryGetProperty("upstream", out _));
        var radios = new List<Playlist>();
        if (local is not null && local.Value.ValueKind == JsonValueKind.Object)
        {
            if (local.Value.TryGetProperty("upstream", out var upstream))
                CollectRadioPlaylists(upstream, radios);
            if (radios.Count == 0 && local.Value.TryGetProperty("radios", out var normalized))
                CollectRadioPlaylists(normalized, radios);
        }

        if (radios.Count == 0)
        {
            var publicData = await TryGetPublicCatalogAsync(
                "/luna/discover",
                new { first_request = true },
                "汽水电台",
                cancellationToken).ConfigureAwait(false);
            if (publicData is null)
            {
                if (!localHasShape) throw new InvalidOperationException("汽水音乐电台列表加载失败");
                return radios;
            }
            CollectRadioPlaylists(publicData.Value, radios);
        }
        return radios;
    }

    private async Task<JsonElement?> GetCatalogDataAsync(
        string path,
        Dictionary<string, string>? parameters,
        CancellationToken cancellationToken)
    {
        var baseUrl = await EnsureBaseUrlAsync(cancellationToken).ConfigureAwait(false);
        var headers = await CreateHeadersAsync(cancellationToken).ConfigureAwait(false);
        var response = await _httpClient.GetAsync($"{baseUrl}{path}", parameters, headers, cancellationToken).ConfigureAwait(false);
        using var document = JsonDocument.Parse(response);
        return TryReadData(document.RootElement, out var data) ? data.Clone() : null;
    }

    private async Task<JsonElement?> PostCatalogDataAsync(
        string path,
        object body,
        CancellationToken cancellationToken)
    {
        var baseUrl = await EnsureBaseUrlAsync(cancellationToken).ConfigureAwait(false);
        var headers = await CreateHeadersAsync(cancellationToken).ConfigureAwait(false);
        var response = await _httpClient
            .PostAsync<QishuiEnvelope<JsonElement>>($"{baseUrl}{path}", body, headers, cancellationToken)
            .ConfigureAwait(false);
        return response is { Code: 0 } && response.Data.ValueKind == JsonValueKind.Object
            ? response.Data.Clone()
            : null;
    }

    private static bool TryReadData(JsonElement root, out JsonElement data)
    {
        data = default;
        return root.ValueKind == JsonValueKind.Object &&
               root.TryGetProperty("code", out var code) &&
               code.ValueKind == JsonValueKind.Number &&
               code.TryGetInt32(out var value) &&
               value == 0 &&
               root.TryGetProperty("data", out data) &&
               data.ValueKind == JsonValueKind.Object;
    }

    private static Playlist? MapPlaylist(JsonElement item, string tag)
    {
        if (item.ValueKind != JsonValueKind.Object) return null;
        var id = GetString(item, "id");
        if (string.IsNullOrEmpty(id)) return null;
        var name = GetString(item, "title");
        if (string.IsNullOrWhiteSpace(name)) name = GetString(item, "name");
        var remoteId = $"qishui_{id}";
        var description = GetString(item, "description");
        if (string.IsNullOrWhiteSpace(description)) description = GetString(item, "desc");
        return new Playlist
        {
            Id = remoteId,
            Name = name,
            Description = description,
            Source = "qishui",
            RemoteId = remoteId,
            Type = PlaylistType.Recommend,
            Tags = new List<string> { "qishui", tag }
        };
    }

    /// <summary>兼容 qishui-api 的 playlists[] 与汽水公开 discover/mix 的 inner_block[].resources[]。</summary>
    private static void CollectRecommendPlaylists(JsonElement root, List<Playlist> output)
    {
        if (root.ValueKind != JsonValueKind.Object) return;

        if (root.TryGetProperty("playlists", out var playlists) && playlists.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in playlists.EnumerateArray())
            {
                var playlist = MapPlaylist(item, "recommend");
                if (playlist is not null) output.Add(playlist);
            }
        }

        if (!root.TryGetProperty("inner_block", out var blocks) || blocks.ValueKind != JsonValueKind.Array) return;
        foreach (var block in blocks.EnumerateArray())
        {
            if (block.ValueKind != JsonValueKind.Object ||
                !block.TryGetProperty("resources", out var resources) ||
                resources.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            foreach (var resource in resources.EnumerateArray())
            {
                if (resource.ValueKind != JsonValueKind.Object) continue;
                var entity = resource.TryGetProperty("entity", out var nested) && nested.ValueKind == JsonValueKind.Object
                    ? nested
                    : resource;
                var playlistNode = entity.TryGetProperty("playlist", out var nestedPlaylist) && nestedPlaylist.ValueKind == JsonValueKind.Object
                    ? nestedPlaylist
                    : entity;
                var playlist = MapPlaylist(playlistNode, "recommend");
                if (playlist is not null) output.Add(playlist);
            }
        }
    }

    private static void CollectRadioPlaylists(JsonElement root, List<Playlist> output)
    {
        if (root.ValueKind != JsonValueKind.Object) return;

        // qishui-api 的 radios 正常形状。
        if (root.TryGetProperty("radios", out var radios) && radios.ValueKind == JsonValueKind.Array)
        {
            foreach (var radio in radios.EnumerateArray())
            {
                var playlist = MapPlaylist(radio, "radio");
                if (playlist is not null) output.Add(WithRadioId(playlist, GetString(radio, "id")));
            }
        }

        if (!root.TryGetProperty("blocks", out var blocks) || blocks.ValueKind != JsonValueKind.Array) return;
        var seen = new HashSet<string>(output.Select(item => item.Id), StringComparer.Ordinal);
        foreach (var block in blocks.EnumerateArray())
        {
            if (block.ValueKind != JsonValueKind.Object ||
                !block.TryGetProperty("inner_block", out var innerBlocks) ||
                innerBlocks.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            foreach (var inner in innerBlocks.EnumerateArray())
            {
                if (inner.ValueKind != JsonValueKind.Object ||
                    !string.Equals(GetString(inner, "type"), "discover_radio", StringComparison.Ordinal) ||
                    !inner.TryGetProperty("resources", out var resources) ||
                    resources.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }

                foreach (var resource in resources.EnumerateArray())
                {
                    if (resource.ValueKind != JsonValueKind.Object) continue;
                    var radioId = GetString(resource, "resource_id");
                    if (string.IsNullOrEmpty(radioId) || !seen.Add($"qishui_radio_{radioId}")) continue;
                    var style = resource.TryGetProperty("style", out var styleElement) && styleElement.ValueKind == JsonValueKind.Object
                        ? styleElement
                        : default;
                    var playlist = new Playlist
                    {
                        Id = $"qishui_radio_{radioId}",
                        Name = GetString(style, "title"),
                        Description = GetString(style, "desc"),
                        Source = "qishui",
                        RemoteId = $"qishui_radio_{radioId}",
                        Type = PlaylistType.Recommend,
                        Tags = new List<string> { "qishui", "radio" }
                    };
                    output.Add(playlist);
                }
            }
        }
    }

    private static Playlist WithRadioId(Playlist playlist, string radioId)
    {
        if (string.IsNullOrEmpty(radioId)) return playlist;
        var remoteId = $"qishui_radio_{radioId}";
        return new Playlist
        {
            Name = playlist.Name,
            Description = playlist.Description,
            Id = remoteId,
            RemoteId = remoteId,
            Source = playlist.Source,
            Type = playlist.Type,
            Tags = playlist.Tags
        };
    }

    private static List<MusicInfo> ParseFeedItems(JsonElement data)
    {
        var songs = new List<MusicInfo>();
        if (!data.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array) return songs;
        foreach (var item in items.EnumerateArray())
        {
            var track = ExtractTrack(item);
            var music = track is null ? null : MapTrack(track.Value);
            if (music is not null) songs.Add(music);
        }
        return songs;
    }

    private static List<MusicInfo> ParseMediaResources(JsonElement data)
    {
        var songs = new List<MusicInfo>();
        if (!data.TryGetProperty("media_resources", out var items) || items.ValueKind != JsonValueKind.Array)
            return songs;
        foreach (var item in items.EnumerateArray())
        {
            var track = ExtractTrack(item);
            var music = track is null ? null : MapTrack(track.Value);
            if (music is not null) songs.Add(music);
        }
        return songs;
    }

    private static JsonElement? ExtractTrack(JsonElement item)
    {
        if (item.ValueKind != JsonValueKind.Object) return null;
        if (item.TryGetProperty("track", out var track) && track.ValueKind == JsonValueKind.Object) return track;
        if (!item.TryGetProperty("entity", out var entity) || entity.ValueKind != JsonValueKind.Object) return null;
        if (entity.TryGetProperty("track", out track) && track.ValueKind == JsonValueKind.Object) return track;
        if (entity.TryGetProperty("track_wrapper", out var wrapper) &&
            wrapper.ValueKind == JsonValueKind.Object &&
            wrapper.TryGetProperty("track", out track) &&
            track.ValueKind == JsonValueKind.Object)
        {
            return track;
        }
        return null;
    }

    private static PagedResult<Playlist> SlicePlaylists(IReadOnlyList<Playlist> all, int page, int pageSize)
    {
        var currentPage = Math.Max(1, page);
        var size = Math.Max(1, pageSize);
        var offset = (currentPage - 1) * size;
        var items = all.Skip(offset).Take(size).ToList();
        return new PagedResult<Playlist>
        {
            CurrentPage = currentPage,
            PageSize = size,
            TotalItems = all.Count,
            HasMore = offset + items.Count < all.Count,
            Items = items
        };
    }

    private static PagedResult<MusicInfo> CreateSongPageFromFullList(
        IReadOnlyList<MusicInfo> songs,
        int page,
        int pageSize,
        long totalItems)
    {
        var currentPage = Math.Max(1, page);
        var size = Math.Max(1, pageSize);
        var offset = (currentPage - 1) * size;
        var items = songs.Skip(offset).Take(size).ToList();
        var total = totalItems > 0 ? totalItems : songs.Count;
        return new PagedResult<MusicInfo>
        {
            CurrentPage = currentPage,
            PageSize = size,
            TotalItems = (int)Math.Min(int.MaxValue, total),
            HasMore = offset + items.Count < total,
            Items = items
        };
    }

    /// <summary>
    /// 上游已经按 cursor 返回了当前页，不要再按 offset 跳过；total 只用于“加载更多”判断。
    /// </summary>
    private static PagedResult<MusicInfo> CreateLoadedSongPage(
        IReadOnlyList<MusicInfo> items,
        int page,
        int pageSize,
        long totalItems)
    {
        var currentPage = Math.Max(1, page);
        var size = Math.Max(1, pageSize);
        var offset = (currentPage - 1) * size;
        return new PagedResult<MusicInfo>
        {
            CurrentPage = currentPage,
            PageSize = size,
            TotalItems = (int)Math.Min(int.MaxValue, Math.Max(offset + items.Count, totalItems)),
            HasMore = totalItems > 0 ? totalItems > offset + items.Count : items.Count >= size,
            Items = items.ToList()
        };
    }

    private static long GetNestedInt64(JsonElement element, string objectName, string propertyName)
    {
        return element.TryGetProperty(objectName, out var nested) && nested.ValueKind == JsonValueKind.Object
            ? GetInt64(nested, propertyName)
            : 0;
    }

    private Task<string?> DecryptToTempFileAsync(string baseUrl, JsonElement data, string musicId, CancellationToken cancellationToken)
        => DecryptToTempFileAsync(
            baseUrl,
            GetString(data, "spade_a"),
            GetString(data, "audio_url"),
            musicId,
            cancellationToken);

    private async Task<string?> DecryptToTempFileAsync(
        string baseUrl,
        string spadeA,
        string audioUrl,
        string musicId,
        CancellationToken cancellationToken)
    {
        var payload = new Dictionary<string, object?>
        {
            ["spade_a"] = spadeA,
            ["audio_url"] = audioUrl,
            ["return_base64"] = true
        };
        var headers = await CreateHeadersAsync(cancellationToken).ConfigureAwait(false);
        var envelope = await _httpClient.PostAsync<QishuiEnvelope<QishuiDecryptedAudio>>(
            $"{baseUrl}/audio/decrypt", payload, headers, cancellationToken).ConfigureAwait(false);

        if (envelope is null || envelope.Code != 0 || string.IsNullOrEmpty(envelope.Data?.AudioBase64))
        {
            _logger.LogWarning("汽水音乐解密失败: {MusicId}, Message={Message}", musicId, envelope?.Message);
            return null;
        }

        var extension = Path.GetExtension(envelope.Data.Filename ?? string.Empty).ToLowerInvariant();
        if (extension.Length < 2 || extension.Length > 6 || !IsAlphanumeric(extension.AsSpan(1))) extension = ".m4a";
        var directory = Path.Combine(Path.GetTempPath(), TempDecryptDirectory);
        Directory.CreateDirectory(directory);
        using var sha256 = System.Security.Cryptography.SHA256.Create();
        var musicIdHash = BitConverter.ToString(sha256.ComputeHash(System.Text.Encoding.UTF8.GetBytes(musicId))).Replace("-", "").ToLowerInvariant();
        var filePath = Path.Combine(directory, $"qs_{musicIdHash}_{Guid.NewGuid():N}{extension}");
        File.WriteAllBytes(filePath, Convert.FromBase64String(envelope.Data.AudioBase64));
        // 每首歌都会留下一个解密副本，按 7 天 / 300 个文件回收，避免长期使用后占满临时目录。
        TempAudioCache.Prune(directory, TimeSpan.FromDays(7), 300);
        _logger.LogInformation("汽水音乐解密完成: {MusicId} → {File}", musicId, filePath);
        return filePath;
    }

    private static bool IsAlphanumeric(ReadOnlySpan<char> value)
    {
        foreach (var character in value)
        {
            if (character is not (>= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9')) return false;
        }
        return true;
    }

    private static void ObserveAbandonedTask(Task task)
    {
        task.ContinueWith(
            abandoned => _ = abandoned.Exception,
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default);
    }

    private static bool HasSuccessfulCode(JsonElement root)
    {
        return root.ValueKind == JsonValueKind.Object && root.TryGetProperty("code", out var code)
            && code.ValueKind == JsonValueKind.Number && code.TryGetInt32(out var value) && value == 0;
    }

    private static int GetCode(JsonElement root)
    {
        return root.ValueKind == JsonValueKind.Object && root.TryGetProperty("code", out var code)
            && code.ValueKind == JsonValueKind.Number && code.TryGetInt32(out var value)
            ? value : -1;
    }

    private static List<MusicInfo> ExtractTracks(JsonElement root)
    {
        var tracks = new List<MusicInfo>();
        if (root.ValueKind != JsonValueKind.Object) return tracks;
        if (!root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object) return tracks;
        if (!data.TryGetProperty("tracks", out var items) || items.ValueKind != JsonValueKind.Array) return tracks;

        foreach (var item in items.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) continue;
            var music = MapTrack(item);
            if (music is not null) tracks.Add(music);
        }

        return tracks;
    }

    private static MusicInfo? MapTrack(JsonElement track)
    {
        var id = GetString(track, "id");
        if (string.IsNullOrEmpty(id)) return null;

        var artistNames = new List<string>();
        if (track.TryGetProperty("artists", out var artists) && artists.ValueKind == JsonValueKind.Array)
        {
            foreach (var artist in artists.EnumerateArray())
            {
                if (artist.ValueKind != JsonValueKind.Object) continue;
                var name = GetString(artist, "name");
                if (!string.IsNullOrWhiteSpace(name)) artistNames.Add(name);
            }
        }

        string album = string.Empty;
        string coverUrl = string.Empty;
        if (track.TryGetProperty("album", out var albumElement) && albumElement.ValueKind == JsonValueKind.Object)
        {
            album = GetString(albumElement, "name");
            coverUrl = GetString(albumElement, "cover_url");
        }

        return new MusicInfo
        {
            Id = id,
            Title = GetString(track, "name"),
            Artist = string.Join("/", artistNames),
            Album = album,
            Duration = FormatDuration(GetInt64(track, "duration")),
            Source = "qishui",
            CoverUrl = coverUrl,
            Quality = 128
        };
    }

    private static string GetString(JsonElement element, string propertyName)
        => element.ValueKind == JsonValueKind.Object &&
           element.TryGetProperty(propertyName, out var value) &&
           value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;

    private static bool GetBool(JsonElement element, string propertyName)
        => element.ValueKind == JsonValueKind.Object &&
           element.TryGetProperty(propertyName, out var value) &&
           value.ValueKind == JsonValueKind.True;

    private static long GetInt64(JsonElement element, string propertyName)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(propertyName, out var value)) return 0;
        return value.ValueKind switch
        {
            JsonValueKind.Number => value.TryGetInt64(out var number) ? number : 0,
            JsonValueKind.String => long.TryParse(value.GetString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed) ? parsed : 0,
            _ => 0
        };
    }

    private static string FormatDuration(long durationMilliseconds)
    {
        if (durationMilliseconds <= 0) return string.Empty;
        var time = TimeSpan.FromMilliseconds(durationMilliseconds);
        return time.TotalHours >= 1
            ? time.ToString(@"h\:mm\:ss")
            : time.ToString(@"mm\:ss");
    }
}
