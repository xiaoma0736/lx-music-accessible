using LXMusicAccessible.Core.MusicApi;
using LXMusicAccessible.Data;

namespace LXMusicAccessible.Services;

/// <summary>
/// 从本机已保存的账号记录读取汽水音乐 sessionid；不存在时返回 null。
/// 凭据由 DataService 使用 DPAPI 加密保存，这里不写日志、不外发。
/// </summary>
public sealed class QishuiSessionProvider(IDataService dataService) : IQishuiSessionProvider
{
    private const string Platform = "qishui";

    public async Task<string?> GetSessionidAsync(CancellationToken cancellationToken = default)
    {
        var account = await dataService.GetAccountAsync(Platform).ConfigureAwait(false);
        return string.IsNullOrWhiteSpace(account?.AuthData) ? null : account!.AuthData;
    }
}
