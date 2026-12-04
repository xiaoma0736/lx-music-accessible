using System.Text.RegularExpressions;
using System.Text.Json;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using LXMusicAccessible.Models;

namespace LXMusicAccessible.Core.MusicApi;

/// <summary>
/// 外部音源脚本加载器 — 解析 LX Music 源脚本（huibq/flower/聆澜等）
/// 脚本格式：define API_URL + API_KEY + handleGetMusicUrl(action)
/// </summary>
public class ScriptMusicSource : IDisposable
{
    private readonly ILogger<ScriptMusicSource> _logger;
    private readonly ScriptNetworkClient _networkClient;
    private readonly bool _ownsNetworkClient;
    private readonly Dictionary<string, LxScriptInfo> _scripts = new();
    private readonly Dictionary<string, JsonMusicSource> _jsonSources = new();

    public string? LastFailureCode { get; private set; }

    public ScriptMusicSource(ILogger<ScriptMusicSource> logger)
        : this(logger, new ScriptNetworkClient(), ownsNetworkClient: true)
    {
    }

    public ScriptMusicSource(ILogger<ScriptMusicSource> logger, HttpMessageHandler handler)
        : this(logger, new ScriptNetworkClient(handler), ownsNetworkClient: true)
    {
    }

    public ScriptMusicSource(
        ILogger<ScriptMusicSource> logger,
        ScriptNetworkClient networkClient)
        : this(logger, networkClient, ownsNetworkClient: false)
    {
    }

    private ScriptMusicSource(
        ILogger<ScriptMusicSource> logger,
        ScriptNetworkClient networkClient,
        bool ownsNetworkClient)
    {
        _logger = logger;
        _networkClient = networkClient;
        _ownsNetworkClient = ownsNetworkClient;
    }

    // ================================================================
    //  内置预设源
    // ================================================================

    // ================================================================
    //  加载脚本
    // ================================================================

