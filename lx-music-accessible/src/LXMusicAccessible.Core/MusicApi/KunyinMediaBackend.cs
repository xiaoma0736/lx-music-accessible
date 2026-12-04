using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using LXMusicAccessible.Models;
using Microsoft.Extensions.Logging;

namespace LXMusicAccessible.Core.MusicApi;

/// <summary>
/// ikun / kunyin 的 App 播放协议。旧 LX 脚本走 /lx/url，服务端会返回“购买卡密”提示音频；
/// 永久卡密的真实取流接口是 POST /app/getUrl，卡密放在 JSON 的 authst 字段。
/// 协议参考：https://github.com/lumiliya2009/foo_lxmusic （KunyinMediaBackend）。
/// </summary>
public static class KunyinMediaBackend
{
    private const int MaxAttempts = 4;
    private static readonly TimeSpan MinInterval = TimeSpan.FromMilliseconds(150);
    private static readonly SemaphoreSlim ApiGate = new(1, 1);
    private static readonly object ClockGate = new();
    private static DateTime _lastStartUtc = DateTime.MinValue;
    private const int MaxAudioBytes = 64 * 1024 * 1024;

    private static readonly string[] EncryptedExtensions =
        [".mflac", ".mgg", ".mgg0", ".mgg1", ".qmc0", ".qmc2", ".qmc3", ".qmcflac"];

    public sealed record Endpoints(string Origin, string Key);

    /// <summary>解析结果分类；只有 <see cref="Failed"/> / <see cref="LicenseFailure"/> 才算音源故障。</summary>
    public enum KunyinOutcome
    {
        /// <summary>拿到了可播地址或本地文件。</summary>
        Resolved,

        /// <summary>平台或参数不受支持，没有发起请求。</summary>
        Unsupported,

        /// <summary>卡密无效或已过期。</summary>
        LicenseFailure,

        /// <summary>曲目受 DRM 保护（Apple FairPlay），本机无法直接播放。</summary>
        DrmProtected,

        /// <summary>网络、限流或响应异常。</summary>
        Failed
    }

    public sealed record KunyinResolution(string? Url, KunyinOutcome Outcome)
    {
        public static readonly KunyinResolution Unsupported = new(null, KunyinOutcome.Unsupported);
        public static readonly KunyinResolution LicenseFailure = new(null, KunyinOutcome.LicenseFailure);
        public static readonly KunyinResolution DrmProtected = new(null, KunyinOutcome.DrmProtected);
        public static readonly KunyinResolution Failed = new(null, KunyinOutcome.Failed);
    }

