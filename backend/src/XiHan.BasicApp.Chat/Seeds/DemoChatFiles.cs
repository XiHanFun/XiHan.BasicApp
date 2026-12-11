// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace XiHan.BasicApp.Chat.Seeds;

/// <summary>
/// 演示聊天的附件内容
/// </summary>
/// <remarks>
/// 当场生成的小文件：几张示意图（PNG）、两段语音（WAV）与几份文本，经 Files 的附件契约真实上传
/// </remarks>
internal static class DemoChatFiles
{
    private const int VoiceSampleRate = 8000;

    private static readonly uint[] _crcTable = CrcTable();

    /// <summary>
    /// 首页改版设计稿
    /// </summary>
    public static DemoChatAsset DesignDraft() => Png("首页改版设计稿-v3.png", 360, 240, 0xF5F7FA, canvas =>
    {
        canvas.Fill(0, 0, 360, 28, 0x1F6FEB);
        canvas.Fill(12, 9, 60, 10, 0xFFFFFF);
        canvas.Fill(0, 28, 64, 212, 0xE6EAF0);
        for (var i = 0; i < 6; i++)
        {
            canvas.Fill(10, 42 + (i * 22), 44, 10, i == 1 ? 0x1F6FEB : 0xB8C2CF);
        }

        int[] accents = [0x22C55E, 0xF59E0B, 0xEF4444];
        for (var i = 0; i < 3; i++)
        {
            var x = 78 + (i * 94);
            canvas.Fill(x, 40, 84, 56, 0xFFFFFF);
            canvas.Fill(x, 40, 84, 5, accents[i]);
            canvas.Fill(x + 10, 56, 40, 8, 0x94A3B8);
            canvas.Fill(x + 10, 72, 56, 14, 0x334155);
        }

        canvas.Fill(78, 108, 272, 120, 0xFFFFFF);
        for (var i = 0; i < 10; i++)
        {
            var height = 20 + ((i * 37) % 70);
            canvas.Fill(94 + (i * 25), 214 - height, 14, height, 0x60A5FA);
        }
    });

    /// <summary>
    /// 压测结果柱状图
    /// </summary>
    public static DemoChatAsset LoadTest() => Png("压测结果-TPS.png", 360, 220, 0xFFFFFF, canvas =>
    {
        canvas.Fill(40, 20, 2, 170, 0x94A3B8);
        canvas.Fill(40, 188, 300, 2, 0x94A3B8);
        for (var i = 1; i <= 4; i++)
        {
            canvas.Fill(42, 188 - (i * 40), 298, 1, 0xE2E8F0);
        }

        int[] heights = [72, 88, 101, 115, 126, 148];
        for (var i = 0; i < heights.Length; i++)
        {
            canvas.Fill(58 + (i * 46), 188 - heights[i], 28, heights[i], i == heights.Length - 1 ? 0x16A34A : 0x3B82F6);
        }
    });

    /// <summary>
    /// 羽毛球活动合影
    /// </summary>
    public static DemoChatAsset BadmintonPhoto() => Png("羽毛球活动合影.png", 360, 240, 0x0F766E, canvas =>
    {
        canvas.Fill(0, 0, 360, 60, 0x1E3A5F);
        canvas.Fill(30, 70, 300, 150, 0x15803D);
        canvas.Fill(30, 70, 300, 3, 0xFFFFFF);
        canvas.Fill(30, 217, 300, 3, 0xFFFFFF);
        canvas.Fill(30, 70, 3, 150, 0xFFFFFF);
        canvas.Fill(327, 70, 3, 150, 0xFFFFFF);
        canvas.Fill(178, 62, 4, 166, 0xE5E7EB);
        canvas.Fill(30, 143, 300, 2, 0xFFFFFF);
        for (var i = 0; i < 7; i++)
        {
            var x = 62 + (i * 38);
            canvas.Fill(x, 96, 18, 18, 0xFCD34D);
            canvas.Fill(x - 4, 114, 26, 34, i % 2 == 0 ? 0xDC2626 : 0x2563EB);
        }
    });

    /// <summary>
    /// 球场预订截图
    /// </summary>
    public static DemoChatAsset CourtBooking() => Png("球场预订截图.png", 300, 220, 0xFFFFFF, canvas =>
    {
        canvas.Fill(0, 0, 300, 32, 0x0EA5E9);
        for (var i = 0; i < 6; i++)
        {
            var y = 44 + (i * 28);
            canvas.Fill(14, y, 90, 12, 0xCBD5E1);
            canvas.Fill(200, y - 2, 84, 16, i == 2 ? 0x16A34A : 0xE2E8F0);
            canvas.Fill(14, y + 20, 272, 1, 0xF1F5F9);
        }
    });

