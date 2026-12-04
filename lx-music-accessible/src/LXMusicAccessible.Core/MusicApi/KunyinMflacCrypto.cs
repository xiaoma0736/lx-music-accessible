using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace LXMusicAccessible.Core.MusicApi;

// QQ 音乐加密容器（.mgg/.mflac/.qmc*）的 ekey 解密。
// 移植自 Kunyin（MIT）的 MflacCrypto 实现，经 foo_lxmusic 桥接层适配。
// 参考：https://github.com/ikunshare/kunyin 、https://github.com/lumiliya2009/foo_lxmusic
internal sealed class KunyinMflacCrypto
{
    private const int KeySize = 128;
    private const int OffsetBoundary = 0x7FFF;
    private const int FirstSegmentSize = 0x80;
    private const int OtherSegmentSize = 0x1400;
    private const int StreamCacheSize = OtherSegmentSize + 512;
    private const string V2Prefix = "UVFNdXNpYyBFbmNWMixLZXk6";
    private static readonly byte[] SimpleKey = { 105, 86, 70, 56, 43, 32, 21, 11 };
    private static readonly byte[] V2Key1 =
    [
        0x33, 0x38, 0x36, 0x5A, 0x4A, 0x59, 0x21, 0x40,
        0x23, 0x2A, 0x24, 0x25, 0x5E, 0x26, 0x29, 0x28
    ];
    private static readonly byte[] V2Key2 =
    [
        0x2A, 0x2A, 0x23, 0x21, 0x28, 0x23, 0x24, 0x25,
        0x26, 0x5E, 0x61, 0x31, 0x63, 0x5A, 0x2C, 0x54
    ];

    private readonly byte[] _key;
    private readonly byte[]? _mapKey;
    private readonly byte[]? _stream;
    private readonly double _hash;

    public KunyinMflacCrypto(string encodedEkey)
    {
        var key = DecodeEkey(encodedEkey ?? string.Empty);
        if (key.Length == 0) throw new InvalidOperationException("QQ 音乐 ekey 无效");
        if (key.Length <= 300)
        {
            _mapKey = CompressKey(key);
            _key = key;
        }
        else
        {
            _key = key;
            _hash = Hash(key);
            _stream = new byte[StreamCacheSize];
            InitStream(key, _stream);
        }
    }

    public byte[] Decrypt(byte[] input, long offset = 0)
    {
        if (input is null) throw new ArgumentNullException(nameof(input));
        var result = (byte[])input.Clone();
        if (_mapKey is not null)
        {
            for (var i = 0; i < result.Length; i++)
                result[i] = (byte)(result[i] ^ _mapKey[(int)(FixedOffset(offset + i) % KeySize)]);
            return result;
        }
        DecryptRc4(result, offset);
        return result;
    }

    public static string DetectExtension(byte[] data)
    {
        if (data.Length >= 4 && data[0] == 'f' && data[1] == 'L' && data[2] == 'a' && data[3] == 'C')
            return ".flac";
        if (data.Length >= 4 && data[0] == 'O' && data[1] == 'g' && data[2] == 'g' && data[3] == 'S')
            return ".ogg";
        if (data.Length >= 12 && Encoding.ASCII.GetString(data, 0, 4) == "RIFF" &&
            Encoding.ASCII.GetString(data, 8, 4) == "WAVE") return ".wav";
        if (data.Length >= 4 && Encoding.ASCII.GetString(data, 4, 4) == "ftyp") return ".m4a";
        if (data.Length >= 3 && data[0] == 'I' && data[1] == 'D' && data[2] == '3') return ".mp3";
        if (data.Length >= 2 && data[0] == 0xFF && (data[1] & 0xE0) == 0xE0) return ".mp3";
        return ".audio";
    }

    private static byte[] DecodeEkey(string encoded)
    {
        var ascii = Encoding.ASCII.GetBytes(encoded);
        if (ascii.Length > V2Prefix.Length &&
            ascii.Take(V2Prefix.Length).SequenceEqual(Encoding.ASCII.GetBytes(V2Prefix)))
        {
            var raw = Base64Decode(ascii.Skip(V2Prefix.Length).ToArray());
            var first = TeaDecrypt(raw, V2Key1);
            var second = TeaDecrypt(first, V2Key2);
            var length = Array.IndexOf(second, (byte)0);
            if (length < 0) length = second.Length;
            return EkeyV1(second.Take(length).ToArray());
        }
        return EkeyV1(ascii);
    }

    private static byte[] EkeyV1(byte[] encoded)
    {
        var raw = Base64Decode(encoded);
        if (raw.Length < 12) throw new InvalidOperationException("QQ 音乐 ekey 长度无效");
        var teaKey = new byte[16];
        for (var i = 0; i < 8; i++)
        {
            teaKey[i * 2] = SimpleKey[i];
            teaKey[i * 2 + 1] = raw[i];
        }
        var payload = TeaDecrypt(raw.Skip(8).ToArray(), teaKey);
        var result = new byte[8 + payload.Length];
        Buffer.BlockCopy(raw, 0, result, 0, 8);
        Buffer.BlockCopy(payload, 0, result, 8, payload.Length);
        return result;
    }

    private static byte[] Base64Decode(byte[] input)
    {
        var chars = new List<char>(input.Length);
        foreach (var value in input)
        {
            var ch = (char)value;
            if (ch == ' ') ch = '+';
            if ((ch >= 'A' && ch <= 'Z') || (ch >= 'a' && ch <= 'z') ||
                (ch >= '0' && ch <= '9') || ch == '+' || ch == '/')
                chars.Add(ch);
        }
        while ((chars.Count & 3) != 0) chars.Add('=');
        return Convert.FromBase64String(new string(chars.ToArray()));
    }

