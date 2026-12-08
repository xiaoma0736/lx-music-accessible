using System.Globalization;
using System.Text;
using Microsoft.Extensions.Logging;

namespace LXMusicAccessible.Core.MusicApi;

/// <summary>HLS 清单声明的加密方式。</summary>
public enum HlsEncryptionKind
{
    /// <summary>无加密，分片可直接拼接。</summary>
    None,

    /// <summary>Apple FairPlay（SAMPLE-AES + com.apple.streamingkeydelivery / skd://）。</summary>
    FairPlay,

    /// <summary>通用 SAMPLE-AES，密钥地址是普通 http(s)。</summary>
    SampleAes,

    /// <summary>AES-128 整片加密，需要逐片解密。</summary>
    Aes128
}

/// <summary>HLS 探测结果；<see cref="IsHls"/> 为 false 表示地址其实是普通音频文件。</summary>
public sealed record HlsProbeResult(
    bool IsHls,
    HlsEncryptionKind Encryption,
    int SegmentCount,
    bool FragmentedMp4)
{
    public static readonly HlsProbeResult NotHls = new(false, HlsEncryptionKind.None, 0, false);

    /// <summary>受 DRM 保护（FairPlay / SAMPLE-AES）：本机没有合法解密路径，不能当普通音频播放。</summary>
    public bool IsDrm => Encryption is HlsEncryptionKind.FairPlay or HlsEncryptionKind.SampleAes;

    /// <summary>是否可以直接下载分片并合成本地可播文件。</summary>
    public bool CanMaterialize =>
        IsHls && Encryption == HlsEncryptionKind.None && FragmentedMp4 && SegmentCount > 0;
}

/// <summary>一次 HLS 准备的结论；调用方据此区分“音源故障”和“内容不可播”。</summary>
public enum HlsOutcome
{
    /// <summary>地址其实不是清单，按普通音频处理。</summary>
    NotHls,

    /// <summary>已在本地合成为可播文件。</summary>
    Materialized,

    /// <summary>受 DRM 保护（FairPlay / SAMPLE-AES），本机没有合法解密路径。</summary>
    DrmProtected,

    /// <summary>清单可读，但分片封装或加密方式本机不支持（不是 DRM，也不是音源故障）。</summary>
    Unsupported,

    /// <summary>清单读取、解析或分片下载失败。</summary>
    Failed
}

/// <summary>
/// HLS 准备结果。<see cref="Path"/> 是本地合成文件，<see cref="Url"/> 是可直接播放的普通音频地址，
/// 两者互斥；<see cref="Probe"/> 保留清单探测结论供日志与测试使用。
/// </summary>
public sealed record HlsResolution(
    HlsOutcome Outcome,
    string? Path,
    string? Url,
    HlsProbeResult? Probe)
{
    public static HlsResolution NotHls(string url) =>
        new(HlsOutcome.NotHls, null, url, HlsProbeResult.NotHls);
}

public sealed record HlsVariant(Uri Uri, long Bandwidth);

public sealed record HlsSegment(Uri Uri, long Offset, long Length);

/// <summary>解析后的 HLS 清单（主清单只有 <see cref="Variants"/>，媒体清单只有 <see cref="Segments"/>）。</summary>
public sealed class HlsManifest
{
    public List<HlsVariant> Variants { get; } = [];
    public List<HlsSegment> Segments { get; } = [];
    public HlsEncryptionKind Encryption { get; private set; } = HlsEncryptionKind.None;
    public string EncryptionUri { get; private set; } = string.Empty;
    public Uri? InitUri { get; private set; }
    public long InitOffset { get; private set; }
    public long InitLength { get; private set; } = -1;

    public bool IsMaster => Variants.Count > 0 && Segments.Count == 0;

    public bool IsFragmentedMp4 => InitUri is not null && Segments.Count > 0;

