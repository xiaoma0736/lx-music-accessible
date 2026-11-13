using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace CueEditor.Core.Audio;

public sealed class FFProbeAudioMetadataReader
{
    public const string FFProbeSource = "ffprobe";

    private readonly string ffprobePath;
    private readonly IFFProbeProcessRunner runner;

    public FFProbeAudioMetadataReader(string ffprobePath, IFFProbeProcessRunner runner)
    {
        if (string.IsNullOrWhiteSpace(ffprobePath))
        {
            throw new ArgumentException("ffprobe 路径不能为空。", nameof(ffprobePath));
        }

        this.ffprobePath = ffprobePath;
        this.runner = runner ?? throw new ArgumentNullException(nameof(runner));
    }

    public AudioInfo Read(string audioFilePath)
    {
        if (string.IsNullOrWhiteSpace(audioFilePath))
        {
            throw new ArgumentException("音频文件路径不能为空。", nameof(audioFilePath));
        }

        var filePath = Path.GetFullPath(audioFilePath);
        var arguments = "-v error -print_format json -show_format -i \"" + filePath + "\"";
        try
        {
            var output = runner.Run(ffprobePath, arguments);
            if (string.IsNullOrWhiteSpace(output))
            {
                throw new AudioMetadataException(
                    filePath,
                    "ffprobe 没有返回音频信息。请确认音频文件存在且格式受支持。",
                    null);
            }

            var format = ParseFormat(output);
            var duration = ParseDuration(format);
            var tags = GetTags(format);

            return new AudioInfo(
                filePath,
                duration,
                GetTagValue(tags, "title"),
                GetTagValue(tags, "album"),
                GetTagValue(tags, "artist"),
                AudioInfo.GetCueFileType(filePath),
                FFProbeSource);
        }
        catch (InvalidDataException exception) when (exception.Message.Contains("音频时长无效"))
        {
            throw new AudioMetadataException(
                filePath,
                "ffprobe 返回的音频时长无效。请确认文件未损坏，或改用 TagLib# 读取。",
                exception);
        }
        catch (InvalidDataException exception)
        {
            throw new AudioMetadataException(
                filePath,
                "无法解析 ffprobe 返回的数据。请确认 ffprobe 可用且输出未被其他程序干扰。",
                exception);
        }
        catch (TimeoutException exception)
        {
            throw new AudioMetadataException(
                filePath,
                "读取音频元数据超时（10 秒）。请检查音频文件位置和网络路径，或稍后重试。",
                exception);
        }
        catch (AudioMetadataException)
        {
            throw;
        }
        catch (Exception exception)
        {
            throw new AudioMetadataException(
                filePath,
                "无法读取音频元数据。请确认音频文件存在、格式受支持且未损坏。",
                exception);
        }
    }

    private static Dictionary<string, object?> ParseFormat(string output)
    {
        var parser = new JsonParser(output);
        parser.SkipWhitespace();
        var root = parser.ParseValue();
        parser.SkipWhitespace();
        parser.ExpectEnd();

        if (!(root is Dictionary<string, object?> formatObject))
        {
            throw new InvalidDataException("ffprobe 输出缺少 format 对象。");
        }

        if (!formatObject.TryGetValue("format", out var formatValue) ||
            !(formatValue is Dictionary<string, object?> format))
        {
            throw new InvalidDataException("ffprobe 输出缺少 format 对象。");
        }

        return format;
    }

    private static TimeSpan ParseDuration(Dictionary<string, object?> format)
    {
        if (!format.TryGetValue("duration", out var value) ||
            !(value is string durationText) ||
            string.IsNullOrWhiteSpace(durationText))
        {
            return TimeSpan.Zero;
        }

        if (!decimal.TryParse(
                durationText,
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out var durationSeconds))
        {
            throw new InvalidDataException("音频时长无效：" + durationText);
        }

        return TimeSpan.FromSeconds((double)durationSeconds);
    }

    private static Dictionary<string, object?> GetTags(Dictionary<string, object?> format)
    {
        if (!format.TryGetValue("tags", out var tagsValue) ||
            !(tagsValue is Dictionary<string, object?> tags))
        {
            return new Dictionary<string, object?>();
        }

        return tags;
    }

    private static string GetTagValue(Dictionary<string, object?> tags, string key)
    {
        if (!tags.TryGetValue(key, out var value) || value is null)
        {
            return string.Empty;
        }

        return value as string ?? string.Empty;
    }

    private sealed class JsonParser
    {
        private readonly string json;
        private int position;

        public JsonParser(string json)
        {
            this.json = json;
        }

        public void SkipWhitespace()
        {
            while (position < json.Length && char.IsWhiteSpace(json[position]))
            {
                position++;
            }
        }