    private static byte[] TeaDecrypt(byte[] cipher, byte[] key)
    {
        if (cipher.Length < 16 || cipher.Length % 8 != 0)
            throw new InvalidOperationException("QQ 音乐 ekey 加密块无效");
        var result = (byte[])cipher.Clone();
        var k = new uint[4];
        for (var i = 0; i < 4; i++) k[i] = ReadU32(key, i * 4);
        var iv1 = new byte[8];
        var iv2 = new byte[8];
        var nextIv1 = new byte[8];
        for (var offset = 0; offset < result.Length; offset += 8)
        {
            Buffer.BlockCopy(result, offset, nextIv1, 0, 8);
            for (var i = 0; i < 8; i++) result[offset + i] ^= iv2[i];
            var y = ReadU32(result, offset);
            var z = ReadU32(result, offset + 4);
            var sum = unchecked(0x9E3779B9u * 16u);
            unchecked
            {
                for (var round = 0; round < 16; round++)
                {
                    z -= ((y << 4) + k[2]) ^ (y + sum) ^ ((y >> 5) + k[3]);
                    y -= ((z << 4) + k[0]) ^ (z + sum) ^ ((z >> 5) + k[1]);
                    sum -= 0x9E3779B9u;
                }
            }
            WriteU32(result, offset, y);
            WriteU32(result, offset + 4, z);
            Buffer.BlockCopy(result, offset, iv2, 0, 8);
            for (var i = 0; i < 8; i++) result[offset + i] ^= iv1[i];
            Buffer.BlockCopy(nextIv1, 0, iv1, 0, 8);
        }
        var header = 3 + (result[0] & 7);
        const int tail = 7;
        if (header + tail > result.Length) throw new InvalidOperationException("QQ 音乐 ekey 载荷无效");
        return result.Skip(header).Take(result.Length - header - tail).ToArray();
    }

    private static byte[] CompressKey(byte[] source)
    {
        var result = new byte[KeySize];
        for (var i = 0; i < result.Length; i++)
        {
            var index = (i * i + 71214) % source.Length;
            var value = source[index];
            var shift = (index + 4) % 8;
            result[i] = (byte)((value << shift) | (value >> shift));
        }
        return result;
    }

    private static double Hash(byte[] key)
    {
        var hash = 1u;
        foreach (var value in key)
        {
            if (value == 0) continue;
            var next = unchecked(hash * value);
            if (next == 0 || next <= hash) break;
            hash = next;
        }
        return hash;
    }

    private static void InitStream(byte[] key, byte[] output)
    {
        var s = Enumerable.Range(0, key.Length).Select(value => (byte)value).ToArray();
        var j = 0;
        for (var i = 0; i < key.Length; i++)
        {
            j = (j + s[i] + key[i % key.Length]) % key.Length;
            (s[i], s[j]) = (s[j], s[i]);
        }
        int si = 0, sj = 0;
        for (var i = 0; i < output.Length; i++)
        {
            si = (si + 1) % key.Length;
            sj = (sj + s[si]) % key.Length;
            (s[si], s[sj]) = (s[sj], s[si]);
            output[i] = s[(s[si] + s[sj]) % key.Length];
        }
    }

    private void DecryptRc4(byte[] data, long offset)
    {
        var position = 0;
        var keyLength = _key.Length;
        if (offset < FirstSegmentSize)
        {
            var block = Math.Min(data.Length, FirstSegmentSize - (int)offset);
            for (var i = 0; i < block; i++)
            {
                var absolute = offset + i;
                var seed = _key[absolute % keyLength];
                var index = (int)(SegmentKey((ulong)absolute, seed) % (ulong)keyLength);
                data[i] ^= _key[index];
            }
            position = block;
            offset += block;
        }
        var excess = (int)(offset % OtherSegmentSize);
        if (position < data.Length && excess != 0)
        {
            var block = Math.Min(data.Length - position, OtherSegmentSize - excess);
            var id = (int)(offset / OtherSegmentSize);
            var seed = _key[id % keyLength];
            var skip = (int)(SegmentKey((ulong)id, seed) & 0x1FF);
            for (var i = 0; i < block; i++)
                data[position + i] ^= _stream![skip + excess + i];
            position += block;
            offset += block;
        }
        while (position < data.Length)
        {
            var block = Math.Min(data.Length - position, OtherSegmentSize);
            var id = (int)(offset / OtherSegmentSize);
            var seed = _key[id % keyLength];
            var skip = (int)(SegmentKey((ulong)id, seed) & 0x1FF);
            for (var i = 0; i < block; i++) data[position + i] ^= _stream![skip + i];
            position += block;
            offset += block;
        }
    }

    private ulong SegmentKey(ulong id, byte seed) =>
        seed == 0 ? 0 : (ulong)(_hash / ((id + 1) * (ulong)seed) * 100.0);

    private static long FixedOffset(long value) =>
        value > OffsetBoundary ? value % OffsetBoundary : value;

    private static uint ReadU32(byte[] data, int offset) =>
        ((uint)data[offset] << 24) | ((uint)data[offset + 1] << 16) |
        ((uint)data[offset + 2] << 8) | data[offset + 3];

    private static void WriteU32(byte[] data, int offset, uint value)
    {
        data[offset] = (byte)(value >> 24);
        data[offset + 1] = (byte)(value >> 16);
        data[offset + 2] = (byte)(value >> 8);
        data[offset + 3] = (byte)value;
    }
}
