namespace LXMusicAccessible.Core.MusicApi;

/// <summary>
/// 解密、HLS 合成产生的临时音频缓存。这些文件按曲目复用，不会随播放结束删除，
/// 因此必须在写入后按时间和数量回收，避免长期使用后占满磁盘。
/// </summary>
public static class TempAudioCache
{
    /// <summary>
    /// 保留最近 <paramref name="maxFiles"/> 个且未超过 <paramref name="maxAge"/> 的文件。
    /// 任何失败都静默忽略——缓存清理不能影响播放。
    /// </summary>
    public static void Prune(string directory, TimeSpan maxAge, int maxFiles)
    {
        try
        {
            var info = new DirectoryInfo(directory);
            if (!info.Exists) return;
            var cutoff = DateTime.UtcNow - maxAge;
            var files = info.EnumerateFiles()
                .OrderByDescending(file => file.LastWriteTimeUtc)
                .ToArray();
            for (var index = 0; index < files.Length; index++)
            {
                if (index < maxFiles && files[index].LastWriteTimeUtc >= cutoff) continue;
                try { files[index].Delete(); }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    // 单个文件被播放器占用时跳过，下次播放再回收。
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // 目录不可枚举（被删除、无权限）时放弃本轮回收，不影响播放。
        }
    }
}