    /// <summary>从脚本声明中提取 API_URL / API_KEY，并确认它确实是 ikun 系音源。</summary>
    public static Endpoints? GetEndpoints(LxScriptInfo? script)
    {
        if (script is null) return null;
        var origin = script.ApiUrl?.Trim() ?? "";
        var key = script.ApiKey?.Trim() ?? "";
        if (origin.Length == 0 || key.Length == 0
            || !Uri.TryCreate(origin, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps)
            return null;
        var identity = string.Join(" ",
            script.Name, script.Author, script.SourceUrl, script.ApiUrl);
        if (!IsKunyinIdentity(identity)) return null;
        return new Endpoints(uri.GetLeftPart(UriPartial.Authority).TrimEnd('/'), key);
    }

    public static bool CanResolve(LxScriptInfo? script)
    {
        var endpoints = GetEndpoints(script);
        return endpoints is not null && script!.SupportedSources.Any(item => PlatformId(item) is not null);
    }

    public static bool IsKunyinIdentity(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        text = text.ToLowerInvariant();
        return text.Contains("ikun") || text.Contains("iqon") || text.Contains("kunyin") ||
               text.Contains("爱坤") || text.Contains("c.wwwweb.top");
    }

    /// <summary>把应用平台 ID 映射到 /app/getUrl 的 platform 字段；不支持的平台返回 null。</summary>
    public static string? PlatformId(string source)
    {
        if (string.IsNullOrWhiteSpace(source)) return null;
        return source.Trim().ToLowerInvariant() switch
        {
            "qq" or "tx" => "qq",
            "kg" or "kugou" => "kugou",
            "netease" or "wy" => "wyy",
            "kw" or "kuwo" => "kuwo",
            "apple" or "am" => "apple",
            "qishui" or "qs" or "sd" => "qishui",
            _ => null
        };
    }

    /// <summary>ikun 接受的音质档位；未知档位退回 320k。</summary>
    public static string QualityId(string quality)
    {
        if (string.IsNullOrWhiteSpace(quality)) return "320k";
        var value = quality.Trim().ToLowerInvariant();
        return value is "128k" or "320k" or "flac" or "hires" or "atmos" or "master"
            ? value
            : "320k";
    }

    /// <summary>按平台选用正确的歌曲标识，避免用网易 ID 去查 QQ 导致串歌。</summary>
    public static string MusicId(MusicInfo? music, string musicId, string source)
    {
        var platform = PlatformId(source);
        var value = platform switch
        {
            "qq" => FirstNonEmpty(music?.Songmid, music?.Id, musicId),
            "kugou" => FirstNonEmpty(music?.Hash, music?.Id, musicId),
            "kuwo" => FirstNonEmpty(music?.Id, musicId),
            _ => FirstNonEmpty(music?.Id, musicId)
        };
        value = (value ?? "").Trim();
        if (platform == "kuwo" && value.StartsWith("MUSIC_", StringComparison.OrdinalIgnoreCase))
            value = value.Substring(6);
        return value;
    }

    private static string FirstNonEmpty(params string?[] values)
    {
        foreach (var value in values)
            if (!string.IsNullOrWhiteSpace(value)) return value!;
        return "";
    }

    /// <summary>
    /// 解析播放地址。命中返回可直接交给 BASS 的 URL 或已解密的本地文件路径；
    /// 卡密无效、限流失败或接口异常返回 null（调用方应跳过该脚本，不再执行旧 /lx/url 脚本）。
    /// </summary>
    public static async Task<string?> TryResolveAsync(
        LxScriptInfo script,
        MusicInfo? music,
        string musicId,
        string source,
        string quality,
        HttpClient httpClient,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        var resolution = await ResolveAsync(
            script, music, musicId, source, quality, httpClient, logger, cancellationToken)
            .ConfigureAwait(false);
        return resolution.Url;
    }

    /// <summary>
    /// 解析播放地址，并给出失败分类。调用方据此区分“音源故障”和“内容不可播”，
    /// 避免因为播放 DRM 曲目把正常音源当成故障降级。
    /// </summary>
    public static async Task<KunyinResolution> ResolveAsync(
        LxScriptInfo script,
        MusicInfo? music,
        string musicId,
        string source,
        string quality,
        HttpClient httpClient,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        if (httpClient is null) throw new ArgumentNullException(nameof(httpClient));
        var platform = PlatformId(source);
        var endpoints = GetEndpoints(script);
        if (platform is null || endpoints is null) return KunyinResolution.Unsupported;
        var id = MusicId(music, musicId, source);
        if (id.Length == 0) return KunyinResolution.Unsupported;

        var body = JsonSerializer.Serialize(new
        {
            platform,
            musicId = id,
            quality = QualityId(quality),
            authst = endpoints.Key
        });

        var response = await SendWithRetryAsync(
            httpClient, endpoints.Origin + "/app/getUrl", body, logger, cancellationToken)
            .ConfigureAwait(false);
        if (response is null || response.StatusCode is < 200 or >= 300) return KunyinResolution.Failed;

        string payload;
        try
        {
            payload = Encoding.UTF8.GetString(response.ContentBytes);
        }
        catch (Exception exception)
        {
            logger.LogDebug("ikun getUrl response decode failed: {ErrorType}", exception.GetType().Name);
            return KunyinResolution.Failed;
        }

        try
        {
            using var document = JsonDocument.Parse(payload.TrimStart('\uFEFF'));
            var root = document.RootElement;
            var code = root.TryGetProperty("code", out var codeElement)
                ? codeElement.ValueKind switch
                {
                    JsonValueKind.Number => codeElement.GetInt32(),
                    JsonValueKind.String => int.TryParse(codeElement.GetString(), out var parsed) ? parsed : 0,
                    _ => 0
                }
                : 0;
            if (code is 401 or 403)
            {
                logger.LogWarning("ikun getUrl reports license failure");
                return KunyinResolution.LicenseFailure;
            }
            if (code != 200) return KunyinResolution.Failed;
            var url = root.TryGetProperty("url", out var urlElement) && urlElement.ValueKind == JsonValueKind.String
                ? urlElement.GetString()
                : null;
            if (string.IsNullOrWhiteSpace(url)) return KunyinResolution.Failed;
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
                || !await ScriptNetworkClient.IsAllowedMediaUrlAsync(uri, cancellationToken).ConfigureAwait(false))
                return KunyinResolution.Failed;

            // Apple Music 走 HLS：未加密的可以本地合成后播放；FairPlay 受 DRM 保护，
            // 本机没有合法解密路径，这里明确拒绝，避免把清单当音频下载后长时间卡住。
            var kind = root.TryGetProperty("kind", out var kindElement)
                && kindElement.ValueKind == JsonValueKind.String
                ? kindElement.GetString() ?? ""
                : "";
            if (HlsPlayback.IsHlsUrl(url)
                || kind.IndexOf("hls", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                var hls = await ResolveHlsAsync(
                    url, id, QualityId(quality), httpClient, logger, cancellationToken)
                    .ConfigureAwait(false);
                return hls;
            }

            var ekey = root.TryGetProperty("ekey", out var ekeyElement) && ekeyElement.ValueKind == JsonValueKind.String
                ? ekeyElement.GetString()
                : null;
            if (!string.IsNullOrWhiteSpace(ekey) && IsEncryptedContainer(uri.AbsolutePath))
            {
                var path = await DownloadDecryptedAsync(
                    httpClient, url, ekey!, id, QualityId(quality), logger, cancellationToken)
                    .ConfigureAwait(false);
                return path is null ? KunyinResolution.Failed : new KunyinResolution(path, KunyinOutcome.Resolved);
            }

            return new KunyinResolution(url, KunyinOutcome.Resolved);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception exception)
        {
            logger.LogDebug("ikun getUrl response parse failed: {ErrorType}", exception.GetType().Name);
            return KunyinResolution.Failed;
        }
    }

    /// <summary>处理 HLS 返回：受 DRM 保护直接拒绝，未加密则合成为本地文件。</summary>
    private static async Task<KunyinResolution> ResolveHlsAsync(
        string url,
        string musicId,
        string quality,
        HttpClient httpClient,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        var probe = await HlsPlayback.ProbeAsync(url, httpClient, logger, cancellationToken)
            .ConfigureAwait(false);
        if (probe is null) return KunyinResolution.Failed;
        if (!probe.IsHls)
        {
            // 地址不是清单，按普通音频处理
            return new KunyinResolution(url, KunyinOutcome.Resolved);
        }
        if (probe.IsDrm)
        {
            logger.LogInformation(
                "ikun HLS stream is DRM protected ({Encryption}), playback skipped",
                probe.Encryption);
            return KunyinResolution.DrmProtected;
        }

        var path = await HlsPlayback.MaterializeAsync(
            url, musicId, quality, httpClient, logger, cancellationToken).ConfigureAwait(false);
        if (path is not null) return new KunyinResolution(path, KunyinOutcome.Resolved);

        logger.LogInformation("ikun HLS stream could not be assembled locally");
        return KunyinResolution.DrmProtected;
    }

    private static async Task<GetUrlResponse?> SendWithRetryAsync(
        HttpClient httpClient,
        string url,
        string body,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        await ApiGate.WaitAsync(cancellationToken);
        try
        {
            for (var attempt = 0; attempt < MaxAttempts; attempt++)
            {
                await WaitForIntervalAsync(cancellationToken);
                using var request = new HttpRequestMessage(HttpMethod.Post, url);
                request.Headers.TryAddWithoutValidation("Accept", "");
                request.Headers.TryAddWithoutValidation("User-Agent", "okhttp/5.5.1");
                request.Content = new StringContent(body, Encoding.UTF8, "application/json");
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(45));
                using var response = await httpClient.SendAsync(
                    request, HttpCompletionOption.ResponseContentRead, timeout.Token);
                var bytes = await response.Content.ReadAsByteArrayAsync();
                var text = Encoding.UTF8.GetString(bytes);
                var rateLimited = (int)response.StatusCode == 429
                    || text.IndexOf("频繁", StringComparison.Ordinal) >= 0
                    || text.IndexOf("Too Many", StringComparison.OrdinalIgnoreCase) >= 0
                    || text.IndexOf("rate limit", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!rateLimited || attempt + 1 >= MaxAttempts)
                    return new((int)response.StatusCode, bytes,
                        response.Headers.TryGetValues("Retry-After", out var values)
                            ? values.FirstOrDefault()
                            : null);
                var delay = RetryDelay(response.Headers.TryGetValues("Retry-After", out var retry)
                    ? retry.FirstOrDefault()
                    : null, attempt);
                logger.LogDebug("ikun getUrl rate limited, retry in {Delay}", delay);
                await Task.Delay(delay, cancellationToken);
            }
            return null;
        }
        finally
        {
            ApiGate.Release();
        }
    }