        public void ExpectEnd()
        {
            if (position != json.Length)
            {
                throw new InvalidDataException("ffprobe JSON 数据包含多余内容。");
            }
        }

        public object? ParseValue()
        {
            SkipWhitespace();
            if (position >= json.Length)
            {
                throw new InvalidDataException("ffprobe JSON 数据意外结束。");
            }

            switch (json[position])
            {
                case '{':
                    return ParseObject();
                case '[':
                    return ParseArray();
                case '"':
                    return ParseString();
                case 't':
                    ExpectLiteral("true");
                    return true;
                case 'f':
                    ExpectLiteral("false");
                    return false;
                case 'n':
                    ExpectLiteral("null");
                    return null;
                default:
                    return ParseNumber();
            }
        }

        private Dictionary<string, object?> ParseObject()
        {
            Expect('{');
            var result = new Dictionary<string, object?>();
            SkipWhitespace();
            if (position < json.Length && json[position] == '}')
            {
                position++;
                return result;
            }

            while (true)
            {
                SkipWhitespace();
                if (position >= json.Length || json[position] != '"')
                {
                    throw new InvalidDataException("ffprobe JSON 对象键必须是字符串。");
                }

                var key = ParseString();
                SkipWhitespace();
                Expect(':');
                result[key] = ParseValue();
                SkipWhitespace();
                if (position >= json.Length)
                {
                    throw new InvalidDataException("ffprobe JSON 对象意外结束。");
                }

                if (json[position] == '}')
                {
                    position++;
                    return result;
                }

                Expect(',');
            }
        }

        private List<object?> ParseArray()
        {
            Expect('[');
            var result = new List<object?>();
            SkipWhitespace();
            if (position < json.Length && json[position] == ']')
            {
                position++;
                return result;
            }

            while (true)
            {
                result.Add(ParseValue());
                SkipWhitespace();
                if (position >= json.Length)
                {
                    throw new InvalidDataException("ffprobe JSON 数组意外结束。");
                }

                if (json[position] == ']')
                {
                    position++;
                    return result;
                }

                Expect(',');
            }
        }

        private string ParseString()
        {
            Expect('"');
            var result = new System.Text.StringBuilder();
            while (position < json.Length)
            {
                var character = json[position++];
                if (character == '"')
                {
                    return result.ToString();
                }

                if (character != '\\')
                {
                    result.Append(character);
                    continue;
                }

                if (position >= json.Length)
                {
                    throw new InvalidDataException("ffprobe JSON 字符串意外结束。");
                }

                var escaped = json[position++];
                switch (escaped)
                {
                    case '"':
                    case '\\':
                    case '/':
                        result.Append(escaped);
                        break;
                    case 'b':
                        result.Append('\b');
                        break;
                    case 'f':
                        result.Append('\f');
                        break;
                    case 'n':
                        result.Append('\n');
                        break;
                    case 'r':
                        result.Append('\r');
                        break;
                    case 't':
                        result.Append('\t');
                        break;
                    case 'u':
                        result.Append((char)Convert.ToInt32(ParseUnicodeEscape(), 16));
                        break;
                    default:
                        throw new InvalidDataException("ffprobe JSON 字符串包含无效转义字符。");
                }
            }

            throw new InvalidDataException("ffprobe JSON 字符串意外结束。");
        }

        private string ParseUnicodeEscape()
        {
            if (position + 4 > json.Length)
            {
                throw new InvalidDataException("ffprobe JSON Unicode 转义不完整。");
            }

            var text = json.Substring(position, 4);
            position += 4;
            foreach (var character in text)
            {
                if (!Uri.IsHexDigit(character))
                {
                    throw new InvalidDataException("ffprobe JSON Unicode 转义无效。");
                }
            }

            return text;
        }

        private double ParseNumber()
        {
            var startIndex = position;
            if (position < json.Length && (json[position] == '-' || json[position] == '+'))
            {
                position++;
            }

            while (position < json.Length &&
                   (char.IsDigit(json[position]) ||
                    json[position] == '.' ||
                    json[position] == 'e' ||
                    json[position] == 'E' ||
                    json[position] == '-' ||
                    json[position] == '+'))
            {
                position++;
            }

            var text = json.Substring(startIndex, position - startIndex);
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
            {
                throw new InvalidDataException("ffprobe JSON 数字无效。");
            }

            return value;
        }

        private void ExpectLiteral(string literal)
        {
            if (position + literal.Length > json.Length ||
                string.CompareOrdinal(json, position, literal, 0, literal.Length) != 0)
            {
                throw new InvalidDataException("ffprobe JSON 字面量无效。");
            }

            position += literal.Length;
        }

        private void Expect(char expected)
        {
            SkipWhitespace();
            if (position >= json.Length || json[position] != expected)
            {
                throw new InvalidDataException("ffprobe JSON 结构无效。");
            }

            position++;
        }
    }
}