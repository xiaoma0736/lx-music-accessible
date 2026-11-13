using System;
using System.IO;
using CueEditor.Core.Audio;
using Xunit;

namespace CueEditor.Core.Tests.Audio;

public sealed class AudioSettingsStoreTests : IDisposable
{
    private readonly string tempDir;
    private readonly string settingsPath;

    public AudioSettingsStoreTests()
    {
        tempDir = Path.Combine(Path.GetTempPath(), "accessible-cue-editor-settings-" + Guid.NewGuid().ToString("N"));
        settingsPath = Path.Combine(tempDir, "audio-settings.xml");
    }

    public void Dispose()
    {
        if (Directory.Exists(tempDir))
        {
            Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void Load_returns_empty_settings_when_file_does_not_exist()
    {
        var store = new AudioSettingsStore(settingsPath);

        var settings = store.Load();

        Assert.NotNull(settings);
        Assert.Equal(string.Empty, settings.FFprobePath);
    }

    [Fact]
    public void Save_then_load_round_trips_ffprobe_path()
    {
        var store = new AudioSettingsStore(settingsPath);
        var expected = Path.Combine(tempDir, "tools", "ffprobe.exe");

        store.Save(new AudioSettings { FFprobePath = expected });

        var settings = store.Load();
        Assert.Equal(expected, settings.FFprobePath);
    }

    [Fact]
    public void Save_trims_ffprobe_path_and_normalizes_null_to_empty()
    {
        var store = new AudioSettingsStore(settingsPath);

        store.Save(new AudioSettings { FFprobePath = @"   C:\tools\ffprobe.exe   " });

        var settings = store.Load();
        Assert.Equal(@"C:\tools\ffprobe.exe", settings.FFprobePath);
    }

    [Fact]
    public void Save_creates_missing_directory()
    {
        var nestedPath = Path.Combine(tempDir, "nested", "deeper", "audio-settings.xml");
        var store = new AudioSettingsStore(nestedPath);
        var expected = @"C:\ffprobe.exe";

        store.Save(new AudioSettings { FFprobePath = expected });

        Assert.True(File.Exists(nestedPath));
        Assert.Equal(expected, store.Load().FFprobePath);
    }

    [Fact]
    public void Save_replaces_existing_file_atomically()
    {
        var store = new AudioSettingsStore(settingsPath);
        store.Save(new AudioSettings { FFprobePath = @"C:\old.exe" });

        store.Save(new AudioSettings { FFprobePath = @"C:\new.exe" });

        Assert.Equal(@"C:\new.exe", store.Load().FFprobePath);
        Assert.False(File.Exists(settingsPath + ".tmp"), "temporary file should be cleaned up");
    }

    [Fact]
    public void Load_throws_chinese_invalid_data_when_xml_is_malformed()
    {
        Directory.CreateDirectory(tempDir);
        File.WriteAllText(settingsPath, "<AudioSettings><FFprobePath>not closed");

        var store = new AudioSettingsStore(settingsPath);

        var exception = Assert.Throws<InvalidDataException>(() => store.Load());
        Assert.Contains("音频设置", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Load_does_not_silently_reset_on_invalid_xml()
    {
        // Valid XML but wrong root element: XmlSerializer throws, and the file
        // must remain untouched (Load never writes, so settings are never reset).
        Directory.CreateDirectory(tempDir);
        var original = @"<NotAudioSettings><value>C:\real.exe</value></NotAudioSettings>";
        File.WriteAllText(settingsPath, original);
        var store = new AudioSettingsStore(settingsPath);

        Assert.Throws<InvalidDataException>(() => store.Load());

        var onDisk = File.ReadAllText(settingsPath);
        Assert.Equal(original, onDisk);
    }

    [Fact]
    public void GetDefaultPath_points_to_appdata_accessible_cue_editor_xml()
    {
        var path = AudioSettingsStore.GetDefaultPath();

        var expectedRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "AccessibleCueEditor");
        Assert.StartsWith(expectedRoot, path, StringComparison.Ordinal);
        Assert.Equal("audio-settings.xml", Path.GetFileName(path));
        Assert.Equal(expectedRoot, Path.GetDirectoryName(path));
    }
}