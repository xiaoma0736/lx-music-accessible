using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using LXMusicAccessible.Core.MusicApi;
using Microsoft.Extensions.Logging;

namespace LXMusicAccessible.Services;

/// <summary>
/// 通过官方汽水客户端自带的 bdms.node 生成 X-Helios / X-Medusa。
/// 只读取已安装客户端里的原生组件，不随应用分发；找不到时 IsAvailable=false。
/// </summary>
public sealed class QishuiAppSigner : IQishuiAppSigner
{
    public const string BdmsPathEnvironmentVariable = "QISHUI_BDMS_PATH";
    public const string NodePathEnvironmentVariable = "QISHUI_NODE";
    public const string BridgePathEnvironmentVariable = "QISHUI_SIGNER_BRIDGE";
    public const string DeviceIdEnvironmentVariable = "QISHUI_DEVICE_ID";
    public const string InstallIdEnvironmentVariable = "QISHUI_INSTALL_ID";

    private const string DefaultUserAgent = "LunaPC/3.3.0(359450208)";
    private const int SignerTimeoutMilliseconds = 20000;
    private static readonly TimeSpan SignerTimeout = TimeSpan.FromMilliseconds(SignerTimeoutMilliseconds);

    private readonly ILogger<QishuiAppSigner> _logger;
    private readonly object _gate = new();
    private bool _resolved;
    private QishuiSignerIdentity? _identity;
    private string? _bdmsPath;
    private string? _nodePath;
    private string? _bridgePath;

