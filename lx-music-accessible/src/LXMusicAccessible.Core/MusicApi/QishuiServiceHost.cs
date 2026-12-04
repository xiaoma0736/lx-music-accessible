using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace LXMusicAccessible.Core.MusicApi;

/// <summary>汽水本地服务进程句柄抽象（便于测试替身）。</summary>
public interface IQishuiProcessHandle : IDisposable
{
    /// <summary>进程退出事件。</summary>
    event EventHandler? Exited;

    /// <summary>进程是否已退出。</summary>
    bool HasExited { get; }

    /// <summary>终止进程（幂等）。</summary>
    void Kill();
}

/// <summary>汽水本地服务进程启动器抽象。</summary>
public interface IQishuiProcessLauncher
{
    /// <summary>启动 node.exe app.js；运行时文件缺失时返回 null。</summary>
    IQishuiProcessHandle? Start(string nodeExePath, string serverJsPath, string workingDirectory, int port, string host);
}

/// <summary>汽水音乐本地 Node 服务宿主接口。</summary>
public interface IQishuiServiceHost
{
    /// <summary>服务基础地址（如 http://127.0.0.1:12345）；未启动为空字符串。</summary>
    string BaseUrl { get; }

    /// <summary>本地服务是否具备启动条件（外部地址已配置或运行时文件齐全）。</summary>
    bool IsAvailable { get; }

    /// <summary>确保服务已启动且健康，返回基础地址；失败抛异常。</summary>
    Task<string> EnsureStartedAsync(CancellationToken cancellationToken = default);

    /// <summary>停止子进程（幂等）。</summary>
    void Stop();
}

/// <summary>默认进程启动器 — 创建 node.exe app.js 子进程（仅绑定回环地址）。</summary>
public sealed class NodeProcessLauncher : IQishuiProcessLauncher
{
    public IQishuiProcessHandle? Start(string nodeExePath, string entryJsPath, string workingDirectory, int port, string host)
    {
        if (!File.Exists(nodeExePath) || !File.Exists(entryJsPath)) return null;

        var startInfo = new ProcessStartInfo
        {
            FileName = nodeExePath,
            Arguments = "\"" + entryJsPath + "\"",
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        startInfo.EnvironmentVariables["PORT"] = port.ToString();
        startInfo.EnvironmentVariables["HOST"] = host;

        var process = Process.Start(startInfo);
        if (process is null) return null;

        // 保留 Node 子进程输出，用于诊断打包环境中的启动差异；内容只包含服务自身日志。
        var logDirectory = ResolveLogDirectory(workingDirectory);
        var logPrefix = Path.Combine(logDirectory, $"qishui-node-{process.Id}");
        RedirectProcessOutput(process, logPrefix + ".stdout.log");
        RedirectProcessOutput(process, logPrefix + ".stderr.log");
        PruneLogs(logDirectory);
        return new NodeProcessHandle(process);
    }

    /// <summary>优先写到应用数据目录；不可写时退回运行时目录，保证诊断信息不会丢。</summary>
    private static string ResolveLogDirectory(string workingDirectory)
    {
        try
        {
            var directory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "lxmusic",
                "logs");
            Directory.CreateDirectory(directory);
            return directory;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return workingDirectory;
        }
    }

    /// <summary>每次启动都会产生一对日志，只保留最近几次，避免长期运行后堆积。</summary>
    private static void PruneLogs(string directory)
    {
        try
        {
            foreach (var file in new DirectoryInfo(directory)
                         .EnumerateFiles("qishui-node-*.log")
                         .OrderByDescending(item => item.LastWriteTimeUtc)
                         .Skip(10))
                file.Delete();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // 清理失败不影响服务宿主。
        }
    }

