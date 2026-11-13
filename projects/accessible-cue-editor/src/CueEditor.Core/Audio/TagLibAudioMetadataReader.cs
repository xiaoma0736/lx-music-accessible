using System;
using System.IO;
using TagLib;

namespace CueEditor.Core.Audio;

public sealed class TagLibAudioMetadataReader
{
    public AudioInfo Read(string audioFilePath)
    {
        if (string.IsNullOrWhiteSpace(audioFilePath))
        {
            throw new ArgumentException("音频文件路径不能为空。", nameof(audioFilePath));
        }

        var filePath = Path.GetFullPath(audioFilePath);
        try
        {
            using var audioFile = TagLib.File.Create(filePath);
            var properties = audioFile.Properties;
            if (properties is null)
            {
                throw new AudioMetadataException(
                    filePath,
                    CreateFailureMessage(filePath),
                    null);
            }

            var tag = audioFile.Tag;
            var performer = tag?.FirstPerformer;
            if (string.IsNullOrWhiteSpace(performer))
            {
                performer = tag?.FirstAlbumArtist;
            }

            return new AudioInfo(
                filePath,
                properties.Duration,
                NormalizeText(tag?.Title),
                NormalizeText(tag?.Album),
                NormalizeText(performer),
                AudioInfo.GetCueFileType(filePath),
                AudioInfo.TagLibSource);
        }
        catch (AudioMetadataException)
        {
            throw;
        }
        catch (Exception exception)
        {
            throw new AudioMetadataException(
                filePath,
                CreateFailureMessage(filePath),
                exception);
        }
    }

    private static string CreateFailureMessage(string filePath)
    {
        return $"无法读取音频元数据。请确认文件存在、格式受支持且未损坏：{filePath}";
    }

    private static string NormalizeText(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? string.Empty : value ?? string.Empty;
    }
}
