using System;
using System.IO;
using Desktop.UI.Settings;
using Xunit;

public sealed class AppSettingsDownloadDirectoryTests
{
    [Fact]
    public void Load_UsesLocalApplicationDataInsteadOfProtectedMusicFolder()
    {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "settings.json");
        AppSettings settings = new AppSettingsStore(path).Load();

        string expectedRoot = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        Assert.StartsWith(expectedRoot, settings.DownloadDirectory, StringComparison.OrdinalIgnoreCase);
        Assert.EndsWith(
            Path.Combine("MusicDLAccessible", "Downloads"),
            settings.DownloadDirectory,
            StringComparison.OrdinalIgnoreCase);
    }


    [Fact]
    public void Load_MigratesLegacyDefaultMusicDirectoryToLocalApplicationData()
    {
        string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        string legacyDefault = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "Music",
            "MusicDLAccessible");
        string json = "{\"Token\":\"saved-token\",\"DownloadDirectory\":\"" +
            legacyDefault.Replace("\\", "\\\\") + "\",\"LimitPerSource\":3}";
        string path = Path.Combine(directory, "settings.json");
        Directory.CreateDirectory(directory);
        File.WriteAllText(path, json);

        AppSettings settings = new AppSettingsStore(path).Load();

        Assert.Equal("saved-token", settings.Token);
        Assert.Equal(3, settings.LimitPerSource);
        string expectedRoot = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        Assert.StartsWith(expectedRoot, settings.DownloadDirectory, StringComparison.OrdinalIgnoreCase);
        Assert.EndsWith(
            Path.Combine("MusicDLAccessible", "Downloads"),
            settings.DownloadDirectory,
            StringComparison.OrdinalIgnoreCase);
    }


    [Fact]
    public void Load_PreservesUserChosenCustomDownloadDirectory()
    {
        string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        string custom = Path.Combine(directory, "MyMusic");
        string json = "{\"Token\":\"saved-token\",\"DownloadDirectory\":\"" +
            custom.Replace("\\", "\\\\") + "\"}";
        string path = Path.Combine(directory, "settings.json");
        Directory.CreateDirectory(directory);
        File.WriteAllText(path, json);

        AppSettings settings = new AppSettingsStore(path).Load();

        Assert.Equal(custom, settings.DownloadDirectory);
    }
}