    private static void RedirectProcessOutput(Process process, string path)
    {
        process.Exited += (_, _) =>
        {
            try { File.AppendAllText(path, $"--- exited at {DateTime.Now:O} ---{Environment.NewLine}"); }
            catch { /* 诊断日志不能影响服务宿主 */ }
        };
        process.OutputDataReceived += (_, args) =>
        {
            if (string.IsNullOrEmpty(args.Data)) return;
            try { File.AppendAllText(path, args.Data + Environment.NewLine); }
            catch { /* 诊断日志不能影响服务宿主 */ }
        };
        process.ErrorDataReceived += (_, args) =>
        {
            if (string.IsNullOrEmpty(args.Data)) return;
            try { File.AppendAllText(path, args.Data + Environment.NewLine); }
            catch { /* 诊断日志不能影响服务宿主 */ }
        };
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
    }

}

/// <summary>IQishuiProcessHandle 的 Process 包装实现。</summary>
public sealed class NodeProcessHandle : IQishuiProcessHandle
{
    private readonly Process _process;

    public NodeProcessHandle(Process process)
    {
        _process = process ?? throw new ArgumentNullException(nameof(process));
        _process.EnableRaisingEvents = true;
    }

    public event EventHandler? Exited
    {
        add => _process.Exited += value;
        remove => _process.Exited -= value;
    }

    public bool HasExited => _process.HasExited;

    public void Kill()
    {
        try
        {
            if (!_process.HasExited) _process.Kill();
        }
        catch (InvalidOperationException)
        {
            // 进程已退出，忽略
        }
    }

    public void Dispose()
    {
        Kill();
        _process.Dispose();
    }
}

/// <summary>
/// 汽水音乐本地 Node 服务宿主 — 按需启动 qishui-api 子进程，健康检查、崩溃自动重启、退出回收。
/// 设计文档：docs/superpowers/specs/2026-10-19-qishui-music-source-design.md
/// </summary>
public sealed class QishuiServiceHost : IQishuiServiceHost, IDisposable
{
    /// <summary>外部服务地址环境变量（设置后不启动子进程，直接使用该地址，开发联调用）。</summary>
    public const string ExternalUrlEnvironmentVariable = "LXMUSIC_QISHUI_API_URL";

    private const string LoopbackHost = "127.0.0.1";
    private const int MaxRestartsPerWindow = 3;
    private static readonly TimeSpan DefaultHealthCheckTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan HealthPollInterval = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan PerRequestTimeout = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan CrashRestartWindow = TimeSpan.FromSeconds(60);

    private readonly ILogger<QishuiServiceHost> _logger;
    private readonly Func<HttpMessageHandler> _handlerFactory;
    private readonly IQishuiProcessLauncher _launcher;
    private readonly string _nodeExePath;
    private readonly string _entryJsPath;
    private readonly string _serverPath;
    private readonly TimeSpan _healthCheckTimeout;
    private readonly object _gate = new();
    private readonly SemaphoreSlim _startGate = new(1, 1);
    private readonly Queue<DateTime> _restartTimestampsUtc = new();
    private IQishuiProcessHandle? _process;
    private Task<string>? _startTask;
    private int _generation;
    private bool _disposed;

    public QishuiServiceHost(ILogger<QishuiServiceHost> logger)
        : this(logger, () => new HttpClientHandler(), new NodeProcessLauncher(), runtimeDirectory: null, healthCheckTimeout: null)
    {
    }

