using System;
using System.IO;
using System.Xml;
using System.Xml.Serialization;

namespace CueEditor.Core.Audio;

/// <summary>
/// Loads and saves <see cref="AudioSettings"/> as XML. Storage is atomic
/// (write-to-temp then replace) so a crash mid-save never truncates existing
/// settings, and malformed XML is surfaced instead of silently resetting.
/// </summary>
public sealed class AudioSettingsStore
{
    private readonly string settingsFilePath;
    private static readonly XmlSerializer Serializer = new(typeof(AudioSettings));

    public AudioSettingsStore(string settingsFilePath)
    {
        if (string.IsNullOrWhiteSpace(settingsFilePath))
        {
            throw new ArgumentException("音频设置文件路径不能为空。", nameof(settingsFilePath));
        }

        this.settingsFilePath = settingsFilePath;
    }

    /// <summary>
    /// Default path: <c>%APPDATA%\AccessibleCueEditor\audio-settings.xml</c>.
    /// </summary>
    public static string GetDefaultPath()
    {
        var directory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "AccessibleCueEditor");
        return Path.Combine(directory, "audio-settings.xml");
    }

    public AudioSettings Load()
    {
        if (!File.Exists(settingsFilePath))
        {
            return new AudioSettings();
        }

        try
        {
            using var stream = File.OpenRead(settingsFilePath);
            return (AudioSettings)Serializer.Deserialize(stream);
        }
        catch (InvalidOperationException ex)
        {
            throw new InvalidDataException(
                "音频设置文件“" + settingsFilePath + "”格式无效，无法读取。请删除该文件或修复后重试。",
                ex);
        }
        catch (XmlException ex)
        {
            throw new InvalidDataException(
                "音频设置文件“" + settingsFilePath + "”格式无效，无法读取。请删除该文件或修复后重试。",
                ex);
        }
    }

    public void Save(AudioSettings settings)
    {
        if (settings is null)
        {
            throw new ArgumentNullException(nameof(settings));
        }

        var normalized = new AudioSettings
        {
            FFprobePath = (settings.FFprobePath ?? string.Empty).Trim()
        };

        var directory = Path.GetDirectoryName(settingsFilePath);
        if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var temporaryPath = settingsFilePath + ".tmp";
        using (var stream = File.Create(temporaryPath))
        {
            Serializer.Serialize(stream, normalized);
        }

        if (File.Exists(settingsFilePath))
        {
            File.Replace(temporaryPath, settingsFilePath, destinationBackupFileName: null);
        }
        else
        {
            File.Move(temporaryPath, settingsFilePath);
        }
    }
}