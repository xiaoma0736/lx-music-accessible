using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace Desktop.Models
{
    public sealed class ActionableError
    {
        public ActionableError(string code, string message)
        {
            Code = code;
            Message = message;
        }

        [JsonProperty("code")]
        public string Code { get; private set; }

        [JsonProperty("message")]
        public string Message { get; private set; }
    }

    public static class ErrorCatalog
    {
        private static readonly Dictionary<string, string> Messages =
            new Dictionary<string, string>(StringComparer.Ordinal);

        static ErrorCatalog()
        {
            Messages.Add("network_unavailable", "网络连接不可用。请检查网络或代理设置后重试。");
            Messages.Add(
                "download_directory_access_denied",
                "下载目录访问被 Windows 拒绝。请在设置中选择其他目录。");
            Messages.Add("engine_not_ready", "引擎尚未准备完成。请稍后重试或重启应用。");
            Messages.Add("source_requires_cookie", "该音源需要 Cookie。请打开 Cookie 设置并填写有效 Cookie。");
            Messages.Add("source_unavailable", "音源暂时不可用。可以稍后重试或选择其他音源。");
            Messages.Add("source_no_results", "该关键词在此音源没有返回结果。");
            Messages.Add("disk_space_low", "磁盘空间不足。请清理下载目录所在磁盘。");
            Messages.Add("file_name_invalid", "文件名无效。请修改歌曲名称后重试。");
            Messages.Add("file_not_available", "下载文件不存在或不可访问。请重试下载；如果持续失败，请检查下载目录。");
            Messages.Add("upstream_changed", "音源接口已变化。请更新引擎或选择其他音源。");
            Messages.Add("unknown", "发生未分类错误。请重试；如果持续失败，请查看诊断信息。");
        }

        public static ActionableError Normalize(string code)
        {
            string message;
            if (!Messages.TryGetValue(code ?? string.Empty, out message))
            {
                return new ActionableError(
                    "unknown",
                    Messages["unknown"]);
            }

            return new ActionableError(code, message);
        }

        public static ActionableError FromException(Exception exception)
        {
            string typeName = exception == null
                ? string.Empty
                : exception.GetType().Name;
            return new ActionableError(
                "unknown",
                "发生未分类错误（" + typeName + "）。请重试；如果持续失败，请查看诊断信息。");
        }
    }
}
