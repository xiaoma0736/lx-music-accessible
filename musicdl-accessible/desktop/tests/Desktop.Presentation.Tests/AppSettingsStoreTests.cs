using System;
using System.IO;
using Desktop.UI.Settings;
using Xunit;

public sealed class AppSettingsStoreTests
{
    [Fact]
    public void Load_GeneratesTokenAndDownloadDirectory()
    {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "settings.json");
        AppSettings settings = new AppSettingsStore(path).Load();

        Assert.False(string.IsNullOrWhiteSpace(settings.Token));
        Assert.Equal(5, settings.LimitPerSource);
        Assert.EndsWith(
            Path.Combine("MusicDLAccessible", "Downloads"),
            settings.DownloadDirectory,
            StringComparison.OrdinalIgnoreCase);
    }


    [Fact]
    public void Save_KeepsGeneratedTokenAndDownloadDirectory()
    {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "settings.json");
        AppSettingsStore store = new AppSettingsStore(path);
        AppSettings settings = store.Load();

        store.Save(settings);
        AppSettings loaded = store.Load();

        Assert.Equal(settings.Token, loaded.Token);
        Assert.Equal(settings.DownloadDirectory, loaded.DownloadDirectory);
        Assert.Equal(settings.LimitPerSource, loaded.LimitPerSource);
    }
}
