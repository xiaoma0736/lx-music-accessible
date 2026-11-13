using System;

namespace CueEditor.Core.Audio;

/// <summary>
/// Holds user-configured audio tooling preferences. Values are persisted by
/// <see cref="AudioSettingsStore"/> as XML so the optional ffprobe fallback
/// survives across sessions.
/// </summary>
public sealed class AudioSettings
{
    /// <summary>
    /// Absolute or relative path to the ffprobe executable. Empty when not
    /// configured. Leading and trailing whitespace is trimmed on save.
    /// </summary>
    public string FFprobePath { get; set; } = string.Empty;
}