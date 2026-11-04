using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Newtonsoft.Json;

namespace Desktop.UI.Settings
{
    public sealed class AppSettings
    {
        public AppSettings()
        {
            BaseUrl = "http://127.0.0.1:8765";
            Token = string.Empty;
            SelectedSourceIds = new List<string>();
            WindowWidth = 1100;
            WindowHeight = 760;
        }

        public string BaseUrl { get; set; }

        public string Token { get; set; }

        public List<string> SelectedSourceIds { get; set; }

        public int WindowWidth { get; set; }

        public int WindowHeight { get; set; }
    }

    public sealed class AppSettingsStore
    {
        private readonly string _filePath;
        private readonly object _writeLock = new object();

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
                    return new AppSettings();
                }

                try
                {
                    AppSettings settings = JsonConvert.DeserializeObject<AppSettings>(
                        File.ReadAllText(_filePath));
                    return Normalize(settings);
                }
                catch (Exception exception) when (IsJsonOrIoException(exception))
                {
                    return new AppSettings();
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

                string temporaryPath = _filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    string json = JsonConvert.SerializeObject(
                        Normalize(settings),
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

        private static AppSettings Normalize(AppSettings settings)
        {
            AppSettings result = settings ?? new AppSettings();
            if (string.IsNullOrWhiteSpace(result.BaseUrl))
            {
                result.BaseUrl = "http://127.0.0.1:8765";
            }

            if (result.Token == null)
            {
                result.Token = string.Empty;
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

        private static bool IsJsonOrIoException(Exception exception)
        {
            return exception is JsonException || exception is IOException || exception is UnauthorizedAccessException;
        }
    }
}
