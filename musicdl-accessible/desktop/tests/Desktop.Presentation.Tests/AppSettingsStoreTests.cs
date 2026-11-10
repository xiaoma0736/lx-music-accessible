using System;
using System.Collections.Generic;
using System.IO;
using Desktop.UI.Security;
using Desktop.UI.Settings;
using Newtonsoft.Json.Linq;
using Xunit;

public sealed class AppSettingsStoreTests
{
    private const string SyntheticToken = "SYNTHETIC-ENGINE-TOKEN-7301";

    [Fact]
    public void Load_GeneratesTokenAndDownloadDirectory()
    {
        string path = CreateSettingsPath();
        try
        {
            AppSettings settings = new AppSettingsStore(path).Load();

            Assert.False(string.IsNullOrWhiteSpace(settings.Token));
            Assert.Equal(5, settings.LimitPerSource);
            Assert.EndsWith(
                Path.Combine("MusicDLAccessible", "Downloads"),
                settings.DownloadDirectory,
                StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            DeleteRoot(path);
        }
    }

    [Fact]
    public void Save_RoundTripsTokenThroughCurrentUserProtectedUtf8PayloadWithoutPlaintext()
    {
        string path = CreateSettingsPath();
        try
        {
            var store = new AppSettingsStore(path);
            var settings = new AppSettings { Token = SyntheticToken };

            store.Save(settings);
            JObject persisted = ReadJson(path);
            string encryptedToken = PersistedEncryptedToken(persisted);
            AppSettings loaded = store.Load();

            Assert.Null(persisted.Property("Token"));
            Assert.DoesNotContain(SyntheticToken, encryptedToken, StringComparison.Ordinal);
            Assert.Equal(
                SyntheticToken,
                Assert.Single(new ProtectedSettings().Unprotect(encryptedToken)).Value);
            Assert.Equal(SyntheticToken, loaded.Token);
        }
        finally
        {
            DeleteRoot(path);
        }
    }

    [Fact]
    public void Save_MigratesLegacyPlaintextTokenToEncryptedTokenOnNextSave()
    {
        string path = CreateSettingsPath();
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, "{\"Token\":\"" + SyntheticToken + "\"}");
            var store = new AppSettingsStore(path);

            AppSettings loaded = store.Load();
            store.Save(loaded);

            JObject persisted = ReadJson(path);
            string encryptedToken = PersistedEncryptedToken(persisted);
            AppSettings normalized = store.Load();

            Assert.Equal(SyntheticToken, loaded.Token);
            Assert.Null(persisted.Property("Token"));
            Assert.DoesNotContain(SyntheticToken, File.ReadAllText(path), StringComparison.Ordinal);
            Assert.Equal(
                SyntheticToken,
                Assert.Single(new ProtectedSettings().Unprotect(encryptedToken)).Value);
            Assert.Equal(SyntheticToken, normalized.Token);
        }
        finally
        {
            DeleteRoot(path);
        }
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"EncryptedToken\":\"AQID\"}")]
    public void Load_MissingOrCorruptEncryptedTokenUsesEmptyTokenAndSafelyPersists(string json)
    {
        string path = CreateSettingsPath();
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, json);
            var store = new AppSettingsStore(path);

            AppSettings loaded = store.Load();
            store.Save(loaded);
            JObject persisted = ReadJson(path);
            AppSettings savedAgain = store.Load();

            Assert.Equal(string.Empty, loaded.Token);
            Assert.Null(persisted.Property("Token"));
            Assert.Equal(string.Empty, savedAgain.Token);
        }
        finally
        {
            DeleteRoot(path);
        }
    }

    private static JObject ReadJson(string path)
    {
        return JObject.Parse(File.ReadAllText(path));
    }

    private static string PersistedEncryptedToken(JObject persisted)
    {
        JProperty property = persisted.Property("EncryptedToken");
        Assert.NotNull(property);
        return Assert.IsType<JValue>(property.Value).Value<string>();
    }

    private static string CreateSettingsPath()
    {
        return Path.Combine(
            Path.GetTempPath(),
            "MusicDLAccessibleTests",
            Guid.NewGuid().ToString("N"),
            "settings.json");
    }

    private static void DeleteRoot(string path)
    {
        string root = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(root) && Directory.Exists(root))
        {
            Directory.Delete(root, true);
        }
    }
}
