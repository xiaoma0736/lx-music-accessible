namespace LXMusicAccessible.Core.MusicApi;

/// <summary>
/// 汽水音乐登录态读取接缝。未登录时返回 null，搜索与试听仍可正常工作；
/// 只有官方客户端签名整曲链路需要 sessionid。
/// </summary>
public interface IQishuiSessionProvider
{
    Task<string?> GetSessionidAsync(CancellationToken cancellationToken = default);
}
