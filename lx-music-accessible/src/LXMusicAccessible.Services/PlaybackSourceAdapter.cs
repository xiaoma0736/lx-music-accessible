using LXMusicAccessible.Core.MusicApi;
using LXMusicAccessible.Models;

namespace LXMusicAccessible.Services;

/// <summary>播放协调模块内部的来源接缝；生产和测试适配器遵守同一顺序与取消语义。</summary>
public sealed record PlaybackSourceResolution(
    string Url,
    string InterfaceId,
    string InterfaceName,
    string Quality);

public interface IPlaybackSourceAdapter
{
    IReadOnlyList<string> GetAlternativeSourceIds(string currentSource);

    Task<PlaybackSourceResolution?> ResolveAsync(
        MusicInfo music,
        string quality,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<MusicInfo>> FindAlternativesAsync(
        MusicInfo music,
        string sourceId,
        CancellationToken cancellationToken);

    Task<PlaybackSourceResolution?> ResolveExactAsync(
        MusicInfo music,
        string sourceId,
        string quality,
        CancellationToken cancellationToken);
}

public sealed class MusicPlaybackSourceAdapter(
    MusicSourceService sources) : IPlaybackSourceAdapter
{
    private static readonly TimeSpan ResolutionBudget = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Apple Music 的解析包含整轨 HLS 分片下载与本地合成，10 秒的“取地址”预算会在合成完成前取消它。
    /// 这里按平台给独立预算，其他平台与原有行为完全一致。
    /// </summary>
    private static TimeSpan BudgetFor(string? source) =>
        KunyinMediaBackend.RequiresLocalAssembly(source)
            ? TimeSpan.FromSeconds(KunyinMediaBackend.AssemblyResolutionSeconds)
            : ResolutionBudget;

    public IReadOnlyList<string> GetAlternativeSourceIds(string currentSource)
    {
        // 这里必须返回「平台 id」：下游 FindAlternativesAsync 只会用 GetApi(platform) 搜索同曲，
        // 脚本音源 id（如 IKUN）没有对应的 IMusicApi，塞进来只会被静默丢弃，反而挤占回退预算。
        // 脚本音源（含 IKUN）由 MusicSourceService.GetPlayUrlCoreAsync 的第 2 级按平台统一遍历，
        // 无需也不能出现在这个列表里。
        return sources.GetEnabledSources()
            .Where(source => source.IsEnabled
                && source.Type == SourceType.BuiltIn
                && !string.Equals(source.Id, currentSource, StringComparison.OrdinalIgnoreCase))
            .Select(source => source.Id)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public async Task<PlaybackSourceResolution?> ResolveAsync(
        MusicInfo music,
        string quality,
        CancellationToken cancellationToken)
    {
        using var attempt = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        attempt.CancelAfter(BudgetFor(music.Source));
        try
        {
            return await sources.ResolvePlaybackAsync(
                music,
                music.Source,
                quality,
                attempt.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    public async Task<PlaybackSourceResolution?> ResolveExactAsync(
        MusicInfo music,
        string sourceId,
        string quality,
        CancellationToken cancellationToken)
    {
        using var attempt = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        attempt.CancelAfter(BudgetFor(music.Source));
        try
        {
            return await sources.ResolveExactPlaybackAsync(
                music,
                sourceId,
                quality,
                attempt.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    public async Task<IReadOnlyList<MusicInfo>> FindAlternativesAsync(
        MusicInfo music,
        string sourceId,
        CancellationToken cancellationToken)
    {
        var api = sources.GetApi(sourceId);
        if (api is null) return [];
        var result = await api.SearchAsync(
            MusicSearchMatcher.BuildSearchKeyword(music),
            1,
            20,
            "song",
            cancellationToken);
        return MusicSearchMatcher.FindBestMatches(result.Items, music);
    }
}