    /// <summary>解析清单文本。<paramref name="baseUri"/> 用于解析相对地址。</summary>
    public static HlsManifest Parse(string text, Uri baseUri)
    {
        if (text is null) throw new ArgumentNullException(nameof(text));
        if (baseUri is null) throw new ArgumentNullException(nameof(baseUri));

        var manifest = new HlsManifest();
        var lines = text.TrimStart('\uFEFF')
            .Replace("\r\n", "\n")
            .Replace('\r', '\n')
            .Split('\n');
        var nextOffsets = new Dictionary<string, long>(StringComparer.Ordinal);
        string pendingVariant = string.Empty;
        long variantBandwidth = 0;
        long pendingLength = -1;
        long pendingOffset = -1;

        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;

            if (line.StartsWith("#EXT-X-STREAM-INF:", StringComparison.OrdinalIgnoreCase))
            {
                variantBandwidth = ParseLong(ReadAttribute(line, "BANDWIDTH"));
                pendingVariant = "*";
                continue;
            }

            if (line.StartsWith("#EXT-X-MAP:", StringComparison.OrdinalIgnoreCase))
            {
                var uri = ReadAttribute(line, "URI");
                if (uri.Length > 0) manifest.InitUri = Resolve(baseUri, uri);
                var range = ReadAttribute(line, "BYTERANGE");
                if (range.Length > 0 && TryParseRange(range, 0, out var mapLength, out var mapOffset))
                {
                    manifest.InitOffset = mapOffset;
                    manifest.InitLength = mapLength;
                }
                continue;
            }

            if (line.StartsWith("#EXT-X-KEY:", StringComparison.OrdinalIgnoreCase))
            {
                var method = ReadAttribute(line, "METHOD").Trim();
                if (method.Length == 0 || method.Equals("NONE", StringComparison.OrdinalIgnoreCase))
                {
                    manifest.Encryption = HlsEncryptionKind.None;
                    manifest.EncryptionUri = string.Empty;
                    continue;
                }

                var uri = ReadAttribute(line, "URI");
                var keyFormat = ReadAttribute(line, "KEYFORMAT");
                manifest.EncryptionUri = uri;
                if (keyFormat.IndexOf("streamingkeydelivery", StringComparison.OrdinalIgnoreCase) >= 0
                    || uri.StartsWith("skd://", StringComparison.OrdinalIgnoreCase))
                {
                    manifest.Encryption = HlsEncryptionKind.FairPlay;
                }
                else if (method.Equals("SAMPLE-AES", StringComparison.OrdinalIgnoreCase))
                {
                    manifest.Encryption = HlsEncryptionKind.SampleAes;
                }
                else
                {
                    manifest.Encryption = HlsEncryptionKind.Aes128;
                }
                continue;
            }

            if (line.StartsWith("#EXT-X-BYTERANGE:", StringComparison.OrdinalIgnoreCase))
            {
                var value = line.Substring(line.IndexOf(':') + 1);
                if (!TryParseRange(value, -1, out var length, out var offset))
                    throw new InvalidOperationException("HLS 分片字节范围无效");
                pendingLength = length;
                pendingOffset = offset;
                continue;
            }

            if (line[0] == '#') continue;

            var absolute = Resolve(baseUri, line);
            if (pendingVariant.Length > 0)
            {
                manifest.Variants.Add(new HlsVariant(absolute, variantBandwidth));
                pendingVariant = string.Empty;
                variantBandwidth = 0;
                continue;
            }

            var key = absolute.AbsoluteUri;
            if (pendingLength <= 0)
            {
                manifest.Segments.Add(new HlsSegment(absolute, 0, -1));
                pendingLength = -1;
                pendingOffset = -1;
                continue;
            }

            var start = pendingOffset >= 0
                ? pendingOffset
                : nextOffsets.TryGetValue(key, out var next) ? next : 0;
            manifest.Segments.Add(new HlsSegment(absolute, start, pendingLength));
            nextOffsets[key] = start + pendingLength;
            pendingLength = -1;
            pendingOffset = -1;
        }