    private static async Task WaitForIntervalAsync(CancellationToken cancellationToken)
    {
        int delayMs;
        lock (ClockGate)
        {
            var next = _lastStartUtc + MinInterval;
            delayMs = next > DateTime.UtcNow ? (int)(next - DateTime.UtcNow).TotalMilliseconds + 1 : 0;
            _lastStartUtc = DateTime.UtcNow.AddMilliseconds(delayMs);
        }
        if (delayMs > 0) await Task.Delay(delayMs, cancellationToken);
    }

    private static TimeSpan RetryDelay(string? retryAfter, int attempt)
    {
        if (int.TryParse(retryAfter, out var seconds) && seconds > 0)
            return TimeSpan.FromSeconds(Math.Min(20, seconds));
        return TimeSpan.FromMilliseconds(Math.Min(8000, 500 * (1 << Math.Min(attempt, 4))));
    }

    private static bool IsEncryptedContainer(string path) =>
        EncryptedExtensions.Any(extension => path.EndsWith(extension, StringComparison.OrdinalIgnoreCase));

    private static async Task<string?> DownloadDecryptedAsync(
        HttpClient httpClient,
        string url,
        string ekey,
        string musicId,
        string quality,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        var directory = Path.Combine(Path.GetTempPath(), "lxmusic-kunyin");
        Directory.CreateDirectory(directory);
        var safeId = new string(musicId.Select(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_' ? ch : '_').ToArray());
        if (safeId.Length == 0)
        {
            using var sha = SHA256.Create();
            var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(url));
            safeId = BitConverter.ToString(hash).Replace("-", "").Substring(0, 16);
        }
        var finalPath = Path.Combine(directory, $"{safeId}-{quality}.decrypted");
        if (File.Exists(finalPath) && new FileInfo(finalPath).Length > 1024) return finalPath;

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(60));
        using var response = await httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        if (!response.IsSuccessStatusCode) return null;
        if (response.Content.Headers.ContentLength is long len && len > MaxAudioBytes) return null;
        using var input = await response.Content.ReadAsStreamAsync();
        using var buffer = new MemoryStream(Math.Min(MaxAudioBytes, 1024 * 1024));
        var chunk = new byte[81920];
        int read;
        while ((read = await input.ReadAsync(chunk, 0, chunk.Length, timeout.Token)) > 0)
        {
            if (buffer.Length + read > MaxAudioBytes) return null;
            buffer.Write(chunk, 0, read);
        }
        var encrypted = buffer.ToArray();
        var decrypted = new KunyinMflacCrypto(ekey).Decrypt(encrypted);
        var extension = KunyinMflacCrypto.DetectExtension(decrypted);
        if (extension == ".audio")
        {
            logger.LogWarning("ikun encrypted audio decrypted to an unknown format");
            return null;
        }
        finalPath = Path.ChangeExtension(finalPath, extension);
        var temporary = finalPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temporary, decrypted);
            if (File.Exists(finalPath)) File.Delete(finalPath);
            File.Move(temporary, finalPath);
            TempAudioCache.Prune(directory, TimeSpan.FromDays(30), 300);
            return finalPath;
        }
        finally
        {
            try { if (File.Exists(temporary)) File.Delete(temporary); }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // 临时文件清理失败不影响已完成的解密结果。
            }
        }
    }

    private sealed record GetUrlResponse(int StatusCode, byte[] ContentBytes, string? RetryAfter);
}
