using System;
using Desktop.Models;
using Xunit;

public sealed class ErrorCatalogTests
{
    [Theory]
    [InlineData("network_unavailable", "网络连接不可用。请检查网络或代理设置后重试。")]
    [InlineData("download_directory_access_denied", "下载目录访问被 Windows 拒绝。请在设置中选择其他目录。")]
    [InlineData("engine_not_ready", "引擎尚未准备完成。请稍后重试或重启应用。")]
    [InlineData("source_requires_cookie", "该音源需要 Cookie。请打开 Cookie 设置并填写有效 Cookie。")]
    [InlineData("source_unavailable", "音源暂时不可用。可以稍后重试或选择其他音源。")]
    [InlineData("source_no_results", "该关键词在此音源没有返回结果。")]
    [InlineData("disk_space_low", "磁盘空间不足。请清理下载目录所在磁盘。")]
    [InlineData("file_not_available", "下载文件不存在或不可访问。请重试下载；如果持续失败，请检查下载目录。")]
    [InlineData("file_name_invalid", "文件名无效。请修改歌曲名称后重试。")]
    [InlineData("upstream_changed", "音源接口已变化。请更新引擎或选择其他音源。")]
    [InlineData("unknown", "发生未分类错误。请重试；如果持续失败，请查看诊断信息。")]
    public void Normalize_maps_every_stable_code_to_actionable_chinese_text(
        string code,
        string expected)
    {
        ActionableError error = ErrorCatalog.Normalize(code);

        Assert.Equal(code, error.Code);
        Assert.Equal(expected, error.Message);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("search_failed")]
    public void Unknown_or_non_catalog_codes_are_stable(string code)
    {
        ActionableError error = ErrorCatalog.Normalize(code);

        Assert.Equal("unknown", error.Code);
        Assert.Equal("发生未分类错误。请重试；如果持续失败，请查看诊断信息。", error.Message);
    }

    [Fact]
    public void Unknown_exception_exposes_type_only_and_never_message_or_stack()
    {
        var exception = new InvalidOperationException(
            "password=secret\nTraceback: file engine.cs line 99");

        ActionableError error = ErrorCatalog.FromException(exception);

        Assert.Equal("unknown", error.Code);
        Assert.Equal(
            "发生未分类错误（InvalidOperationException）。请重试；如果持续失败，请查看诊断信息。",
            error.Message);
        Assert.DoesNotContain("secret", error.Message);
        Assert.DoesNotContain("Traceback", error.Message);
    }

    [Fact]
    public void Actionable_error_uses_snake_case_json_keys()
    {
        string json = Newtonsoft.Json.JsonConvert.SerializeObject(
            ErrorCatalog.Normalize("source_requires_cookie"));

        Assert.Contains("\"code\":\"source_requires_cookie\"", json);
        Assert.Contains("\"message\":\"该音源需要 Cookie。请打开 Cookie 设置并填写有效 Cookie。\"", json);
    }
}