    /// <summary>
    /// 监控大盘截图
    /// </summary>
    public static DemoChatAsset Dashboard() => Png("监控大盘截图.png", 360, 220, 0x0F172A, canvas =>
    {
        int[] tiles = [0x22C55E, 0x38BDF8, 0xF59E0B, 0xA78BFA];
        for (var i = 0; i < tiles.Length; i++)
        {
            canvas.Fill(14 + (i * 86), 14, 76, 44, 0x1E293B);
            canvas.Fill(24 + (i * 86), 40, 40, 8, tiles[i]);
        }

        canvas.Fill(14, 70, 332, 136, 0x1E293B);
        for (var x = 0; x < 316; x += 2)
        {
            var y = 150 - (int)(Math.Sin(x / 22.0) * 26) - (x / 12);
            canvas.Fill(22 + x, y, 2, 3, 0x38BDF8);
        }
    });

    /// <summary>
    /// 一段语音
    /// </summary>
    public static DemoChatAsset Voice(string fileName, int seconds)
    {
        var samples = VoiceSampleRate * seconds;
        var data = new byte[samples];
        for (var i = 0; i < samples; i++)
        {
            var t = (double)i / VoiceSampleRate;
            // 一秒三个音节：起落的包络叠一个缓慢变调的基音，听起来像在说话
            var syllable = Math.Max(0, Math.Sin(Math.PI * ((t * 3) % 1)));
            var pitch = 160 + (40 * Math.Sin(t * 1.7));
            data[i] = (byte)(128 + (54 * syllable * Math.Sin(2 * Math.PI * pitch * t)));
        }

        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true))
        {
            writer.Write("RIFF"u8);
            writer.Write(36 + samples);
            writer.Write("WAVE"u8);
            writer.Write("fmt "u8);
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)1);
            writer.Write(VoiceSampleRate);
            writer.Write(VoiceSampleRate);
            writer.Write((short)1);
            writer.Write((short)8);
            writer.Write("data"u8);
            writer.Write(samples);
            writer.Write(data);
        }

        return new DemoChatAsset(fileName, "audio/wav", stream.ToArray(), seconds);
    }

    /// <summary>
    /// 一份文本文件
    /// </summary>
    public static DemoChatAsset Text(string fileName, string contentType, string text)
        => new(fileName, contentType, Encoding.UTF8.GetBytes(text.ReplaceLineEndings("\n")));

    private static DemoChatAsset Png(string fileName, int width, int height, int background, Action<Canvas> draw)
    {
        var canvas = new Canvas(width, height, background);
        draw(canvas);
        return new DemoChatAsset(fileName, "image/png", canvas.Encode());
    }

    private static uint[] CrcTable()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            var c = n;
            for (var k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
            }

            table[n] = c;
        }

        return table;
    }

    private static uint Crc(ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        var c = 0xFFFFFFFF;
        foreach (var b in type)
        {
            c = _crcTable[(c ^ b) & 0xFF] ^ (c >> 8);
        }

        foreach (var b in data)
        {
            c = _crcTable[(c ^ b) & 0xFF] ^ (c >> 8);
        }

        return c ^ 0xFFFFFFFF;
    }

    /// <summary>
    /// 只会填矩形的 RGB 画布
    /// </summary>
    private sealed class Canvas
    {
        private readonly int _width;
        private readonly int _height;
        private readonly byte[] _pixels;

        public Canvas(int width, int height, int background)
        {
            _width = width;
            _height = height;
            _pixels = new byte[width * height * 3];
            Fill(0, 0, width, height, background);
        }

        public void Fill(int x, int y, int width, int height, int rgb)
        {
            for (var row = Math.Max(0, y); row < Math.Min(_height, y + height); row++)
            {
                for (var column = Math.Max(0, x); column < Math.Min(_width, x + width); column++)
                {
                    var offset = ((row * _width) + column) * 3;
                    _pixels[offset] = (byte)(rgb >> 16);
                    _pixels[offset + 1] = (byte)(rgb >> 8);
                    _pixels[offset + 2] = (byte)rgb;
                }
            }
        }

        public byte[] Encode()
        {
            var raw = new byte[_height * ((_width * 3) + 1)];
            for (var row = 0; row < _height; row++)
            {
                Array.Copy(_pixels, row * _width * 3, raw, (row * ((_width * 3) + 1)) + 1, _width * 3);
            }

            using var compressed = new MemoryStream();
            using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
            {
                zlib.Write(raw);
            }

            var header = new byte[13];
            BinaryPrimitives.WriteInt32BigEndian(header, _width);
            BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), _height);
            header[8] = 8;
            header[9] = 2;

            using var png = new MemoryStream();
            png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
            Chunk(png, "IHDR"u8, header);
            Chunk(png, "IDAT"u8, compressed.ToArray());
            Chunk(png, "IEND"u8, []);
            return png.ToArray();
        }

        private static void Chunk(Stream stream, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
        {
            Span<byte> number = stackalloc byte[4];
            BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
            stream.Write(number);
            stream.Write(type);
            stream.Write(data);
            BinaryPrimitives.WriteUInt32BigEndian(number, Crc(type, data));
            stream.Write(number);
        }
    }
}