        return manifest;
    }

    private static Uri Resolve(Uri baseUri, string value)
    {
        if (!Uri.TryCreate(baseUri, value, out var absolute))
            throw new InvalidOperationException("HLS 清单包含无效地址");
        return absolute;
    }

    private static long ParseLong(string value) =>
        long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ? parsed : 0;

    private static bool TryParseRange(string value, long defaultOffset, out long length, out long offset)
    {
        length = -1;
        offset = defaultOffset;
        var parts = (value ?? string.Empty).Trim().Split('@');
        if (!long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out length)
            || length <= 0)
            return false;
        if (parts.Length > 1
            && !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out offset))
            return false;
        return offset >= 0 || defaultOffset < 0;
    }

    /// <summary>读取 HLS 属性值；带引号取引号内，不带引号取到逗号为止（METHOD=SAMPLE-AES 这类）。</summary>
    private static string ReadAttribute(string line, string name)
    {
        var marker = name + "=";
        var index = line.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (index < 0) return string.Empty;
        index += marker.Length;
        if (index >= line.Length) return string.Empty;
        if (line[index] == '"')
        {
            var end = line.IndexOf('"', index + 1);
            return end < 0 ? string.Empty : line.Substring(index + 1, end - index - 1);
        }

        var comma = line.IndexOf(',', index);
        return (comma < 0 ? line.Substring(index) : line.Substring(index, comma - index)).Trim();
    }
}

/// <summary>
/// HLS 播放支持：识别清单、判定加密方式、把未加密的 fMP4 分片合成本地可播文件。
/// 受 FairPlay 保护的流不会被解密，只做明确识别并交给上层回退，避免把清单当音频硬解。
/// </summary>
public static class HlsPlayback
{
    private const int MaxManifestBytes = 2 * 1024 * 1024;
    private const long MaxMediaBytes = 96L * 1024 * 1024;
    private const int MaxVariantDepth = 2;
    private const int MaxParallelSegments = 4;
    private const int MaxInitBytes = 4 * 1024 * 1024;

