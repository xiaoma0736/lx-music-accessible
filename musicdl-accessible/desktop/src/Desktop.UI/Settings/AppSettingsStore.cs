using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using Desktop.UI.Security;
using Newtonsoft.Json;

namespace Desktop.UI.Settings
{
    public sealed class AppSettings
    {
        public AppSettings()
        {
            BaseUrl = "http://127.0.0.1:8765";
            Token = string.Empty;
            DownloadDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "MusicDLAccessible",
                "Downloads");
            LimitPerSource = 5;
            SelectedSourceIds = new List<string>();
            EncryptedSourceCookies = string.Empty;
            EncryptedProxyConfiguration = string.Empty;
            EncryptedToken = string.Empty;
            WindowWidth = 1100;
            WindowHeight = 760;
        }

        public string BaseUrl { get; set; }

        public string Token { get; set; }

        public bool ShouldSerializeToken()
        {
            return false;
        }

        public List<string> SelectedSourceIds { get; set; }

        public int WindowWidth { get; set; }

        public string DownloadDirectory { get; set; }

        public int LimitPerSource { get; set; }

        public string EncryptedSourceCookies { get; set; }

        public string EncryptedProxyConfiguration { get; set; }

        public string EncryptedToken { get; set; }

        public int WindowHeight { get; set; }
    }

    public sealed class AppSettingsStore
    {
        private const string TokenPayloadKeyName = "value";
        private readonly string _filePath;
        private readonly object _writeLock = new object();
        private readonly ProtectedSettings _protectedSettings = new ProtectedSettings();

        public AppSettingsStore()
            : this(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "MusicDLAccessible",
                "settings.json"))
        {
        }

        public AppSettingsStore(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                throw new ArgumentException("Settings file path cannot be empty.", nameof(filePath));
            }

            _filePath = filePath;
        }

        public string FilePath
        {
            get { return _filePath; }
        }

        public AppSettings Load()
        {
            lock (_writeLock)
            {
                if (!File.Exists(_filePath))
                {
                    return Normalize(new AppSettings(), generateMissingToken: true);
                }

                try
                {
                    AppSettings settings = JsonConvert.DeserializeObject<AppSettings>(
                        File.ReadAllText(_filePath));
                    AppSettings result = Normalize(settings, generateMissingToken: false);
                    return DecryptToken(result);
                }
                catch (Exception exception) when (IsJsonOrIoException(exception))
                {
                    return Normalize(new AppSettings(), generateMissingToken: true);
                }
            }
        }

        public void Save(AppSettings settings)
        {
            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            lock (_writeLock)
            {
                string directory = Path.GetDirectoryName(_filePath);
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                AppSettings normalized = Normalize(settings, generateMissingToken: false);
                EncryptToken(normalized);
                string temporaryPath = _filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    string json = JsonConvert.SerializeObject(
                        normalized,
                        Formatting.Indented,
                        new JsonSerializerSettings
                        {
                            NullValueHandling = NullValueHandling.Ignore,
                            Culture = CultureInfo.InvariantCulture
                        });
                    File.WriteAllText(temporaryPath, json);
                    File.Copy(temporaryPath, _filePath, true);
                }
                finally
                {
                    if (File.Exists(temporaryPath))
                    {
                        File.Delete(temporaryPath);
                    }
                }
            }
        }

        private static AppSettings Normalize(AppSettings settings, bool generateMissingToken)
        {
            AppSettings result = settings ?? new AppSettings();
            if (string.IsNullOrWhiteSpace(result.BaseUrl))
            {
                result.BaseUrl = "http://127.0.0.1:8765";
            }

            if (string.IsNullOrWhiteSpace(result.Token))
            {
                result.Token = generateMissingToken ? GenerateToken() : string.Empty;
            }

            if (result.LimitPerSource < 1 || result.LimitPerSource > 20)
            {
                result.LimitPerSource = 5;
            }

            if (string.IsNullOrWhiteSpace(result.DownloadDirectory))
            {
                result.DownloadDirectory = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "MusicDLAccessible",
                    "Downloads");
            }

            if (string.Equals(result.DownloadDirectory, GetLegacyDefaultDownloadDirectory(), StringComparison.OrdinalIgnoreCase))
            {
                result.DownloadDirectory = GetDefaultDownloadDirectory();
            }

            if (result.EncryptedSourceCookies == null)
            {
                result.EncryptedSourceCookies = string.Empty;
            }

            if (result.EncryptedProxyConfiguration == null)
            {
                result.EncryptedProxyConfiguration = string.Empty;
            }

            if (result.EncryptedToken == null)
            {
                result.EncryptedToken = string.Empty;
            }

            if (result.SelectedSourceIds == null)
            {
                result.SelectedSourceIds = new List<string>();
            }

            if (result.WindowWidth <= 0)
            {
                result.WindowWidth = 1100;
            }

            if (result.WindowHeight <= 0)
            {
                result.WindowHeight = 760;
            }

            return result;
        }

        private AppSettings DecryptToken(AppSettings settings)
        {
            if (!string.IsNullOrWhiteSpace(settings.Token))
            {
                return settings;
            }

            if (string.IsNullOrWhiteSpace(settings.EncryptedToken))
            {
                return settings;
            }

            IReadOnlyDictionary<string, string> values = _protectedSettings.Unprotect(settings.EncryptedToken);
            settings.Token = values.TryGetValue(TokenPayloadKeyName, out string token)
                ? token ?? string.Empty
                : string.Empty;
            return settings;
        }

        private void EncryptToken(AppSettings settings)
        {
            settings.EncryptedToken = string.IsNullOrWhiteSpace(settings.Token)
                ? string.Empty
                : _protectedSettings.Protect(new Dictionary<string, string>
                {
                    [TokenPayloadKeyName] = settings.Token
                });
        }

        private static string GenerateToken()
        {
            byte[] bytes = new byte[32];
            using (RandomNumberGenerator generator = RandomNumberGenerator.Create())
            {
                generator.GetBytes(bytes);
            }

            return Convert.ToBase64String(bytes)
                .TrimEnd('=')
                .Replace('+', '-')
                .Replace('/', '_');
        }

        private static string GetDefaultDownloadDirectory()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "MusicDLAccessible",
                "Downloads");
        }

        private static string GetLegacyDefaultDownloadDirectory()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                "Music",
                "MusicDLAccessible");
        }

        private static bool IsSameDownloadDirectory(string first, string second)
        {
            if (string.IsNullOrWhiteSpace(first) || string.IsNullOrWhiteSpace(second))
            {
                return false;
            }

            return string.Equals(
                Path.GetFullPath(first).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                Path.GetFullPath(second).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsJsonOrIoException(Exception exception)
        {
            return exception is JsonException || exception is IOException || exception is UnauthorizedAccessException;
        }
    }
}
