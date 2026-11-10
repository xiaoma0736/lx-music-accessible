using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Desktop.UI.Security;
using Desktop.UI.Settings;
using Xunit;

public sealed class ProtectedSettingsTests
{
    private const string SyntheticCookie = "SYNTHETIC-COOKIE-7301";

    [Fact]
    public void RoundTripsUtf8JsonDictionaryThroughInjectableProtectionDelegate()
    {
        var protectedSettings = new ProtectedSettings(
            bytes => bytes.Reverse().ToArray(),
            bytes => bytes.Reverse().ToArray());

        string encrypted = protectedSettings.Protect(new Dictionary<string, string>
        {
            ["QQMusicClient"] = SyntheticCookie
        });
        IReadOnlyDictionary<string, string> decrypted = protectedSettings.Unprotect(encrypted);

        Assert.NotEqual(SyntheticCookie, encrypted);
        var item = Assert.Single(decrypted);
        Assert.Equal("QQMusicClient", item.Key);
        Assert.Equal(SyntheticCookie, item.Value);
    }

    [Fact]
    public void MalformedEncryptedPayloadFallsBackToEmptyDictionary()
    {
        var protectedSettings = new ProtectedSettings(
            bytes => bytes,
            bytes => { throw new InvalidOperationException("synthetic corrupt payload"); });

        IReadOnlyDictionary<string, string> result = protectedSettings.Unprotect("not-valid-base64!");
        IReadOnlyDictionary<string, string> decryptFailure = protectedSettings.Unprotect(Convert.ToBase64String(new byte[] { 1, 2, 3 }));

        Assert.Empty(result);
        Assert.Empty(decryptFailure);
    }

    [Fact]
    public void SettingsPersistOnlyEncryptedSourceCookies()
    {
        string path = CreateSettingsPath();
        try
        {
            ProtectedSettings protection = new ProtectedSettings();
            var settings = new AppSettings();
            settings.EncryptedSourceCookies = protection.Protect(new Dictionary<string, string>
            {
                ["QQMusicClient"] = SyntheticCookie
            });
            var store = new AppSettingsStore(path);
            store.Save(settings);

            string persisted = File.ReadAllText(path);
            AppSettings loaded = store.Load();

            Assert.Contains("EncryptedSourceCookies", persisted, StringComparison.Ordinal);
            Assert.DoesNotContain(SyntheticCookie, persisted, StringComparison.Ordinal);
            Assert.Equal(settings.EncryptedSourceCookies, loaded.EncryptedSourceCookies);
            Assert.Equal(
                SyntheticCookie,
                Assert.Single(new ProtectedSettings().Unprotect(loaded.EncryptedSourceCookies)).Value);
        }
        finally
        {
            DeleteRoot(path);
        }
    }

    [Fact]
    public void LoadDoesNotRequireCookieDecryptionAndMalformedPersistedValueRemainsSafe()
    {
        string path = CreateSettingsPath();
        try
        {
                        Directory.CreateDirectory(Path.GetDirectoryName(path));
                        File.WriteAllText(path, "{\"EncryptedSourceCookies\":\"corrupt-payload\"}");
            AppSettings settings = new AppSettingsStore(path).Load();

            Assert.Equal("corrupt-payload", settings.EncryptedSourceCookies);
            Assert.Empty(new ProtectedSettings().Unprotect(settings.EncryptedSourceCookies));
        }
        finally
        {
            DeleteRoot(path);
        }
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
