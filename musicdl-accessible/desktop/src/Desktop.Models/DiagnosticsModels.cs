using System;
using Newtonsoft.Json;

namespace Desktop.Models
{
    public sealed class DiagnosticsInfo
    {
        [JsonProperty("engine_version")]
        public string EngineVersion { get; set; }

        [JsonProperty("api_version")]
        public string ApiVersion { get; set; }

        [JsonProperty("musicdl_version")]
        public string MusicdlVersion { get; set; }

        [JsonProperty("python_version")]
        public string PythonVersion { get; set; }

        [JsonProperty("python_executable")]
        public string PythonExecutable { get; set; }

        [JsonProperty("platform")]
        public string Platform { get; set; }

        [JsonProperty("engine_pid")]
        public int EnginePid { get; set; }

        [JsonProperty("engine_uptime_seconds")]
        public int EngineUptimeSeconds { get; set; }

        [JsonProperty("engine_root")]
        public string EngineRoot { get; set; }

        [JsonProperty("download_directory")]
        public string DownloadDirectory { get; set; }

        [JsonProperty("download_directory_writable")]
        public bool DownloadDirectoryWritable { get; set; }

        [JsonProperty("search_work_directory")]
        public string SearchWorkDirectory { get; set; }

        [JsonProperty("search_work_directory_writable")]
        public bool SearchWorkDirectoryWritable { get; set; }

        [JsonProperty("upstream_project")]
        public string UpstreamProject { get; set; }

        [JsonProperty("upstream_locked_version")]
        public string UpstreamLockedVersion { get; set; }

        [JsonProperty("source_count")]
        public int SourceCount { get; set; }

        [JsonProperty("cookie_source_count")]
        public int CookieSourceCount { get; set; }

        [JsonProperty("proxy_configured")]
        public bool ProxyConfigured { get; set; }

        [JsonProperty("log_directory")]
        public string LogDirectory { get; set; }

        [JsonProperty("log_file_path")]
        public string LogFilePath { get; set; }

        public string ToNormalizedText()
        {
            string[] lines = new[]
            {
                "引擎版本: " + Value(EngineVersion),
                "API 版本: " + Value(ApiVersion),
                "musicdl 版本: " + Value(MusicdlVersion),
                "Python 版本: " + Value(PythonVersion),
                "Python 路径: " + Value(PythonExecutable),
                "平台: " + Value(Platform),
                "引擎进程 ID: " + EnginePid.ToString(),
                "引擎运行时间（秒）: " + EngineUptimeSeconds.ToString(),
                "引擎根目录: " + Value(EngineRoot),
                "下载目录: " + Value(DownloadDirectory),
                "下载目录可写: " + YesNo(DownloadDirectoryWritable),
                "搜索工作目录: " + Value(SearchWorkDirectory),
                "搜索工作目录可写: " + YesNo(SearchWorkDirectoryWritable),
                "上游项目: " + Value(UpstreamProject),
                "上游锁定版本: " + Value(UpstreamLockedVersion),
                "音源数量: " + SourceCount.ToString(),
                "需要 Cookie 的音源数量: " + CookieSourceCount.ToString(),
                "代理已配置: " + YesNo(ProxyConfigured),
                "日志目录: " + Value(LogDirectory),
                "日志文件: " + Value(LogFilePath)
            };
            return string.Join(Environment.NewLine, lines);
        }

        private static string Value(string value)
        {
            return value ?? string.Empty;
        }

        private static string YesNo(bool value)
        {
            return value ? "是" : "否";
        }
    }
}