    public QishuiServiceHost(
        ILogger<QishuiServiceHost> logger,
        Func<HttpMessageHandler> handlerFactory,
        IQishuiProcessLauncher launcher,
        string? runtimeDirectory = null,
        TimeSpan? healthCheckTimeout = null)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _handlerFactory = handlerFactory ?? throw new ArgumentNullException(nameof(handlerFactory));
        _launcher = launcher ?? throw new ArgumentNullException(nameof(launcher));
        var directory = runtimeDirectory ?? Path.Combine(AppContext.BaseDirectory, "vendor", "qishui");
        _nodeExePath = Path.Combine(directory, "node.exe");
        _entryJsPath = Path.Combine(directory, "app.js");
        _serverPath = Path.Combine(directory, "server.js");
        _healthCheckTimeout = healthCheckTimeout ?? DefaultHealthCheckTimeout;
    }

    public string BaseUrl { get; private set; } = string.Empty;

    public bool IsAvailable
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(ExternalUrl)) return true;
            return File.Exists(_nodeExePath) && File.Exists(_entryJsPath) && File.Exists(_serverPath);
        }
    }

    private static string? ExternalUrl => Environment.GetEnvironmentVariable(ExternalUrlEnvironmentVariable);

    private static bool TryGetLoopbackExternalUrl(string value, out string normalizedUrl)
    {
        normalizedUrl = string.Empty;
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            (!string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        if (string.Equals(uri.IdnHost, "localhost", StringComparison.OrdinalIgnoreCase))
        {
            normalizedUrl = uri.ToString().TrimEnd('/');
            return true;
        }

        if (uri.HostNameType == UriHostNameType.IPv4
            && IPAddress.TryParse(uri.IdnHost, out var ipv4)
            && ipv4.Equals(IPAddress.Loopback))
        {
            normalizedUrl = uri.ToString().TrimEnd('/');
            return true;
        }

        if (uri.HostNameType == UriHostNameType.IPv6)
        {
            var ipv6Text = uri.IdnHost.Trim('[', ']');
            if (IPAddress.TryParse(ipv6Text, out var ipv6) && ipv6.Equals(IPAddress.IPv6Loopback))
            {
                normalizedUrl = uri.ToString().TrimEnd('/');
                return true;
            }
        }

        return false;
    }

    public Task<string> EnsureStartedAsync(CancellationToken cancellationToken = default)
    {
        return EnsureStartedAsync(null, cancellationToken);
    }

    private async Task<string> EnsureStartedAsync(int? expectedGeneration, CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        var external = ExternalUrl;
        if (!string.IsNullOrWhiteSpace(external))
        {
            if (!TryGetLoopbackExternalUrl(external, out var normalizedUrl))
                throw new InvalidOperationException("汽水音乐外部 API 地址仅允许回环地址（127.0.0.1、localhost 或 [::1]）。");
            return normalizedUrl;
        }

        if (!File.Exists(_nodeExePath) || !File.Exists(_entryJsPath) || !File.Exists(_serverPath))
            throw new InvalidOperationException(
                "汽水音乐本地服务未找到（vendor\\qishui\\node.exe、app.js 或 server.js 缺失），汽水音源不可用。");

        await _startGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            int generation;
            lock (_gate)
            {
                ThrowIfDisposed();
                if (expectedGeneration.HasValue && expectedGeneration.Value != _generation)
                    throw new OperationCanceledException("汽水音乐本地服务重启已被停止。");
                if (_startTask is { IsCompleted: true })
                    _startTask = null;
                if (BaseUrl.Length > 0 && _process is { HasExited: false })
                    return BaseUrl;
                if (_startTask is { IsCompleted: false })
                    return _startTask.Result;
                generation = _generation;
            }

            var startTask = StartHealthyProcessAsync(generation, cancellationToken);
            lock (_gate)
            {
                ThrowIfDisposed();
                if (generation != _generation)
                    throw new OperationCanceledException("汽水音乐本地服务启动已被停止。");
                _startTask = startTask;
            }

            return await startTask.ConfigureAwait(false);
        }
        finally
        {
            _startGate.Release();
        }
    }

    private async Task<string> StartHealthyProcessAsync(int generation, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (_disposed || _generation != generation)
                throw _disposed
                    ? new ObjectDisposedException(nameof(QishuiServiceHost))
                    : new OperationCanceledException("汽水音乐本地服务启动已被停止。");
        }

        var port = FindFreePort();
        var workingDirectory = Path.GetDirectoryName(_entryJsPath)!;
        var handle = _launcher.Start(_nodeExePath, _entryJsPath, workingDirectory, port, LoopbackHost);
        if (handle is null)
            throw new InvalidOperationException("汽水音乐本地服务启动失败（进程创建失败）。");

        handle.Exited += (_, _) => OnProcessExited(generation);

        lock (_gate)
        {
            if (_disposed || _generation != generation)
            {
                handle.Kill();
                handle.Dispose();
                throw _disposed
                    ? new ObjectDisposedException(nameof(QishuiServiceHost))
                    : new OperationCanceledException("汽水音乐本地服务启动已被停止。");
            }

            _process = handle;
            BaseUrl = $"http://{LoopbackHost}:{port}";
        }

        try
        {
            await WaitHealthyAsync(BaseUrl, generation, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception)
        {
            Stop();
            throw;
        }

        _logger.LogInformation("汽水音乐本地服务就绪: {BaseUrl}", BaseUrl);
        return BaseUrl;
    }

    public void Stop()
    {
        lock (_gate)
        {
            _generation++;
            _startTask = null;
            BaseUrl = string.Empty;
            var process = _process;
            _process = null;
            process?.Kill();
            process?.Dispose();
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            _generation++;
            _startTask = null;
            BaseUrl = string.Empty;
            var process = _process;
            _process = null;
            process?.Kill();
            process?.Dispose();
        }
    }

    private void ThrowIfDisposed()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(QishuiServiceHost));
    }

    private async Task WaitHealthyAsync(string baseUrl, int generation, CancellationToken cancellationToken)
    {
        var deadline = DateTime.UtcNow + _healthCheckTimeout;
        using var http = new HttpClient(_handlerFactory()) { Timeout = PerRequestTimeout };
        while (DateTime.UtcNow < deadline)
        {
            cancellationToken.ThrowIfCancellationRequested();
            lock (_gate)
            {
                if (_disposed || _generation != generation)
                    throw new OperationCanceledException("汽水音乐本地服务启动已被停止。");
            }

            try
            {
                using var response = await http.GetAsync($"{baseUrl}/api/capabilities").ConfigureAwait(false);
                if (response.IsSuccessStatusCode) return;
            }
            catch (Exception)
            {
                // 服务尚未就绪，继续轮询直至超时
            }

            await Task.Delay(HealthPollInterval, cancellationToken).ConfigureAwait(false);
        }

        throw new InvalidOperationException(
            $"汽水音乐本地服务健康检查超时（{_healthCheckTimeout.TotalSeconds:0} 秒）。");
    }

    private void OnProcessExited(int generation)
    {
        var shouldRestart = false;
        var restartCount = 0;
        lock (_gate)
        {
            if (_disposed || _generation != generation) return;
            BaseUrl = string.Empty;
            _process = null;

            var now = DateTime.UtcNow;
            while (_restartTimestampsUtc.Count > 0 && now - _restartTimestampsUtc.Peek() > CrashRestartWindow)
                _restartTimestampsUtc.Dequeue();
            _restartTimestampsUtc.Enqueue(now);
            restartCount = _restartTimestampsUtc.Count;
            shouldRestart = restartCount <= MaxRestartsPerWindow;
        }

        if (!shouldRestart)
        {
            _logger.LogError(
                "汽水音乐本地服务反复退出，已停止自动重启（{Count} 次 / {Seconds:0} 秒窗口）。",
                restartCount, CrashRestartWindow.TotalSeconds);
            return;
        }

        _logger.LogWarning("汽水音乐本地服务意外退出，尝试自动重启。");
        _ = Task.Run(async () =>
        {
            try
            {
                await EnsureStartedAsync(generation, default).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "汽水音乐本地服务自动重启失败。");
            }
        });
    }

    private static int FindFreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            return ((IPEndPoint)listener.LocalEndpoint).Port;
        }
        finally
        {
            listener.Stop();
        }
    }
}
