using System;
using System.Linq;
using Desktop.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Xunit;

public sealed class DiagnosticsModelTests
{
    [Fact]
    public void Diagnostics_deserializes_exact_snake_case_contract()
    {
        const string json = @"{
""engine_version"": ""0.1.0"",
""api_version"": ""v1"",
""musicdl_version"": ""2.14.0"",
""python_version"": ""3.13.12"",
""python_executable"": ""C:/Python/python.exe"",
""platform"": ""Windows"",
""engine_pid"": 1234,
""engine_uptime_seconds"": 61,
""engine_root"": ""D:/engine"",
""download_directory"": ""D:/Music"",
""download_directory_writable"": true,
""search_work_directory"": ""D:/Search"",
""search_work_directory_writable"": false,
""upstream_project"": ""CharlesPikachu/musicdl"",
""upstream_locked_version"": ""2.14.0"",
""source_count"": 7,
""cookie_source_count"": 2,
""proxy_configured"": false,
""log_directory"": ""D:/Logs"",
""log_file_path"": ""D:/Logs/musicdl-accessible.log""
}";

        DiagnosticsInfo diagnostics = JsonConvert.DeserializeObject<DiagnosticsInfo>(json);
        JObject serialized = JObject.Parse(JsonConvert.SerializeObject(diagnostics));

        Assert.Equal(
            new[]
            {
                "engine_version", "api_version", "musicdl_version", "python_version",
                "python_executable", "platform", "engine_pid", "engine_uptime_seconds",
                "engine_root", "download_directory", "download_directory_writable",
                "search_work_directory", "search_work_directory_writable",
                "upstream_project", "upstream_locked_version", "source_count",
                "cookie_source_count", "proxy_configured", "log_directory", "log_file_path"
            },
            serialized.Properties().Select(property => property.Name).ToArray());
        Assert.Equal("0.1.0", diagnostics.EngineVersion);
        Assert.Equal(1234, diagnostics.EnginePid);
        Assert.Equal(61, diagnostics.EngineUptimeSeconds);
        Assert.True(diagnostics.DownloadDirectoryWritable);
        Assert.False(diagnostics.SearchWorkDirectoryWritable);
        Assert.Equal(7, diagnostics.SourceCount);
        Assert.Equal(2, diagnostics.CookieSourceCount);
        Assert.False(diagnostics.ProxyConfigured);
        Assert.Equal("D:/Logs", diagnostics.LogDirectory);
        Assert.Equal("D:/Logs/musicdl-accessible.log", diagnostics.LogFilePath);
    }

    [Fact]
    public void Normalized_text_contains_every_safe_field_once_with_platform_newlines()
    {
        string text = CreateDiagnostics().ToNormalizedText();

        Assert.Equal(
            new[]
            {
                "引擎版本: 0.1.0",
                "API 版本: v1",
                "musicdl 版本: 2.14.0",
                "Python 版本: 3.13.12",
                "Python 路径: C:/Python/python.exe",
                "平台: Windows",
                "引擎进程 ID: 1234",
                "引擎运行时间（秒）: 61",
                "引擎根目录: D:/engine",
                "下载目录: D:/Music",
                "下载目录可写: 是",
                "搜索工作目录: D:/Search",
                "搜索工作目录可写: 否",
                "上游项目: CharlesPikachu/musicdl",
                "上游锁定版本: 2.14.0",
                "音源数量: 7",
                "需要 Cookie 的音源数量: 2",
                "代理已配置: 否",
                "日志目录: D:\\Logs",
                "日志文件: D:\\Logs\\musicdl-accessible.log"
            },
            text.Split(new[] { Environment.NewLine }, StringSplitOptions.None));
        Assert.DoesNotContain("token", text, StringComparison.OrdinalIgnoreCase);
    }

    internal static DiagnosticsInfo CreateDiagnostics()
    {
        return new DiagnosticsInfo
        {
            EngineVersion = "0.1.0",
            ApiVersion = "v1",
            MusicdlVersion = "2.14.0",
            PythonVersion = "3.13.12",
            PythonExecutable = "C:/Python/python.exe",
            Platform = "Windows",
            EnginePid = 1234,
            EngineUptimeSeconds = 61,
            EngineRoot = "D:/engine",
            DownloadDirectory = "D:/Music",
            DownloadDirectoryWritable = true,
            SearchWorkDirectory = "D:/Search",
            SearchWorkDirectoryWritable = false,
            UpstreamProject = "CharlesPikachu/musicdl",
            UpstreamLockedVersion = "2.14.0",
            SourceCount = 7,
            CookieSourceCount = 2,
            ProxyConfigured = false,
            LogDirectory = @"D:\Logs",
            LogFilePath = @"D:\Logs\musicdl-accessible.log"
        };
    }
}
