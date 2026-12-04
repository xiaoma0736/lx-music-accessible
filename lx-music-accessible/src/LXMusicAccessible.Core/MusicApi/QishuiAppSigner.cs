using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace LXMusicAccessible.Core.MusicApi;

/// <summary>汽水 App 端签名所需的设备身份；必须与实际登录/请求使用的设备一致。</summary>
public sealed record QishuiSignerIdentity(
    string DeviceId,
    string InstallId,
    string Fingerprint,
    string UserAgent);

/// <summary>一次应用级签名结果（X-Helios / X-Medusa）。</summary>
public sealed record QishuiAppSignature(IReadOnlyDictionary<string, string> Headers);

/// <summary>
/// 汽水 App 端整曲签名器。实现可以调用官方客户端自带的 bdms.node，
/// 也可以用外部签名服务；不可用时返回 null，让播放回退到试听。
/// </summary>
public interface IQishuiAppSigner
{
    bool IsAvailable { get; }

    QishuiSignerIdentity Identity { get; }

    Task<QishuiAppSignature?> SignAsync(
        string url,
        string body,
        IReadOnlyDictionary<string, string> headers,
        CancellationToken cancellationToken = default);
}
