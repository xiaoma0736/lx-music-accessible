using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using LXMusicAccessible.Models;
using Microsoft.Extensions.Logging;

namespace LXMusicAccessible.Core.MusicApi;

/// <summary>
/// Apple Music 搜索（iTunes Search API）。只在用户把搜索音源切到 IKUN 时启用；
/// 搜索结果标记为 apple，播放时由 IKUN 的 /app/getUrl 用 trackId 取流。
/// iTunes 返回的 previewUrl 只是 30 秒试听，不能作为播放地址。
/// </summary>
public sealed class AppleMusicSearchService
{
    private const string SearchEndpoint = "https://itunes.apple.com/search";
    private const int MaxPageSize = 200;
    private static readonly TimeSpan SearchTimeout = TimeSpan.FromSeconds(12);

    // Apple Music 中国区目录对中文歌返回 0 条（iTunes Search API 限制），港台区可正常检索。
    // 按港、台、美顺序回退，既覆盖中文歌也覆盖英文歌；只在第一页做跨区回退，避免翻页重复。
    private static readonly string[] Storefronts = ["hk", "tw", "us"];

    private readonly HttpClient _httpClient;
    private readonly ILogger _logger;

    public AppleMusicSearchService(HttpClient httpClient, ILogger logger)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<PagedResult<MusicInfo>> SearchAsync(
        string query,
        int page = 1,
        int pageSize = 20,
        string searchType = "song",
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(query)) return PagedResult<MusicInfo>.Empty(page, pageSize);

        // 当前只把 Apple Music 当作“歌曲搜索”使用；专辑/歌手行无法直接播放，返回空避免误导。
        if (!string.Equals(searchType, "song", StringComparison.OrdinalIgnoreCase))
            return PagedResult<MusicInfo>.Empty(page, pageSize);

        if (page < 1) page = 1;
        pageSize = Math.Max(1, Math.Min(MaxPageSize, pageSize));
        var offset = (page - 1) * pageSize;

        foreach (var storefront in Storefronts)
        {
            var result = await SearchStorefrontAsync(
                query, page, pageSize, offset, storefront, cancellationToken);
            if (result.Items.Count > 0) return result;
            // 只有第一页需要跨区回退；后续页在同一个区继续翻页，避免重复。
            if (page > 1) break;
        }
        return PagedResult<MusicInfo>.Empty(page, pageSize);
    }

    private async Task<PagedResult<MusicInfo>> SearchStorefrontAsync(
        string query,
        int page,
        int pageSize,
        int offset,
        string storefront,
        CancellationToken cancellationToken)
    {
        var url = $"{SearchEndpoint}?term={Uri.EscapeDataString(query)}"
            + $"&media=music&entity=song&limit={pageSize}&offset={offset}"
            + $"&country={storefront}&lang=zh_cn";

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.TryAddWithoutValidation("Accept", "application/json");
            request.Headers.TryAddWithoutValidation("User-Agent", "LXMusicAccessible/3.1");
            // 共享 HttpClient 的 Timeout 是无限，搜索必须自带超时，否则网络半开时界面会一直等。
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(SearchTimeout);
            using var response = await _httpClient.SendAsync(request, timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "Apple Music search HTTP {StatusCode} ({Storefront})",
                    (int)response.StatusCode, storefront);
                return PagedResult<MusicInfo>.Empty(page, pageSize);
            }

            var json = await response.Content.ReadAsStringAsync();
            using var document = JsonDocument.Parse(json);
            if (!document.RootElement.TryGetProperty("results", out var results)
                || results.ValueKind != JsonValueKind.Array)
                return PagedResult<MusicInfo>.Empty(page, pageSize);

            var items = new List<MusicInfo>();
            foreach (var item in results.EnumerateArray())
            {
                var id = ReadId(item);
                if (id.Length == 0) continue;
                var title = ReadString(item, "trackName");
                if (title.Length == 0) continue;

                var milliseconds = ReadInt64(item, "trackTimeMillis");
                items.Add(new MusicInfo
                {
                    Id = id,
                    Title = title,
                    Artist = ReadString(item, "artistName"),
                    Album = ReadString(item, "collectionName"),
                    Duration = milliseconds > 0
                        ? TimeSpan.FromMilliseconds(milliseconds).ToString(@"mm\:ss", CultureInfo.InvariantCulture)
                        : "",
                    CoverUrl = UpgradeArtwork(ReadString(item, "artworkUrl100")),
                    Source = "apple"
                });
            }

            return new PagedResult<MusicInfo>
            {
                CurrentPage = page,
                PageSize = pageSize,
                TotalItems = offset + items.Count,
                HasMore = items.Count >= pageSize,
                Items = items
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(
                "Apple Music search failed ({Storefront}): {ErrorType}",
                storefront, exception.GetType().Name);
            return PagedResult<MusicInfo>.Empty(page, pageSize);
        }
    }

    private static string ReadId(JsonElement item)
    {
        if (!item.TryGetProperty("trackId", out var element)) return "";
        return element.ValueKind switch
        {
            JsonValueKind.Number => element.GetInt64().ToString(CultureInfo.InvariantCulture),
            JsonValueKind.String => element.GetString()?.Trim() ?? "",
            _ => ""
        };
    }

    private static string ReadString(JsonElement item, string name) =>
        item.TryGetProperty(name, out var element) && element.ValueKind == JsonValueKind.String
            ? element.GetString()?.Trim() ?? ""
            : "";

    private static long ReadInt64(JsonElement item, string name) =>
        item.TryGetProperty(name, out var element) && element.ValueKind == JsonValueKind.Number
            && element.TryGetInt64(out var value)
            ? value
            : 0;

    private static string UpgradeArtwork(string url) =>
        url.Replace("100x100bb", "300x300bb", StringComparison.OrdinalIgnoreCase);
}
