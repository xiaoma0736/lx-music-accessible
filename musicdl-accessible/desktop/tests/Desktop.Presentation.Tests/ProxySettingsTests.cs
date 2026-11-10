using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Desktop.Models;
using Desktop.UI.Security;
using Desktop.UI.Settings;
using Newtonsoft.Json;
using Xunit;

public sealed class ProxySettingsTests
{
    private const string SyntheticUsername = "SYNTHETIC-PROXY-USER-7301";
    private const string SyntheticPassword = "SYNTHETIC-PROXY-PASSWORD-7302";

    [Theory]
    [InlineData("none", "", 0, true)]
    [InlineData("http", "127.0.0.1", 8080, true)]
    [InlineData("socks5", "127.0.0.1", 1080, true)]
    [InlineData("ftp", "127.0.0.1", 8080, false)]
    [InlineData("http", "", 8080, false)]
    [InlineData("http", " ", 8080, false)]
    [InlineData("http", "proxy.example", 0, false)]
    [InlineData("http", "proxy.example", 65536, false)]
    [InlineData("http", "proxy.example", -1, false)]
    public void Validation_accepts_supported_modes_and_valid_ports_only(
        string mode,
        string host,
        int port,
        bool expected)
    {
        var configuration = new ProxyConfiguration
        {
            Mode = mode,
            Host = host,
            Port = port,
            Username = SyntheticUsername,
            Password = SyntheticPassword
        };

        Assert.Equal(expected, configuration.IsValid);
    }

    [Fact]
    public void Port_must_be_an_integer_in_the_dialog_contract()
    {
        Assert.False(ProxyConfiguration.IsPortTextValid(null));
        Assert.False(ProxyConfiguration.IsPortTextValid(""));
        Assert.False(ProxyConfiguration.IsPortTextValid(" 8080 "));
        Assert.False(ProxyConfiguration.IsPortTextValid("8080.5"));
        Assert.False(ProxyConfiguration.IsPortTextValid("eighty"));
        Assert.True(ProxyConfiguration.IsPortTextValid("1"));
        Assert.True(ProxyConfiguration.IsPortTextValid("65535"));
    }

    [Fact]
    public void Protected_settings_round_trip_proxy_fields_with_current_user_dpapi()
    {
        var protectedSettings = new ProtectedSettings();
        var configuration = CreateValidConfiguration();

        string encrypted = protectedSettings.ProtectProxyConfiguration(configuration);
        ProxyConfiguration decrypted = protectedSettings.UnprotectProxyConfiguration(encrypted);

        Assert.NotEqual(SyntheticUsername, encrypted, StringComparer.Ordinal);
        Assert.NotEqual(SyntheticPassword, encrypted, StringComparer.Ordinal);
        Assert.Equal(configuration.Mode, decrypted.Mode);
        Assert.Equal(configuration.Host, decrypted.Host);
        Assert.Equal(configuration.Port, decrypted.Port);
        Assert.Equal(configuration.Username, decrypted.Username);
        Assert.Equal(configuration.Password, decrypted.Password);
    }

    [Theory]
    [InlineData("not-valid-base64!")]
    [InlineData("eyJtb2RlIjoiaHR0cCIsImhvc3QiOiJwcm94eS5leGFtcGxlIiwicG9ydCI6ODA4MH0=")]
    public void Corrupt_or_malformed_proxy_payload_falls_back_to_none(string encrypted)
    {
        ProtectedSettings protectedSettings = new ProtectedSettings(
            bytes => bytes,
            bytes => { throw new InvalidOperationException("synthetic corrupt payload"); });

        ProxyConfiguration result = protectedSettings.UnprotectProxyConfiguration(encrypted);

        Assert.Equal("none", result.Mode);
        Assert.Equal(string.Empty, result.Host);
        Assert.Equal(0, result.Port);
        Assert.Equal(string.Empty, result.Username);
        Assert.Equal(string.Empty, result.Password);
    }

    [Fact]
    public void Protect_proxy_uses_utf8_snake_case_json_and_rejects_invalid_without_secret_output()
    {
        string plaintext = null;
        ProtectedSettings protectedSettings = new ProtectedSettings(
            bytes =>
            {
                plaintext = Encoding.UTF8.GetString(bytes);
                return bytes;
            },
            bytes => bytes);

        protectedSettings.ProtectProxyConfiguration(CreateValidConfiguration());
        Assert.Equal(
            "{\"mode\":\"socks5\",\"host\":\"proxy.example.invalid\",\"port\":1080,\"username\":\"SYNTHETIC-PROXY-USER-7301\",\"password\":\"SYNTHETIC-PROXY-PASSWORD-7302\"}",
            plaintext);

        var invalid = new ProxyConfiguration { Mode = "ftp", Host = "proxy.example.invalid", Port = 8080 };
        Exception exception = Record.Exception(() => protectedSettings.ProtectProxyConfiguration(invalid));

        Assert.IsType<ArgumentException>(exception);
        Assert.DoesNotContain(SyntheticUsername, exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(SyntheticPassword, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Settings_persist_only_the_encrypted_proxy_configuration()
    {
        string path = CreateSettingsPath();
        try
        {
            var protectedSettings = new ProtectedSettings();
            var settings = new AppSettings
            {
                EncryptedProxyConfiguration = protectedSettings.ProtectProxyConfiguration(CreateValidConfiguration())
            };
            var store = new AppSettingsStore(path);
            store.Save(settings);

            string persisted = File.ReadAllText(path);
            AppSettings loaded = store.Load();

            Assert.Contains("EncryptedProxyConfiguration", persisted, StringComparison.Ordinal);
            Assert.DoesNotContain(SyntheticUsername, persisted, StringComparison.Ordinal);
            Assert.DoesNotContain(SyntheticPassword, persisted, StringComparison.Ordinal);
            Assert.Equal(settings.EncryptedProxyConfiguration, loaded.EncryptedProxyConfiguration);
            var decrypted = new ProtectedSettings().UnprotectProxyConfiguration(loaded.EncryptedProxyConfiguration);
            Assert.Equal(SyntheticUsername, decrypted.Username);
            Assert.Equal(SyntheticPassword, decrypted.Password);
        }
        finally
        {
            DeleteRoot(path);
        }
    }

    [Fact]
    public void Settings_normalize_missing_proxy_configuration_to_empty()
    {
        string path = CreateSettingsPath();
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, "{}");
            AppSettings settings = new AppSettingsStore(path).Load();

            Assert.Equal(string.Empty, settings.EncryptedProxyConfiguration);
        }
        finally
        {
            DeleteRoot(path);
        }
    }

    private static ProxyConfiguration CreateValidConfiguration()
    {
        return new ProxyConfiguration
        {
            Mode = "socks5",
            Host = "proxy.example.invalid",
            Port = 1080,
            Username = SyntheticUsername,
            Password = SyntheticPassword
        };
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
