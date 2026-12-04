using System.Net;
using System.Net.Sockets;
using System.Reflection;
using LXMusicAccessible.Core.MusicApi;
using Xunit;

namespace LXMusicAccessible.Tests;

public sealed class SourceDownloadFailureReportingTests
{
    /// <summary>
    /// 传输层故障必须归类成网络类失败码。归类成 script_stage_failed 会让界面播报
    /// “请检查脚本格式”，把服务端下线或证书问题误导成脚本本身有问题。
    /// </summary>
    [Fact]
    public void Tls_handshake_closed_by_peer_is_not_reported_as_a_script_problem()
    {
        // 与真实 c.wwwweb.top 的失败形态一致：外层 WebException 状态笼统，
        // 真正的 TLS 线索在内层 IOException 的消息里。
        var exception = new HttpRequestException(
            "发送请求时出错。",
            new WebException(
                "基础连接已经关闭: 发送时发生错误。",
                new IOException("由于远程方已关闭传输流，身份验证失败。")));

        Assert.Equal("tls_handshake_failed", Classify(exception));
    }

    [Fact]
    public void Secure_channel_status_is_reported_as_a_tls_failure()
    {
        var exception = new HttpRequestException(
            "发送请求时出错。",
            new WebException("安全通道失败", WebExceptionStatus.SecureChannelFailure));

        Assert.Equal("tls_handshake_failed", Classify(exception));
    }

    [Fact]
    public void Unresolvable_host_is_reported_as_a_dns_failure()
    {
        var exception = new HttpRequestException(
            "发送请求时出错。",
            new WebException("找不到主机", WebExceptionStatus.NameResolutionFailure));

        Assert.Equal("dns_resolution_failed", Classify(exception));
    }

    [Fact]
    public void Socket_host_not_found_is_reported_as_a_dns_failure()
    {
        var exception = new HttpRequestException(
            "发送请求时出错。",
            new SocketException((int)SocketError.HostNotFound));

        Assert.Equal("dns_resolution_failed", Classify(exception));
    }

    [Fact]
    public void Timeout_is_reported_as_a_timeout()
    {
        var exception = new HttpRequestException(
            "发送请求时出错。",
            new WebException("操作超时", WebExceptionStatus.Timeout));

        Assert.Equal("request_timeout", Classify(exception));
    }

    [Fact]
    public void Connection_refused_is_reported_as_unreachable()
    {
        var exception = new HttpRequestException(
            "发送请求时出错。",
            new WebException("无法连接到远程服务器", WebExceptionStatus.ConnectFailure));

        Assert.Equal("network_unreachable", Classify(exception));
    }

    /// <summary>已有的安全拒绝码必须原样透传，不能被重新归类。</summary>
    [Fact]
    public void Security_rejection_codes_pass_through_unchanged()
    {
        var exception = new HttpRequestException(
            "发送请求时出错。",
            new ScriptNetworkException("network_target_blocked"));

        Assert.Equal("network_target_blocked", Classify(exception));
    }

    /// <summary>与网络无关的解析故障保持原有的泛化码。</summary>
    [Fact]
    public void Non_network_failure_keeps_the_generic_stage_code()
    {
        Assert.Equal("script_stage_failed", Classify(new InvalidOperationException("解析失败")));
    }

    /// <summary>
    /// 下载阶段失败必须以 DownloadFailed 状态连同失败码返回，而不是 null。
    /// 返回 null 会让界面退回泛化提示，丢掉真实原因。
    /// </summary>
    [Fact]
    public async Task Download_failure_surfaces_the_classified_reason()
    {
        // 客户端会在发送前校验目标地址，因此必须注入解析器，否则请求到不了 handler。
        var networkClient = new ScriptNetworkClient(
            new ThrowingHandler(new HttpRequestException(
                "发送请求时出错。",
                new WebException(
                    "基础连接已经关闭: 发送时发生错误。",
                    new IOException("由于远程方已关闭传输流，身份验证失败。")))),
            (_, _) => Task.FromResult(new[] { IPAddress.Parse("93.184.216.34") }));
        using var scriptSource = new ScriptMusicSource(
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ScriptMusicSource>.Instance,
            networkClient);

        var info = await scriptSource.StageFromUrlAsync(
            "https://unreachable.example/script/lxmusic?key=test",
            "script_probe");

        Assert.Null(info);
        Assert.Equal("tls_handshake_failed", scriptSource.LastFailureCode);
    }

    private static string Classify(Exception exception)
    {
        var method = typeof(ScriptMusicSource).GetMethod(
            "ClassifyDownloadFailure",
            BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(method);
        return (string)method!.Invoke(null, [exception])!;
    }

    private sealed class ThrowingHandler(Exception exception) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
            => throw exception;
    }
}
