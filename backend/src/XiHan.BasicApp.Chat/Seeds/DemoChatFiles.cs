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
    /// <returns>PNG 附件</returns>
    public static DemoChatAsset DesignDraft() => Png("首页改版设计稿-v3.png", 360, 240, 0xF5F7FA, canvas =>
    {
        // 顶栏与标志，左侧是侧边栏与六个菜单项，第二项为选中
        canvas.Fill(0, 0, 360, 28, 0x1F6FEB);
        canvas.Fill(12, 9, 60, 10, 0xFFFFFF);
        canvas.Fill(0, 28, 64, 212, 0xE6EAF0);
        for (var i = 0; i < 6; i++)
        {
            canvas.Fill(10, 42 + (i * 22), 44, 10, i == 1 ? 0x1F6FEB : 0xB8C2CF);
        }

        // 三张指标卡：顶上一条强调色，下面是标题与数值
        int[] accents = [0x22C55E, 0xF59E0B, 0xEF4444];
        for (var i = 0; i < 3; i++)
        {
            var x = 78 + (i * 94);
            canvas.Fill(x, 40, 84, 56, 0xFFFFFF);
            canvas.Fill(x, 40, 84, 5, accents[i]);
            canvas.Fill(x + 10, 56, 40, 8, 0x94A3B8);
            canvas.Fill(x + 10, 72, 56, 14, 0x334155);
        }

        // 图表区：十根高低不一的柱子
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
    /// <returns>PNG 附件</returns>
    public static DemoChatAsset LoadTest() => Png("压测结果-TPS.png", 360, 220, 0xFFFFFF, canvas =>
    {
        // 纵轴、横轴与四条网格线
        canvas.Fill(40, 20, 2, 170, 0x94A3B8);
        canvas.Fill(40, 188, 300, 2, 0x94A3B8);
        for (var i = 1; i <= 4; i++)
        {
            canvas.Fill(42, 188 - (i * 40), 298, 1, 0xE2E8F0);
        }

        // 六次压测的柱子，最后一次最高、标成绿色
        int[] heights = [72, 88, 101, 115, 126, 148];
        for (var i = 0; i < heights.Length; i++)
        {
            canvas.Fill(58 + (i * 46), 188 - heights[i], 28, heights[i], i == heights.Length - 1 ? 0x16A34A : 0x3B82F6);
        }
    });

    /// <summary>
    /// 羽毛球活动合影
    /// </summary>
    /// <returns>PNG 附件</returns>
    public static DemoChatAsset BadmintonPhoto() => Png("羽毛球活动合影.png", 360, 240, 0x0F766E, canvas =>
    {
        // 远处的墙、绿色场地、四条白边线，再加中间的网与横线
        canvas.Fill(0, 0, 360, 60, 0x1E3A5F);
        canvas.Fill(30, 70, 300, 150, 0x15803D);
        canvas.Fill(30, 70, 300, 3, 0xFFFFFF);
        canvas.Fill(30, 217, 300, 3, 0xFFFFFF);
        canvas.Fill(30, 70, 3, 150, 0xFFFFFF);
        canvas.Fill(327, 70, 3, 150, 0xFFFFFF);
        canvas.Fill(178, 62, 4, 166, 0xE5E7EB);
        canvas.Fill(30, 143, 300, 2, 0xFFFFFF);
        // 七个人站一排：头与上衣，红蓝两队相间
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
    /// <returns>PNG 附件</returns>
    public static DemoChatAsset CourtBooking() => Png("球场预订截图.png", 300, 220, 0xFFFFFF, canvas =>
    {
        // 顶栏，下面六行场次：左边时段、右边状态，第三行是订上的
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
    /// <returns>PNG 附件</returns>
    public static DemoChatAsset Dashboard() => Png("监控大盘截图.png", 360, 220, 0x0F172A, canvas =>
    {
        // 上面四张指标卡
        int[] tiles = [0x22C55E, 0x38BDF8, 0xF59E0B, 0xA78BFA];
        for (var i = 0; i < tiles.Length; i++)
        {
            canvas.Fill(14 + (i * 86), 14, 76, 44, 0x1E293B);
            canvas.Fill(24 + (i * 86), 40, 40, 8, tiles[i]);
        }

        // 下面一条曲线：正弦波动叠一点往上走的趋势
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
    /// <param name="fileName">文件名</param>
    /// <param name="seconds">时长（秒）</param>
    /// <returns>WAV 附件：8 kHz、单声道、每个采样 8 位</returns>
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

        // WAV 头：格式块依次是 PCM、单声道、采样率、每秒字节数、每帧字节数与位深，后面跟采样数据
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
    /// <param name="fileName">文件名</param>
    /// <param name="contentType">内容类型</param>
    /// <param name="text">内容，换行统一成 LF</param>
    /// <returns>UTF-8 编码的附件</returns>
    public static DemoChatAsset Text(string fileName, string contentType, string text)
        => new(fileName, contentType, Encoding.UTF8.GetBytes(text.ReplaceLineEndings("\n")));

    /// <summary>
    /// 画一张图，编码成 PNG 附件
    /// </summary>
    /// <param name="fileName">文件名</param>
    /// <param name="width">宽（像素）</param>
    /// <param name="height">高（像素）</param>
    /// <param name="background">背景色（0xRRGGBB）</param>
    /// <param name="draw">在画布上画内容</param>
    /// <returns>PNG 附件</returns>
    private static DemoChatAsset Png(string fileName, int width, int height, int background, Action<Canvas> draw)
    {
        var canvas = new Canvas(width, height, background);
        draw(canvas);
        return new DemoChatAsset(fileName, "image/png", canvas.Encode());
    }

    /// <summary>
    /// 算出 CRC-32 的查找表
    /// </summary>
    /// <remarks>
    /// PNG 的每个数据块末尾都带 CRC 校验，逐字节查表比逐位算快
    /// </remarks>
    /// <returns>256 项，下标是一个字节的取值</returns>
    private static uint[] CrcTable()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            var c = n;
            // 每个字节逐位移八次，移出的是 1 就异或一次多项式
            for (var k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
            }

            table[n] = c;
        }

        return table;
    }

    /// <summary>
    /// 一个数据块的 CRC-32
    /// </summary>
    /// <param name="type">块类型（四个字母）</param>
    /// <param name="data">块数据</param>
    /// <returns>校验值，块类型与数据都算在内</returns>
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

        /// <summary>
        /// 建一块填满背景色的画布
        /// </summary>
        /// <param name="width">宽（像素）</param>
        /// <param name="height">高（像素）</param>
        /// <param name="background">背景色（0xRRGGBB）</param>
        public Canvas(int width, int height, int background)
        {
            _width = width;
            _height = height;
            _pixels = new byte[width * height * 3];
            Fill(0, 0, width, height, background);
        }

        /// <summary>
        /// 填一个矩形，超出画布的部分裁掉
        /// </summary>
        /// <param name="x">左边</param>
        /// <param name="y">上边</param>
        /// <param name="width">宽</param>
        /// <param name="height">高</param>
        /// <param name="rgb">颜色（0xRRGGBB）</param>
        public void Fill(int x, int y, int width, int height, int rgb)
        {
            for (var row = Math.Max(0, y); row < Math.Min(_height, y + height); row++)
            {
                for (var column = Math.Max(0, x); column < Math.Min(_width, x + width); column++)
                {
                    // 每个像素占三个字节，依次是红、绿、蓝
                    var offset = ((row * _width) + column) * 3;
                    _pixels[offset] = (byte)(rgb >> 16);
                    _pixels[offset + 1] = (byte)(rgb >> 8);
                    _pixels[offset + 2] = (byte)rgb;
                }
            }
        }

        /// <summary>
        /// 编码成 PNG
        /// </summary>
        /// <returns>文件内容</returns>
        public byte[] Encode()
        {
            // 每行像素前面多一个字节写过滤方式，留 0 即不过滤
            var raw = new byte[_height * ((_width * 3) + 1)];
            for (var row = 0; row < _height; row++)
            {
                Array.Copy(_pixels, row * _width * 3, raw, (row * ((_width * 3) + 1)) + 1, _width * 3);
            }

            // 像素按 zlib 压缩
            using var compressed = new MemoryStream();
            using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
            {
                zlib.Write(raw);
            }

            // 头块：宽、高、每个通道 8 位、颜色类型 2（RGB）
            var header = new byte[13];
            BinaryPrimitives.WriteInt32BigEndian(header, _width);
            BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), _height);
            header[8] = 8;
            header[9] = 2;

            // 固定的文件签名之后，依次写头块、像素块与结束块
            using var png = new MemoryStream();
            png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
            Chunk(png, "IHDR"u8, header);
            Chunk(png, "IDAT"u8, compressed.ToArray());
            Chunk(png, "IEND"u8, []);
            return png.ToArray();
        }

        /// <summary>
        /// 写一个 PNG 数据块
        /// </summary>
        /// <remarks>
        /// 依次是数据长度、块类型、数据与 CRC，整数都是大端
        /// </remarks>
        /// <param name="stream">写到哪里</param>
        /// <param name="type">块类型（四个字母）</param>
        /// <param name="data">块数据</param>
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
