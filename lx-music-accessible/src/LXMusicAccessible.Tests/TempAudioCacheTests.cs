using System;
using System.IO;
using System.Linq;
using LXMusicAccessible.Core.MusicApi;
using Xunit;

namespace LXMusicAccessible.Tests;

public sealed class TempAudioCacheTests
{
    [Fact]
    public void Prune_removes_expired_files_and_keeps_fresh_ones()
    {
        var directory = NewDirectory();
        try
        {
            var expired = Write(directory, "old.m4a", DateTime.UtcNow.AddDays(-30));
            var fresh = Write(directory, "new.m4a", DateTime.UtcNow);

            TempAudioCache.Prune(directory, TimeSpan.FromDays(7), 100);

            Assert.False(File.Exists(expired));
            Assert.True(File.Exists(fresh));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public void Prune_keeps_only_the_newest_files_when_the_count_is_exceeded()
    {
        var directory = NewDirectory();
        try
        {
            var oldest = Write(directory, "a.m4a", DateTime.UtcNow.AddMinutes(-30));
            Write(directory, "b.m4a", DateTime.UtcNow.AddMinutes(-20));
            Write(directory, "c.m4a", DateTime.UtcNow.AddMinutes(-10));
            var newest = Write(directory, "d.m4a", DateTime.UtcNow);

            TempAudioCache.Prune(directory, TimeSpan.FromDays(7), 2);

            Assert.False(File.Exists(oldest));
            var remaining = Directory.GetFiles(directory).Select(Path.GetFileName).OrderBy(name => name).ToArray();
            Assert.Equal(new[] { "c.m4a", "d.m4a" }, remaining);
            Assert.True(File.Exists(newest));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public void Prune_ignores_a_directory_that_does_not_exist()
    {
        var directory = Path.Combine(Path.GetTempPath(), "lxmusic-missing-" + Guid.NewGuid().ToString("N"));

        TempAudioCache.Prune(directory, TimeSpan.FromDays(1), 10);

        Assert.False(Directory.Exists(directory));
    }

    private static string NewDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), "lxmusic-cache-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }

    private static string Write(string directory, string name, DateTime lastWriteUtc)
    {
        var path = Path.Combine(directory, name);
        File.WriteAllBytes(path, new byte[] { 1, 2, 3 });
        File.SetLastWriteTimeUtc(path, lastWriteUtc);
        return path;
    }
}
