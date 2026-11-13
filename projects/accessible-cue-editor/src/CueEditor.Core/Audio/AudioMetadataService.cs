using System;
using System.IO;
using System.Reflection;

namespace CueEditor.Core.Audio;

public sealed class AudioMetadataService
{
    private readonly TagLibAudioMetadataReader tagLibReader;
    private readonly FFProbeAudioMetadataReader? ffprobeReader;

    public AudioMetadataService(
        TagLibAudioMetadataReader tagLibReader,
        FFProbeAudioMetadataReader? ffprobeReader)
    {
        this.tagLibReader = tagLibReader ?? throw new ArgumentNullException(nameof(tagLibReader));
        this.ffprobeReader = ffprobeReader;
    }

    public AudioInfo Read(string audioFilePath)
    {
        try
        {
            return tagLibReader.Read(audioFilePath);
        }
        catch (AudioMetadataException tagLibException)
        {
            if (!IsFFProbeConfigured(ffprobeReader))
            {
                throw new AudioMetadataException(
                    GetFailureFilePath(audioFilePath, tagLibException),
                    CreateFallbackUnavailableMessage(tagLibException.Message),
                    tagLibException);
            }

            try
            {
                return ffprobeReader!.Read(audioFilePath);
            }
            catch (Exception ffprobeException)
            {
                throw new AudioMetadataException(
                    GetFailureFilePath(audioFilePath, tagLibException),
                    CreateCombinedFailureMessage(tagLibException.Message, ffprobeException.Message),
                    ffprobeException);
            }
        }
    }

    private static bool IsFFProbeConfigured(FFProbeAudioMetadataReader? reader)
    {
        if (reader is null)
        {
            return false;
        }

        var pathField = typeof(FFProbeAudioMetadataReader).GetField(
            "ffprobePath",
            BindingFlags.Instance | BindingFlags.NonPublic);

        return pathField?.GetValue(reader) is string ffprobePath &&
            !string.IsNullOrWhiteSpace(ffprobePath);
    }

    private static string GetFailureFilePath(string audioFilePath, Exception exception)
    {
        if (exception is AudioMetadataException metadataException)
        {
            return metadataException.FilePath;
        }

        return Path.GetFullPath(audioFilePath);
    }

    private static string CreateFallbackUnavailableMessage(string tagLibReason)
    {
        return "TagLib# 无法读取音频元数据：" + tagLibReason +
            "可选的 ffprobe 回退未配置；可在“文件 > 音频设置”中配置 ffprobe 后重试。";
    }

    private static string CreateCombinedFailureMessage(string tagLibReason, string ffprobeReason)
    {
        return "TagLib# 无法读取音频元数据：" + tagLibReason +
            "ffprobe 回退也失败：" + ffprobeReason +
            "请检查音频文件是否完整、受支持，或在“文件 > 音频设置”中检查 ffprobe 配置。";
    }
}