    /// <summary>下载并解析到暂存对象，不注册也不执行。</summary>
    public async Task<LxScriptInfo?> StageFromUrlAsync(
        string url,
        string sourceId,
        CancellationToken cancellationToken = default)
    {
        LastFailureCode = null;
        try
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
                throw new ScriptNetworkException("url_invalid");
            _logger.LogInformation("暂存网络音源脚本: {Host}", uri.IdnHost);
            var scriptContent = await _networkClient.GetScriptAsync(uri, cancellationToken);
            return ParseLxScript(scriptContent, sourceId, url, false);
        }
        catch (OperationCanceledException) { throw; }
        catch (ScriptNetworkException ex)
        {
            LastFailureCode = ex.Code;
            _logger.LogWarning("网络脚本暂存被拒绝: {Code}", ex.Code);
            return null;
        }
        catch (Exception ex)
        {
            LastFailureCode = ClassifyDownloadFailure(ex);
            _logger.LogError(ex, "暂存网络脚本失败: {Code}", LastFailureCode);
            return null;
        }
    }

    /// <summary>
    /// 把下载阶段的异常归类为可播报的失败码。
    /// 传输层故障（TLS 握手被拒、连接重置、DNS 无解析）必须与脚本本身的问题区分开，
    /// 否则界面只能给出“请检查脚本格式”这种误导性指引。
    /// </summary>
    private static string ClassifyDownloadFailure(Exception exception)
    {
        // 第一遍：显式的 TLS 证据优先。schannel 握手被对端关闭时，外层 WebException 的
        // Status 往往只是笼统的 ConnectFailure/UnknownError，真正的线索在内层 IOException
        // 的消息里。若先按外层状态码返回，就会把证书/服务端下线误报成普通网络不通。
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is ScriptNetworkException network) return network.Code;
            if (current is System.Net.WebException { Status: System.Net.WebExceptionStatus.TrustFailure
                or System.Net.WebExceptionStatus.SecureChannelFailure })
                return "tls_handshake_failed";
            if (IsTlsFailure(current.Message)) return "tls_handshake_failed";
        }

        // 第二遍：结构化的传输层状态码。
        for (var current = exception; current is not null; current = current.InnerException)
        {
            switch (current)
            {
                case System.Net.Sockets.SocketException socket:
                    return socket.SocketErrorCode switch
                    {
                        System.Net.Sockets.SocketError.HostNotFound
                            or System.Net.Sockets.SocketError.NoData => "dns_resolution_failed",
                        System.Net.Sockets.SocketError.TimedOut => "request_timeout",
                        _ => "network_unreachable"
                    };
                case System.Net.WebException web:
                    return web.Status switch
                    {
                        System.Net.WebExceptionStatus.NameResolutionFailure => "dns_resolution_failed",
                        System.Net.WebExceptionStatus.Timeout => "request_timeout",
                        _ => "network_unreachable"
                    };
            }
        }

        return "script_stage_failed";
    }

    /// <summary>
    /// schannel 在握手被对端关闭时不会给出结构化状态码，只能从消息文本识别。
    /// 覆盖中英文两种本地化措辞，避免误判成脚本格式问题。
    /// </summary>
    private static bool IsTlsFailure(string? message)
    {
        if (string.IsNullOrEmpty(message)) return false;
        return message.IndexOf("身份验证失败", StringComparison.Ordinal) >= 0
            || message.IndexOf("authentication failed", StringComparison.OrdinalIgnoreCase) >= 0
            || message.IndexOf("SSL", StringComparison.OrdinalIgnoreCase) >= 0
            || message.IndexOf("TLS", StringComparison.OrdinalIgnoreCase) >= 0
            || message.IndexOf("secure channel", StringComparison.OrdinalIgnoreCase) >= 0
            || message.IndexOf("安全通道", StringComparison.Ordinal) >= 0;
    }

    /// <summary>读取并解析到暂存对象，不注册也不执行。</summary>
    public async Task<LxScriptInfo?> StageFromFileAsync(
        string filePath,
        string sourceId,
        CancellationToken cancellationToken = default)
    {
        LastFailureCode = null;
        try
        {
            _logger.LogInformation("暂存本地音源脚本: {Path}", filePath);
            using var stream = new FileStream(
                filePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                bufferSize: 16 * 1024,
                useAsync: true);
            var bytes = await ScriptNetworkClient.ReadBoundedAsync(
                stream,
                ScriptNetworkClient.MaxScriptBytes,
                "script_limit_exceeded",
                cancellationToken);
            var scriptContent = new UTF8Encoding(false, true).GetString(bytes);
            return ParseLxScript(scriptContent, sourceId, filePath, true);
        }
        catch (OperationCanceledException) { throw; }
        catch (ScriptNetworkException ex)
        {
            LastFailureCode = ex.Code;
            _logger.LogWarning("本地脚本暂存被拒绝: {Code}", ex.Code);
            return null;
        }
        catch (Exception ex)
        {
            LastFailureCode = ex is DecoderFallbackException
                ? "script_encoding_invalid"
                : "script_stage_failed";
            _logger.LogError(ex, "暂存本地脚本失败: {Path}", filePath);
            return null;
        }
    }

    /// <summary>解析已取得的内容到暂存对象，不注册也不执行。</summary>
    public LxScriptInfo? StageFromContent(string content, string sourceId, string source, bool isLocal)
    {
        LastFailureCode = null;
        try
        {
            if (Encoding.UTF8.GetByteCount(content) > ScriptNetworkClient.MaxScriptBytes)
                throw new ScriptNetworkException("script_limit_exceeded");
            return ParseLxScript(content, sourceId, source, isLocal);
        }
        catch (ScriptNetworkException ex)
        {
            LastFailureCode = ex.Code;
            _logger.LogWarning("脚本内容暂存被拒绝: {Code}", ex.Code);
            return null;
        }
        catch (JsonSourceManifestException ex)
        {
            LastFailureCode = ex.Code;
            _logger.LogWarning("JSON 音源暂存被拒绝: {Code}", ex.Code);
            return null;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "暂存脚本内容失败: {SourceId}", sourceId);
            return null;
        }
    }

    public async Task<LxScriptInfo?> StageBundledAsync(
        string resourceName,
        string sourceId,
        CancellationToken cancellationToken = default)
    {
        using var stream = typeof(ScriptMusicSource).Assembly.GetManifestResourceStream(resourceName);
        if (stream is null) return null;
        var bytes = await ScriptNetworkClient.ReadBoundedAsync(
            stream,
            ScriptNetworkClient.MaxScriptBytes,
            "script_limit_exceeded",
            cancellationToken);
        var content = new UTF8Encoding(false, true).GetString(bytes);
        return StageFromContent(content, sourceId, $"bundle://{resourceName}", true);
    }

    /// <summary>只有内容摘要匹配的暂存对象才能进入运行时注册表。</summary>
    public bool RegisterVerified(LxScriptInfo info, string expectedSha256)
    {
        if (info is null || string.IsNullOrEmpty(info.Id) || string.IsNullOrEmpty(info.RawScript)) return false;
        var actual = ComputeSha256(info.RawScript);
        if (!string.Equals(actual, expectedSha256, StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogWarning("拒绝注册摘要不匹配的脚本: {SourceId}", info.Id);
            return false;
        }

        _scripts[info.Id] = info;
        if (info.Kind is LxSourceType.JsonManifest && info.JsonSource is not null)
            _jsonSources[info.Id] = new JsonMusicSource(info.JsonSource, _networkClient, _logger);
        else
            _jsonSources.Remove(info.Id);
        _logger.LogInformation("已注册验证脚本: {Name} v{Version} SHA256={Sha256}",
            info.Name, info.Version, actual);
        return true;
    }

    public static string ComputeSha256(string content)
        => FrameworkCompatibility.ToHexString(FrameworkCompatibility.HashData(
            Encoding.UTF8.GetBytes(content.ReplaceLineEndings("\n")))).ToLowerInvariant();

    // ================================================================
    //  脚本解析
    // ================================================================

    private LxScriptInfo? ParseLxScript(string script, string sourceId, string source, bool isLocal)
    {
        var trimmedScript = script.TrimStart();
        if (trimmedScript.StartsWith("{", StringComparison.Ordinal) || trimmedScript.StartsWith("[", StringComparison.Ordinal))
        {
            var manifest = JsonSourceDefinitionParser.Parse(script);
            var jsonInfo = new LxScriptInfo
            {
                Id = sourceId,
                SourceUrl = source,
                IsLocal = isLocal,
                LoadedAt = DateTime.Now,
                RawScript = script,
                Kind = LxSourceType.JsonManifest,
                Name = manifest.Name,
                Version = manifest.Version,
                Author = manifest.Author,
                Homepage = manifest.Homepage,
                Description = manifest.Description,
                JsonSource = manifest,
                SupportedSources = manifest.Platforms.Keys.Select(MapSourceId)
                    .Where(mappedSource => mappedSource is not null)
                    .Select(mappedSource => mappedSource!)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList()
            };
            foreach (var (platform, definition) in manifest.Platforms)
            {
                var mappedPlatform = MapSourceId(platform);
                if (mappedPlatform is null) continue;
                jsonInfo.QualityMap[mappedPlatform] = definition.Url?.Qualities.Keys
                    .Select(MapQuality)
                    .Where(mappedQuality => mappedQuality is not null)
                    .Select(mappedQuality => mappedQuality!)
                    .ToList() ?? [];
                var actions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (definition.Url is not null) actions.Add("musicUrl");
                if (definition.Lyric is not null) actions.Add("lyric");
                if (definition.Pic is not null) actions.Add("pic");
                if (actions.Count > 0) jsonInfo.ActionMap[mappedPlatform] = actions;
                };
            return jsonInfo;
        }
        var info = new LxScriptInfo
        {
            Id = sourceId,
            SourceUrl = source,
            IsLocal = isLocal,
            LoadedAt = DateTime.Now,
            RawScript = script
        };

        // 1. 提取元信息
        var nameMatch = Regex.Match(script, @"@name\s+(.+?)(?:\n|\*\/)", RegexOptions.Singleline);
        info.Name = nameMatch.Success ? nameMatch.Groups[1].Value.Trim() : sourceId;

        var verMatch = Regex.Match(script, @"@version\s+v?([\d.]+)");
        info.Version = verMatch.Success ? verMatch.Groups[1].Value : "?";

        var descMatch = Regex.Match(script, @"@description\s+(.+?)(?:\n|\*\/)", RegexOptions.Singleline);
        info.Description = descMatch.Success ? descMatch.Groups[1].Value.Trim() : "";
        var authorMatch = Regex.Match(script, @"@author\s+(.+?)(?:\n|\*\/)", RegexOptions.Singleline);
        info.Author = authorMatch.Success ? authorMatch.Groups[1].Value.Trim() : "";
        var homepageMatch = Regex.Match(script, @"@homepage\s+(.+?)(?:\n|\*\/)", RegexOptions.Singleline);
        info.Homepage = homepageMatch.Success ? homepageMatch.Groups[1].Value.Trim() : "";

        // 2. 提取 API_URL（宽松：混淆脚本常无 API_URL，交由 LxScriptEngine 执行，正则路径自动跳过）
        var apiUrlMatch = Regex.Match(script, @"(?:const|let|var)\s+API_URL\s*=\s*(?:[`""'])([^`""']+)(?:[`""'])");
        info.ApiUrl = apiUrlMatch.Success ? apiUrlMatch.Groups[1].Value : "";

        // 3. 提取 API_KEY：兼容 const/let/var 与单双引号/模板字符串；脚本混淆时回退到导入 URL 上的 key。
        var apiKeyMatch = Regex.Match(
            script,
            @"(?:const|let|var)\s+API_KEY\s*=\s*[`""']([^`""']+)[`""']");
        info.ApiKey = apiKeyMatch.Success ? apiKeyMatch.Groups[1].Value : ExtractKeyFromUrl(source);

        // 4. 提取 MUSIC_QUALITY → 支持的音乐源列表（兼容字面量对象与 JSON.parse('{...}') 两种写法）
        var qualityBlock = ExtractMusicQualityBlock(script);
        if (qualityBlock != null)
        {
            // 带引号 & 不带引号的键名兼容
            var keys = Regex.Matches(qualityBlock, @"""?(\w+)""?\s*:");
            info.SupportedSources = keys.Cast<System.Text.RegularExpressions.Match>().Select(m => MapSourceId(m.Groups[1].Value)).Where(s => s != null && s != "github" && s != "git").Select(s => s!).Distinct().ToList();
        }

        // 5. 提取 URL 模式 —— 找到 handleGetMusicUrl 中的请求URL模式
        // 模式A: `${API_URL}/url/${source}/${songId}/${quality}`  (huibq)
        // 模式B: `${API_URL}/url?source=${source}&songId=${songId}&quality=${quality}` (聆澜)
        // 模式C: `${API_URL}?source=${source}&id=${songId}&quality=${quality}`
        if (Regex.IsMatch(script, @"\$\{API_URL\}/url/\$\{source\}/\$\{songId\}"))
            info.UrlPattern = LxUrlPattern.PathSegments;
        else if (Regex.IsMatch(script, @"songId=\$\{songId\}") || Regex.IsMatch(script, @"songId=\$\{musicInfo"))
            info.UrlPattern = LxUrlPattern.QueryString;
        else if (Regex.IsMatch(script, @"id=\$\{songId\}"))
            info.UrlPattern = LxUrlPattern.QueryStringId;
        else
            info.UrlPattern = LxUrlPattern.None;  // 无法识别模式，交由 Jint 执行

        // 6. 提取质量映射（限定在 MUSIC_QUALITY 块内，避免误匹配其他对象）
        if (qualityBlock != null)
        {
            var sourceMapRegex = new Regex(@"""?(\w+)""?\s*:\s*\[([^\]]+)\]");
            foreach (Match m in sourceMapRegex.Matches(qualityBlock))
            {
                var src = MapSourceId(m.Groups[1].Value);
                if (src != null)
                {
                    var qualities = m.Groups[2].Value.Split(',')
                        .Select(q => q.Trim().Trim('"', '\''))
                        .Where(q => q.Length > 0)
                        .ToList();
                    // 同一应用源可能有多个 LX 别名（如 qs/sd → qishui），累加而不是覆盖。
                    if (!info.QualityMap.TryGetValue(src, out var existingQualities))
                        info.QualityMap[src] = existingQualities = [];
                    foreach (var quality in qualities)
                        if (!existingQualities.Contains(quality, StringComparer.OrdinalIgnoreCase))
                            existingQualities.Add(quality);
                }
            }
        }
        return info;
    }

    /// <summary>从指定起始位置（左大括号索引）提取平衡的 {...} 块</summary>
    private static string ExtractBalancedBraces(string script, int openBraceIndex)
    {
        if (openBraceIndex < 0 || openBraceIndex >= script.Length || script[openBraceIndex] != '{') return "";
        int depth = 0;
        for (int i = openBraceIndex; i < script.Length; i++)
        {
            if (script[i] == '{') depth++;
            else if (script[i] == '}') { depth--; if (depth == 0) return script.Substring(openBraceIndex, i - openBraceIndex + 1); }
        }
        return "";
    }

    /// <summary>提取 MUSIC_QUALITY 的值块：兼容字面量对象 `MUSIC_QUALITY = { ... }` 与 `MUSIC_QUALITY = JSON.parse('{...}')`；找不到返回 null</summary>
    private static string? ExtractMusicQualityBlock(string script)
    {
        // 形式1：MUSIC_QUALITY = { ... }
        var literalMatch = Regex.Match(script, @"MUSIC_QUALITY\s*=\s*\{", RegexOptions.Singleline);
        if (literalMatch.Success)
            return ExtractBalancedBraces(script, literalMatch.Index + literalMatch.Length - 1);

        // 形式2：MUSIC_QUALITY = JSON.parse('{...}') / JSON.parse("{...}")（IKUN 等付费脚本）
        var jsonMatch = Regex.Match(script, @"MUSIC_QUALITY\s*=\s*JSON\.parse\(\s*['""]\s*\{", RegexOptions.Singleline);
        if (jsonMatch.Success)
            return ExtractBalancedBraces(script, jsonMatch.Index + jsonMatch.Length - 1);

        return null;
    }


    // ================================================================
    //  获取播放 URL
    // ================================================================

    /// <summary>通过脚本源获取播放 URL</summary>
    public async Task<string?> GetPlayUrlAsync(
        string scriptId,
        string songId,
        string source,
        string quality = "128k",
        CancellationToken cancellationToken = default)
    {
        if (!_scripts.TryGetValue(scriptId, out var script))
            return null;
        LastFailureCode = null;
        if (script.Kind is LxSourceType.JsonManifest)
        {
            return _jsonSources.TryGetValue(scriptId, out var jsonSource)
                ? await jsonSource.GetPlayUrlAsync(source, songId, quality, cancellationToken)
                : null;
        }

        // 无法明确识别 URL 模式的脚本（如 POST 型接口/混淆源），不走正则快路径，交由 Jint 执行真实脚本
        if (script.UrlPattern == LxUrlPattern.None) return null;

        var lxSource = ReverseMapSource(source);  // qq→tx, netease→wy, kg→kg, kw→kw, migu→mg

        try
        {
            var url = BuildScriptUrl(script, lxSource, songId, quality);
            _logger.LogInformation("脚本源 [{Name}] 请求播放 URL", script.Name);

            var headers = new Dictionary<string, string>
            {
                ["Content-Type"] = "application/json",
                ["User-Agent"] = "lx-music-request/1.0"
            };
            if (!string.IsNullOrEmpty(script.ApiKey))
            {
                headers["X-Request-Key"] = script.ApiKey;
                headers["X-API-Key"] = script.ApiKey;
            }

            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            foreach (var header in headers)
                request.Headers.TryAddWithoutValidation(header.Key, header.Value);
            var response = await _networkClient.SendAsync(
                request,
                ScriptNetworkClient.MaxResponseBytes,
                cancellationToken);
            if (response.StatusCode is < 200 or >= 300) return null;
            var body = Encoding.UTF8.GetString(response.Body);

            return ExtractUrlFromResponse(body, script.Name);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (ScriptNetworkException ex)
        {
            LastFailureCode = ex.Code;
            _logger.LogWarning("脚本源 [{Name}] 请求被拒绝: {Code}", script.Name, ex.Code);
            return null;
        }
        catch (Exception exception)
        {
            _logger.LogDebug(
                "Script source request failed ({ScriptId}): {ErrorType}",
                script.Id,
                exception.GetType().Name);
            return null;
        }
    }

    /// <summary>
    /// 校验脚本内卡密的购买状态。使用脚本自身 checkUpdate 通道（与音源启动时同一端点），
    /// 不消耗播放额度；没有该通道的脚本返回 Unknown，由调用方按传统加载校验处理。
    /// </summary>
    public async Task<ScriptLicenseStatus> CheckLicenseAsync(
        LxScriptInfo script,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(script.ApiKey)) return ScriptLicenseStatus.NotConfigured;
        if (string.IsNullOrWhiteSpace(script.ApiUrl)
            || string.IsNullOrEmpty(script.RawScript)
            || !script.RawScript.Contains("checkUpdate", StringComparison.OrdinalIgnoreCase))
            return ScriptLicenseStatus.Unknown;

        var digestMatch = Regex.Match(
            script.RawScript,
            @"(?:const|let|var)\s+SCRIPT_MD5\s*=\s*['""]([^'""]+)['""]");
        var digest = digestMatch.Success ? digestMatch.Groups[1].Value : ComputeSha256(script.RawScript);
        var api = script.ApiUrl.TrimEnd('/');
        // /api/music/url → /api/script，/api → /api/script
        var root = api.EndsWith("/music", StringComparison.OrdinalIgnoreCase)
            ? api[..^"/music".Length]
            : api;
        var url = $"{root.TrimEnd('/')}/script?checkUpdate={Uri.EscapeDataString(digest)}"
            + $"&key={Uri.EscapeDataString(script.ApiKey)}&type=lx";

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.TryAddWithoutValidation("User-Agent", "lx-music-request/1.0");
            var response = await _networkClient.SendAsync(request, MaxLicenseResponseBytes, cancellationToken);
            if (response.StatusCode is 401 or 403) return ScriptLicenseStatus.Invalid;
            if (response.StatusCode is < 200 or >= 300) return ScriptLicenseStatus.CheckFailed;

            var body = Encoding.UTF8.GetString(response.Body);
            using var document = JsonDocument.Parse(body);
            var rootJson = document.RootElement;
            var code = rootJson.TryGetProperty("code", out var codeElement)
                ? codeElement.ValueKind switch
                {
                    JsonValueKind.Number => codeElement.GetInt32(),
                    JsonValueKind.String => int.TryParse(codeElement.GetString(), out var parsed) ? parsed : int.MinValue,
                    _ => int.MinValue
                }
                : int.MinValue;
            var message = rootJson.TryGetProperty("message", out var messageElement)
                && messageElement.ValueKind == JsonValueKind.String
                ? messageElement.GetString()
                : null;

            if (ScriptLicenseDetector.IsLicenseFailureCode(code)
                || ScriptLicenseDetector.IsLicenseFailure(message))
                return ScriptLicenseStatus.Invalid;
            if (code is 0 or 200) return ScriptLicenseStatus.Valid;
            return ScriptLicenseStatus.CheckFailed;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception exception)
        {
            _logger.LogDebug(
                "Script license check failed ({ScriptId}): {ErrorType}",
                script.Id,
                exception.GetType().Name);
            return ScriptLicenseStatus.CheckFailed;
        }
    }

    private const int MaxLicenseResponseBytes = 64 * 1024;

    /// <summary>获取所有脚本源</summary>
    public IReadOnlyList<LxScriptInfo> GetAllScripts() => _scripts.Values.ToList().AsReadOnly();

    /// <summary>获取指定脚本源</summary>
    public LxScriptInfo? GetScript(string id) => _scripts.TryGetValue(id, out var s) ? s : null;

    public JsonMusicSource? GetJsonSource(string id) =>
        _jsonSources.TryGetValue(id, out var source) ? source : null;

    /// <summary>移除</summary>
    public void Remove(string id)
    {
        _scripts.Remove(id);
        _jsonSources.Remove(id);
    }
    public void Clear()
    {
        _scripts.Clear();
        _jsonSources.Clear();
    }
    public void Dispose()
    {
        if (_ownsNetworkClient) _networkClient.Dispose();
    }

    // ================================================================
    //  辅助
    // ================================================================

    private static string BuildScriptUrl(LxScriptInfo script, string source, string songId, string quality)
    {
        var api = script.ApiUrl.TrimEnd('/');
        // 真实脚本可能使用 /music/url、/api/url 等前缀。硬编码 /url 会让已购密钥请求打到错误端点，
        // 服务端返回 404 后只能依赖引擎兜底，甚至误判为卡密无效。
        var path = ExtractApiPath(script.RawScript);

        return script.UrlPattern switch
        {
            LxUrlPattern.PathSegments =>
                $"{api}{path}/{source}/{songId}/{quality}",
            LxUrlPattern.QueryStringId =>
                $"{api}{path}?source={source}&id={songId}&quality={quality}",
            _ => // QueryString (default)
                $"{api}{path}?source={source}&songId={songId}&quality={quality}"
        };
    }

    /// <summary>从脚本的 ${API_URL}/... 模板中提取真实接口路径；未找到时保持旧行为 /url。</summary>
    private static string ExtractApiPath(string? script)
    {
        if (string.IsNullOrEmpty(script)) return "/url";
        // 同一脚本会多次拼接 ${API_URL}（鉴权、搜索、取流）。按“取流端点”优先挑选，
        // 避免把 checkUpdate 或搜索路径误当成播放接口。
        var candidates = Regex.Matches(script, @"\$\{API_URL\}(/[^`""'?\s]+)")
            .Cast<Match>()
            .Select(match => match.Groups[1].Value)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (candidates.Length == 0) return "/url";
        var path = candidates.FirstOrDefault(item => item.EndsWith("/url", StringComparison.OrdinalIgnoreCase))
            ?? candidates.FirstOrDefault(item => item.IndexOf("/url/", StringComparison.OrdinalIgnoreCase) >= 0)
            ?? candidates[0];
        return path.Length > 1 && path.EndsWith("/", StringComparison.Ordinal)
            ? path.TrimEnd('/')
            : path;
    }

    /// <summary>从导入 URL 查询串读取卡密；仅接受 http/https 地址，避免把本地路径参数当密钥。</summary>
    private static string ExtractKeyFromUrl(string? location)
    {
        if (string.IsNullOrWhiteSpace(location)) return "";
        if (!Uri.TryCreate(location, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            || string.IsNullOrEmpty(uri.Query))
            return "";
        string[] keyNames = ["key", "apikey", "api_key", "token", "license", "card"];
        foreach (var part in uri.Query.TrimStart('?').Split(new[] { '&' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var pair = part.Split(new[] { '=' }, 2);
            if (pair.Length != 2) continue;
            var name = Uri.UnescapeDataString(pair[0]);
            if (Array.FindIndex(keyNames, item => string.Equals(item, name, StringComparison.OrdinalIgnoreCase)) < 0)
                continue;
            var value = Uri.UnescapeDataString(pair[1]).Trim();
            if (value.Length > 0) return value;
        }
        return "";
    }

    private string? ExtractUrlFromResponse(string body, string sourceName)
    {
        try
        {
            var json = JsonSerializer.Deserialize<JsonElement>(body);
            var message = json.TryGetProperty("message", out var messageElement)
                && messageElement.ValueKind == JsonValueKind.String
                ? messageElement.GetString()
                : null;

            // code 可能为数字或字符串；0/200 均视为成功
            if (json.TryGetProperty("code", out var code))
            {
                var codeValue = code.ValueKind switch
                {
                    JsonValueKind.Number => code.GetInt32(),
                    JsonValueKind.String => int.TryParse(code.GetString(), out var parsed) ? parsed : int.MinValue,
                    _ => int.MinValue
                };
                if (codeValue is not (0 or 200))
                {
                    // 已购卡密失效/未购买时服务端返回 401/403。不能把错误响应里的任何 url 当成功结果。
                    LastFailureCode = ScriptLicenseDetector.IsLicenseFailureCode(codeValue)
                        || ScriptLicenseDetector.IsLicenseFailure(message)
                        ? "script_license_required"
                        : "script_result_invalid";
                    return null;
                }
                if (json.TryGetProperty("url", out var u) && u.ValueKind == JsonValueKind.String)
                    return u.GetString();
            }

            // 无 code 时仍尝试 url / data.url / body.url
            if (json.TryGetProperty("url", out var url2) && url2.ValueKind == JsonValueKind.String)
                return url2.GetString();

            if (json.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object &&
                data.TryGetProperty("url", out var url3) && url3.ValueKind == JsonValueKind.String)
                return url3.GetString();

            if (json.TryGetProperty("body", out var body2) && body2.ValueKind == JsonValueKind.Object &&
                body2.TryGetProperty("url", out var url4) && url4.ValueKind == JsonValueKind.String)
                return url4.GetString();
        }
        catch (Exception exception)
        {
            _logger.LogDebug(
                "Script source response used text fallback ({SourceName}): {ErrorType}",
                sourceName,
                exception.GetType().Name);
        }

        // 最后尝试正则提取 URL；卡密提示文本绝不参与匹配。
        if (ScriptLicenseDetector.IsLicenseFailure(body))
        {
            LastFailureCode = "script_license_required";
            return null;
        }
        var m = Regex.Match(body, @"https?://[^\s""'<>]+\.(?:mp3|m4a|flac|wav|ogg|aac)");
        return m.Success ? m.Value : null;
    }

    /// <summary>LX 源ID → 我们的源ID: tx→qq, wy→netease, mg→migu, kg→kg, kw→kw</summary>
    private static string? MapSourceId(string lxId) => lxId.ToLower() switch
    {
        "tx" => "qq", "wy" => "netease", "mg" => "migu",
        "qs" or "sd" or "qishui" => "qishui",
        "kg" => "kg", "kw" => "kw",
        "git" => "github",
        _ => lxId
    };

    /// <summary>我们的源ID → LX 源ID</summary>
    private static string? MapQuality(string quality) => quality.ToLowerInvariant() switch
    {
        "128k" or "192k" or "standard" => "128k",
        "320k" or "high" => "320k",
        "flac" => "flac",
        "flac24bit" or "lossless" => "flac24bit",
        _ => null
    };

    private static string ReverseMapSource(string ourId) => ourId.ToLower() switch
    {
        "qq" => "tx", "netease" => "wy", "migu" => "mg",
        "qishui" => "qs",
        "kg" => "kg", "kw" => "kw",
        _ => ourId
    };
}

// ================================================================
//  数据模型
// ================================================================

public class LxScriptInfo
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Version { get; set; }
    public string? Description { get; set; }
    public string SourceUrl { get; set; } = "";
    public bool IsLocal { get; set; }
    public string ApiUrl { get; set; } = "";
    public string ApiKey { get; set; } = "";
    public List<string> SupportedSources { get; set; } = new();
    public Dictionary<string, List<string>> QualityMap { get; set; } = new();
    public Dictionary<string, HashSet<string>> ActionMap { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public string Author { get; set; } = "";
    public string Homepage { get; set; } = "";
    public LxUrlPattern UrlPattern { get; set; } = LxUrlPattern.None;
    public string? RawScript { get; set; }
    public DateTime LoadedAt { get; set; }
    public LxSourceType Kind { get; set; } = LxSourceType.Script;
    public JsonSourceDefinition? JsonSource { get; set; }
}

/// <summary>脚本卡密购买状态。</summary>
public enum ScriptLicenseStatus
{
    Unknown,       // 脚本没有可识别的卡密校验通道
    NotConfigured, // 未购买或未配置卡密
    Invalid,       // 卡密无效/已过期
    CheckFailed,   // 校验请求失败（网络/服务端异常）
    Valid          // 已购买且卡密有效
}

public enum LxUrlPattern
{
    None,            // 未识别出 URL 模式（POST 型/混淆脚本），走 Jint 执行
    PathSegments,    // /url/{source}/{songId}/{quality}
    QueryString,     // /url?source={source}&songId={songId}&quality={quality}
    QueryStringId    // /url?source={source}&id={songId}&quality={quality}
}