    /// <summary>地址看起来是 HLS 清单（.m3u8）。</summary>
    public static bool IsHlsUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return false;
        var path = url.Split('?', '#')[0];
        return path.EndsWith(".m3u8", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>响应体看起来是 HLS 清单。</summary>
    public static bool LooksLikeManifest(ReadOnlySpan<byte> head)
    {
        // "#EXTM3U"
        ReadOnlySpan<byte> marker = stackalloc byte[] { 0x23, 0x45, 0x58, 0x54, 0x4D, 0x33, 0x55 };
        if (head.Length < marker.Length) return false;
        for (var i = 0; i < marker.Length; i++)
            if (head[i] != marker[i]) return false;
        return true;
    }

    public static bool LooksLikeManifest(string? text) =>
        text is not null && text.TrimStart('\uFEFF', ' ', '\t', '\r', '\n')
            .StartsWith("#EXTM3U", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 探测地址是否为 HLS 以及加密方式。返回 null 表示清单读取失败（调用方应放弃该地址，
    /// 而不是把它当普通音频交给播放器）。
    /// <paramref name="treatAsHls"/> 为 true 时不看扩展名：服务端已经明确声明这是 HLS，
    /// 地址不带 .m3u8 后缀也必须读一次内容再判断，否则清单会被当成音频交给播放器。
    /// </summary>
    public static async Task<HlsProbeResult?> ProbeAsync(
        string url,
        HttpClient httpClient,
        ILogger logger,
        CancellationToken cancellationToken,
        bool treatAsHls = false)
    {
        if (!treatAsHls && !IsHlsUrl(url)) return HlsProbeResult.NotHls;

        var (status, manifest) = await LoadAsync(url, "320k", httpClient, logger, cancellationToken)
            .ConfigureAwait(false);
        if (status == LoadStatus.NotManifest) return HlsProbeResult.NotHls;
        if (status != LoadStatus.Loaded || manifest is null) return null;
        return new HlsProbeResult(
            true,
            manifest.Encryption,
            manifest.Segments.Count,
            manifest.IsFragmentedMp4);
    }

    /// <summary>
    /// 一次读取清单并给出结论：不是清单就按普通音频返回原地址；受 DRM 保护明确拒绝；
    /// 未加密的 fMP4 在本地合成为 <c>.m4a</c>。清单只读一次，不再“先探测再重新拉一遍”。
    /// </summary>
    public static async Task<HlsResolution> PrepareAsync(
        string url,
        string cacheKey,
        string quality,
        HttpClient httpClient,
        ILogger logger,
        CancellationToken cancellationToken,
        bool treatAsHls = false)
    {
        if (string.IsNullOrWhiteSpace(url)) return new(HlsOutcome.Failed, null, null, null);
        if (!treatAsHls && !IsHlsUrl(url)) return HlsResolution.NotHls(url);

        var (status, manifest) = await LoadAsync(url, quality, httpClient, logger, cancellationToken)
            .ConfigureAwait(false);
        if (status == LoadStatus.NotManifest) return HlsResolution.NotHls(url);
        if (status != LoadStatus.Loaded || manifest is null)
            return new(HlsOutcome.Failed, null, null, null);

        var probe = new HlsProbeResult(
            true, manifest.Encryption, manifest.Segments.Count, manifest.IsFragmentedMp4);

        // FairPlay / SAMPLE-AES 需要授权密钥，本实现不做 DRM 规避，明确拒绝。
        if (manifest.Encryption is HlsEncryptionKind.FairPlay or HlsEncryptionKind.SampleAes)
        {
            logger.LogInformation(
                "HLS stream is DRM protected ({Encryption}), local assembly skipped", manifest.Encryption);
            return new(HlsOutcome.DrmProtected, null, null, probe);
        }

        // AES-128 是标准 HLS 加密而不是 DRM，但本实现没有逐片解密路径；如实归类为“不支持”，
        // 不要把它说成版权保护，否则用户会得到错误的原因。
        if (manifest.Encryption != HlsEncryptionKind.None)
        {
            logger.LogInformation(
                "HLS stream uses an unsupported encryption method ({Encryption})", manifest.Encryption);
            return new(HlsOutcome.Unsupported, null, null, probe);
        }

        if (!manifest.IsFragmentedMp4)
        {
            logger.LogInformation("HLS stream is not fragmented MP4, local assembly skipped");
            return new(HlsOutcome.Unsupported, null, null, probe);
        }

        var path = await AssembleAsync(
            manifest, cacheKey, quality, httpClient, logger, cancellationToken).ConfigureAwait(false);
        return path is null
            ? new(HlsOutcome.Failed, null, null, probe)
            : new(HlsOutcome.Materialized, path, null, probe);
    }

    /// <summary>
    /// 把未加密的 fMP4 HLS（EXT-X-MAP + 字节范围分片）合成为本地 .m4a 并返回路径。
    /// 加密流、TS 分片或下载失败返回 null。
    /// </summary>
    public static async Task<string?> MaterializeAsync(
        string url,
        string cacheKey,
        string quality,
        HttpClient httpClient,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        var (status, manifest) = await LoadAsync(url, quality, httpClient, logger, cancellationToken)
            .ConfigureAwait(false);
        if (status != LoadStatus.Loaded || manifest is null) return null;
        if (manifest.Encryption != HlsEncryptionKind.None)
        {
            logger.LogInformation("HLS stream is encrypted ({Encryption}), local assembly skipped", manifest.Encryption);
            return null;
        }
        if (!manifest.IsFragmentedMp4)
        {
            logger.LogInformation("HLS stream is not fragmented MP4, local assembly skipped");
            return null;
        }

        return await AssembleAsync(manifest, cacheKey, quality, httpClient, logger, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>按已解析的清单下载初始化段与全部媒体分片，按顺序写入本地 .m4a。</summary>
    private static async Task<string?> AssembleAsync(
        HlsManifest manifest,
        string cacheKey,
        string quality,
        HttpClient httpClient,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        var directory = Path.Combine(Path.GetTempPath(), "lxmusic-hls");
        try { Directory.CreateDirectory(directory); }
        catch (Exception exception)
        {
            logger.LogDebug("HLS cache directory unavailable: {ErrorType}", exception.GetType().Name);
            return null;
        }

        var safeKey = new string((cacheKey ?? string.Empty)
            .Select(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_' ? ch : '_').ToArray());
        if (safeKey.Length == 0) safeKey = "hls";
        var path = Path.Combine(directory, $"{safeKey}-{quality}.m4a");
        if (File.Exists(path) && new FileInfo(path).Length > 1024) return path;

        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var output = new FileStream(
                temporary, FileMode.Create, FileAccess.Write, FileShare.None, 128 * 1024))
            {
                var init = await FetchRangeAsync(
                    httpClient, manifest.InitUri!, manifest.InitOffset, manifest.InitLength,
                    MaxInitBytes, cancellationToken).ConfigureAwait(false);
                if (init is null) return null;
                await output.WriteAsync(init, 0, init.Length, cancellationToken).ConfigureAwait(false);

                long total = init.Length;
                // 分片按批次并发拉取、按顺序落盘：整轨下载从“每片一次往返”变成“每批一次往返”，
                // 这是 Apple Music 能在播放预算内完成合成的关键；批次内最多 4 片，内存占用有界。
                for (var start = 0; start < manifest.Segments.Count; start += MaxParallelSegments)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var batch = manifest.Segments
                        .Skip(start)
                        .Take(MaxParallelSegments)
                        .ToArray();
                    var remaining = (int)Math.Min(int.MaxValue, MaxMediaBytes - total);
                    if (remaining <= 0)
                    {
                        logger.LogInformation("HLS stream exceeds the local assembly budget");
                        return null;
                    }

                    var pending = batch
                        .Select(segment => FetchRangeAsync(
                            httpClient, segment.Uri, segment.Offset, segment.Length,
                            remaining, cancellationToken))
                        .ToArray();
                    byte[]?[] chunks;
                    try
                    {
                        chunks = await Task.WhenAll(pending).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception exception)
                    {
                        logger.LogWarning(
                            "HLS segment download failed ({ErrorType})", exception.GetType().Name);
                        return null;
                    }

                    foreach (var chunk in chunks)
                    {
                        if (chunk is null) return null;
                        total += chunk.Length;
                        if (total > MaxMediaBytes)
                        {
                            logger.LogInformation("HLS stream exceeds the local assembly budget");
                            return null;
                        }
                        await output.WriteAsync(chunk, 0, chunk.Length, cancellationToken)
                            .ConfigureAwait(false);
                    }
                }
            }

            if (File.Exists(path)) File.Delete(path);
            File.Move(temporary, path);
            // 每首 Apple 曲目都会留下一个合成文件，按 14 天 / 200 个文件回收。
            TempAudioCache.Prune(directory, TimeSpan.FromDays(14), 200);
            return path;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning("HLS assembly failed ({ErrorType})", exception.GetType().Name);
            return null;
        }
        finally
        {
            try { if (File.Exists(temporary)) File.Delete(temporary); }
            catch (Exception exception)
            {
                logger.LogDebug("HLS temporary file cleanup failed: {ErrorType}", exception.GetType().Name);
            }
        }
    }

    private enum LoadStatus
    {
        Loaded,
        NotManifest,
        Failed
    }

    /// <summary>读取清单；主清单按音质选择变体后递归读取（最多 <see cref="MaxVariantDepth"/> 层）。</summary>
    private static async Task<(LoadStatus Status, HlsManifest? Manifest)> LoadAsync(
        string url,
        string quality,
        HttpClient httpClient,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        var current = url;
        for (var depth = 0; depth <= MaxVariantDepth; depth++)
        {
            if (!Uri.TryCreate(current, UriKind.Absolute, out var uri)
                || !await ScriptNetworkClient.IsAllowedMediaUrlAsync(uri, cancellationToken).ConfigureAwait(false))
            {
                logger.LogWarning("HLS manifest address rejected");
                return (LoadStatus.Failed, null);
            }

            string text;
            try
            {
                text = await FetchTextAsync(httpClient, uri, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                logger.LogWarning("HLS manifest fetch failed ({ErrorType})", exception.GetType().Name);
                return (LoadStatus.Failed, null);
            }

            if (!LooksLikeManifest(text)) return (LoadStatus.NotManifest, null);
            HlsManifest manifest;
            try { manifest = HlsManifest.Parse(text, uri); }
            catch (Exception exception)
            {
                logger.LogWarning("HLS manifest parse failed ({ErrorType})", exception.GetType().Name);
                return (LoadStatus.Failed, null);
            }

            if (!manifest.IsMaster) return (LoadStatus.Loaded, manifest);
            var variant = SelectVariant(manifest, quality);
            if (variant is null) return (LoadStatus.Failed, null);
            current = variant.Uri.AbsoluteUri;
        }

        logger.LogWarning("HLS manifest nesting is too deep");
        return (LoadStatus.Failed, null);
    }

    /// <summary>按请求音质挑选变体：优先最接近且不超过目标的码率，目标为无损时取最高码率。</summary>
    public static HlsVariant? SelectVariant(HlsManifest manifest, string quality)
    {
        if (manifest.Variants.Count == 0) return null;
        var ordered = manifest.Variants.OrderBy(item => item.Bandwidth).ToList();
        var targetKbps = quality?.Trim().ToLowerInvariant() switch
        {
            "128k" => 128,
            "192k" => 192,
            "320k" => 320,
            "flac" or "hires" or "alac" or "master" => 10000,
            _ => 320
        };
        if (targetKbps >= 10000) return ordered[^1];
        var ceiling = (long)targetKbps * 1000 * 3 / 2;
        return ordered.LastOrDefault(item => item.Bandwidth <= ceiling) ?? ordered[0];
    }

    private static async Task<string> FetchTextAsync(
        HttpClient httpClient, Uri uri, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.TryAddWithoutValidation(
            "Accept", "application/vnd.apple.mpegurl, application/x-mpegURL, */*");
        using var response = await httpClient
            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token)
            .ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"HLS manifest HTTP {(int)response.StatusCode}");

        using var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int read;
        while ((read = await stream.ReadAsync(chunk, 0, chunk.Length, timeout.Token).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > MaxManifestBytes)
                throw new InvalidOperationException("HLS manifest is too large");
            buffer.Write(chunk, 0, read);
        }
        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    /// <summary>
    /// 读取字节范围。<paramref name="length"/> 小于 0 表示读取整个资源。
    /// 服务器忽略 Range 返回 200 时按偏移丢弃前缀，避免把别的分片拼进来。
    /// </summary>
    private static async Task<byte[]?> FetchRangeAsync(
        HttpClient httpClient,
        Uri uri,
        long offset,
        long length,
        int maxBytes,
        CancellationToken cancellationToken)
    {
        if (!await ScriptNetworkClient.IsAllowedMediaUrlAsync(uri, cancellationToken).ConfigureAwait(false))
            return null;
        if (offset < 0 || length == 0 || maxBytes <= 0) return null;

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(45));
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.TryAddWithoutValidation("Accept", "audio/mp4, application/octet-stream, */*");
        if (length > 0)
            request.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(offset, offset + length - 1);

        using var response = await httpClient
            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token)
            .ConfigureAwait(false);
        if (!response.IsSuccessStatusCode) return null;
        var isPartial = response.StatusCode == System.Net.HttpStatusCode.PartialContent;

        using var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
        if (!isPartial && offset > 0)
        {
            var skip = offset;
            var discard = new byte[16 * 1024];
            while (skip > 0)
            {
                var read = await stream.ReadAsync(
                    discard, 0, (int)Math.Min(discard.Length, skip), timeout.Token).ConfigureAwait(false);
                if (read <= 0) return null;
                skip -= read;
            }
        }

        var wanted = length > 0 ? length : maxBytes;
        if (wanted > maxBytes) wanted = maxBytes;
        using var result = new MemoryStream((int)Math.Min(wanted, 1024 * 1024));
        var buffer = new byte[64 * 1024];
        while (result.Length < wanted)
        {
            var read = await stream.ReadAsync(
                buffer, 0, (int)Math.Min(buffer.Length, wanted - result.Length), timeout.Token)
                .ConfigureAwait(false);
            if (read <= 0) break;
            result.Write(buffer, 0, read);
        }

        if (length > 0 && result.Length < length)
        {
            // 分片不完整属于下载失败，不是内容不可播；用 null 让上层归类为失败而不是 DRM。
            return null;
        }
        return result.ToArray();
    }
}