    public QishuiAppSigner(ILogger<QishuiAppSigner> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public bool IsAvailable
    {
        get
        {
            Resolve();
            return _bdmsPath is not null && _nodePath is not null && _bridgePath is not null;
        }
    }

    public QishuiSignerIdentity Identity
    {
        get
        {
            Resolve();
            return _identity ?? throw new InvalidOperationException("汽水签名身份不可用。");
        }
    }

    public async Task<QishuiAppSignature?> SignAsync(
        string url,
        string body,
        IReadOnlyDictionary<string, string> headers,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(url) || IsAvailable == false)
        {
            return null;
        }

        try
        {
            var payload = JsonSerializer.Serialize(new
            {
                bdmsPath = _bdmsPath,
                deviceId = Identity.DeviceId,
                url,
                method = "POST",
                body,
                headers = headers ?? new Dictionary<string, string>()
            });

            var startInfo = new ProcessStartInfo
            {
                FileName = _nodePath!,
                Arguments = Quote(_bridgePath!),
                WorkingDirectory = Path.GetDirectoryName(_bridgePath!) ?? AppContext.BaseDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            startInfo.EnvironmentVariables[BdmsPathEnvironmentVariable] = _bdmsPath!;

            using var process = new Process { StartInfo = startInfo };
            if (!process.Start())
            {
                return null;
            }

            using var registration = cancellationToken.Register(() =>
            {
                try
                {
                    if (!process.HasExited) process.Kill();
                }
                catch (InvalidOperationException)
                {
                    // 进程已退出，无需再杀。
                    _logger.LogDebug("汽水签名进程已退出。");
                }
            });

            var stdoutTask = process.StandardOutput.ReadToEndAsync();
            var stderrTask = process.StandardError.ReadToEndAsync();
            await process.StandardInput.WriteAsync(payload).ConfigureAwait(false);
            process.StandardInput.Close();

            var exited = await Task.Run(() => process.WaitForExit(SignerTimeoutMilliseconds), cancellationToken)
                .ConfigureAwait(false);
            if (!exited)
            {
                try
                {
                    process.Kill();
                }
                catch (InvalidOperationException)
                {
                    _logger.LogDebug("汽水签名进程在超时前已退出。");
                }
                _logger.LogWarning("汽水完整播放签名超时。");
                return null;
            }

            var stdout = await stdoutTask.ConfigureAwait(false);
            if (process.ExitCode != 0)
            {
                var stderr = await stderrTask.ConfigureAwait(false);
                _logger.LogWarning("汽水完整播放签名失败: ExitCode={ExitCode}, Detail={Detail}",
                    process.ExitCode, Sanitize(stderr));
                return null;
            }

            using var document = JsonDocument.Parse(stdout);
            if (!document.RootElement.TryGetProperty("headers", out var headerElement) ||
                headerElement.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var property in headerElement.EnumerateObject())
            {
                if (property.Value.ValueKind == JsonValueKind.String)
                {
                    result[property.Name] = property.Value.GetString() ?? string.Empty;
                }
            }

            if (!result.ContainsKey("X-Helios") || !result.ContainsKey("X-Medusa"))
            {
                _logger.LogWarning("汽水完整播放签名不完整。");
                return null;
            }

            return new QishuiAppSignature(result);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogWarning("汽水完整播放签名异常: {ErrorType}", exception.GetType().Name);
            return null;
        }
    }

    private void Resolve()
    {
        lock (_gate)
        {
            if (_resolved) return;
            _resolved = true;
            _identity = LoadIdentity();
            _bdmsPath = ResolveBdmsPath();
            _nodePath = ResolveNodePath();
            _bridgePath = ResolveBridgePath();
        }
    }

    private static string? ResolveBdmsPath()
    {
        var explicitPath = Environment.GetEnvironmentVariable(BdmsPathEnvironmentVariable);
        if (IsUsableBdms(explicitPath)) return explicitPath;

        var roots = new List<string>();
        AddRoot(roots, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Soda Music"));
        AddRoot(roots, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "SodaMusic"));
        AddRoot(roots, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "汽水音乐"));
        AddRoot(roots, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Soda Music"));
        AddRoot(roots, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Soda Music"));
        AddRoot(roots, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Soda Music"));

        foreach (var root in roots)
        {
            foreach (var directory in EnumerateClientDirectories(root))
            {
                var candidate = Path.Combine(directory, "resources", "app.asar.unpacked", "bdms.node");
                if (IsUsableBdms(candidate)) return candidate;
            }
        }

        return null;
    }

    private static void AddRoot(List<string> roots, string path)
    {
        if (!string.IsNullOrWhiteSpace(path) && Directory.Exists(path)) roots.Add(path);
    }

    private static IEnumerable<string> EnumerateClientDirectories(string root)
    {
        yield return root;
        IEnumerable<string> children;
        try
        {
            children = Directory.EnumerateDirectories(root);
        }
        catch (Exception)
        {
            yield break;
        }

        foreach (var child in children.OrderByDescending(item => item, StringComparer.OrdinalIgnoreCase))
        {
            yield return child;
        }
    }

    private static bool IsUsableBdms(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return false;
        var directory = Path.GetDirectoryName(path);
        if (string.IsNullOrEmpty(directory)) return false;
        return File.Exists(Path.Combine(directory, "metasecml.dll")) ||
               File.Exists(Path.Combine(directory, "mssdk", "metasecml.dll"));
    }

    private static string? ResolveNodePath()
    {
        var explicitPath = Environment.GetEnvironmentVariable(NodePathEnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(explicitPath) && File.Exists(explicitPath)) return explicitPath;

        var bundled = Path.Combine(AppContext.BaseDirectory, "vendor", "qishui", "node.exe");
        if (File.Exists(bundled)) return bundled;

        // 开发环境或未打包时允许使用 PATH 中的 node；进程启动失败会自然回退。
        return "node.exe";
    }

    private static string? ResolveBridgePath()
    {
        var explicitPath = Environment.GetEnvironmentVariable(BridgePathEnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(explicitPath) && File.Exists(explicitPath)) return explicitPath;

        var bundled = Path.Combine(AppContext.BaseDirectory, "vendor", "qishui", "qishui-signer.cjs");
        if (File.Exists(bundled)) return bundled;

        var development = Path.Combine(AppContext.BaseDirectory, "packaging", "qishui-signer", "qishui-signer.cjs");
        return File.Exists(development) ? development : null;
    }

    private QishuiSignerIdentity LoadIdentity()
    {
        var environmentDeviceId = Environment.GetEnvironmentVariable(DeviceIdEnvironmentVariable);
        var environmentInstallId = Environment.GetEnvironmentVariable(InstallIdEnvironmentVariable);
        var path = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "lxmusic",
            "qishui-signer-identity.json");

        string? deviceId = null;
        string? installId = null;
        try
        {
            if (File.Exists(path))
            {
                using var document = JsonDocument.Parse(File.ReadAllText(path));
                if (document.RootElement.TryGetProperty("device_id", out var deviceElement))
                    deviceId = deviceElement.GetString();
                if (document.RootElement.TryGetProperty("install_id", out var installElement))
                    installId = installElement.GetString();
            }
        }
        catch (Exception exception)
        {
            _logger.LogDebug("读取汽水签名身份失败: {ErrorType}", exception.GetType().Name);
        }

        if (!IsDigits(environmentDeviceId, 8, 32)) environmentDeviceId = null;
        if (!IsDigits(environmentInstallId, 8, 32)) environmentInstallId = null;
        if (!IsDigits(deviceId, 8, 32)) deviceId = null;
        if (!IsDigits(installId, 8, 32)) installId = null;

        deviceId ??= environmentDeviceId ?? RandomDigits(16);
        installId ??= environmentInstallId ?? RandomDigits(15);

        var identity = new QishuiSignerIdentity(deviceId, installId, deviceId, DefaultUserAgent);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(new
            {
                device_id = identity.DeviceId,
                install_id = identity.InstallId
            }));
        }
        catch (Exception exception)
        {
            _logger.LogDebug("保存汽水签名身份失败: {ErrorType}", exception.GetType().Name);
        }
        return identity;
    }

    private static bool IsDigits(string? value, int minLength, int maxLength)
        => !string.IsNullOrWhiteSpace(value) &&
           value.Length >= minLength &&
           value.Length <= maxLength &&
           value.All(char.IsDigit);

    private static string RandomDigits(int length)
    {
        var bytes = new byte[length];
        using (var generator = new RNGCryptoServiceProvider())
        {
            generator.GetBytes(bytes);
        }
        var builder = new StringBuilder(length);
        builder.Append((char)('1' + bytes[0] % 9));
        for (var i = 1; i < length; i++) builder.Append((char)('0' + bytes[i] % 10));
        return builder.ToString();
    }

    private static string Quote(string value) => "\"" + value.Replace("\"", "\\\"") + "\"";

    private static string Sanitize(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        var text = value.Trim();
        return text.Length <= 300 ? text : text.Substring(0, 300);
    }
}
