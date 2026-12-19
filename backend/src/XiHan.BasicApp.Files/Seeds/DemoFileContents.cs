// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using XiHan.BasicApp.Files.Domain.Entities;
using XiHan.BasicApp.Files.Infrastructure;

namespace XiHan.BasicApp.Files.Seeds;

/// <summary>
/// 演示文件的内容：在代码里现生成的小文件
/// </summary>
/// <remarks>
/// 不引外部资源：PNG 是纯色块拼的示意图，PDF 是单页 ASCII 文本，WAV 是一段提示音，表格走导出用的同一套写法
/// 内容都只有几百字节到几 KB，能在文件库里直接预览或下载
/// </remarks>
internal static class DemoFileContents
{
    private static readonly uint[] _crcTable = BuildCrcTable();

    /// <summary>
    /// UTF-8 文本（Markdown、TXT、JSON 等）
    /// </summary>
    /// <param name="text">文本</param>
    /// <returns>内容</returns>
    public static byte[] Text(string text) => Encoding.UTF8.GetBytes(text);

    /// <summary>
    /// 表格文件：CSV 或 XLSX
    /// </summary>
    /// <param name="format">格式</param>
    /// <param name="rows">各行（首行是表头）</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>内容</returns>
    public static async Task<byte[]> TableAsync(ExportFormat format, IReadOnlyList<IReadOnlyList<string>> rows, CancellationToken cancellationToken)
    {
        using var output = new MemoryStream();
        var sink = ExportSinks.Create(format, output);
        await using (sink.ConfigureAwait(false))
        {
            foreach (var row in rows)
            {
                await sink.WriteRowAsync(row, cancellationToken).ConfigureAwait(false);
            }

            await sink.CompleteAsync(cancellationToken).ConfigureAwait(false);
        }

        // 写入端收尾并释放之后，文件结构才写全
        return output.ToArray();
    }

    /// <summary>
    /// ZIP 压缩包
    /// </summary>
    /// <param name="entries">条目名与文本内容</param>
    /// <returns>内容</returns>
    public static byte[] Zip(params (string Name, string Content)[] entries)
    {
        using var output = new MemoryStream();
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in entries)
            {
                // 固定修改时间，同一份演示内容每次生成的字节相同
                var entry = archive.CreateEntry(name, CompressionLevel.Optimal);
                entry.LastWriteTime = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
                using var stream = entry.Open();
                stream.Write(Encoding.UTF8.GetBytes(content));
            }
        }

        return output.ToArray();
    }

    /// <summary>
    /// 单页 PDF：标题与几行正文
    /// </summary>
    /// <remarks>
    /// 用内置的 Helvetica，只能写 ASCII；括号与反斜杠按 PDF 字符串转义
    /// </remarks>
    /// <param name="title">标题</param>
    /// <param name="lines">正文各行</param>
    /// <returns>内容</returns>
    public static byte[] Pdf(string title, params string[] lines)
    {
        // 页面的绘图指令：20 号字的标题、一条蓝色横线、11 号字的正文逐行往下排
        var stream = new StringBuilder();
        stream.Append("BT /F1 20 Tf 72 770 Td (").Append(Escape(title)).Append(") Tj ET\n");
        stream.Append("0.2 0.4 0.8 RG 2 w 72 755 m 523 755 l S\n");
        stream.Append("BT /F1 11 Tf 16 TL 72 730 Td\n");
        foreach (var line in lines)
        {
            stream.Append('(').Append(Escape(line)).Append(") Tj T*\n");
        }

        stream.Append("ET\n");
        var content = stream.ToString();
        // 一份最小的 PDF 要五个对象：目录、页树、页面、绘图指令、字体，编号从 1 起
        var objects = new[]
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>",
            $"<< /Length {Encoding.ASCII.GetByteCount(content)} >>\nstream\n{content}endstream",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
        };
        var pdf = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        // 逐个写出对象，记下各自的起始字节位置
        for (var i = 0; i < objects.Length; i++)
        {
            offsets.Add(Encoding.ASCII.GetByteCount(pdf.ToString()));
            pdf.Append(CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }

        // 交叉引用表：阅读器按这里的字节位置找对象，每行的宽度是固定的；0 号是规定的空闲项
        var xref = Encoding.ASCII.GetByteCount(pdf.ToString());
        pdf.Append(CultureInfo.InvariantCulture, $"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets)
        {
            pdf.Append(CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n");
        }

        // 文件尾指出根对象与交叉引用表的位置
        pdf.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(pdf.ToString());
    }

    /// <summary>
    /// PNG 示意图：底色上叠几个色块
    /// </summary>
    /// <param name="width">宽</param>
    /// <param name="height">高</param>
    /// <param name="background">底色（RGB）</param>
    /// <param name="blocks">色块：左上角、宽高与颜色</param>
    /// <returns>内容</returns>
    public static byte[] Png(int width, int height, int background, params (int X, int Y, int W, int H, int Rgb)[] blocks)
    {
        // 每个像素三个字节（RGB），每行开头还有一个过滤方式字节，留 0 即不过滤
        var stride = (width * 3) + 1;
        var raw = new byte[stride * height];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var color = background;
                // 色块重叠时后面的盖住前面的
                foreach (var block in blocks)
                {
                    if (x >= block.X && x < block.X + block.W && y >= block.Y && y < block.Y + block.H)
                    {
                        color = block.Rgb;
                    }
                }

                var at = (y * stride) + 1 + (x * 3);
                raw[at] = (byte)(color >> 16);
                raw[at + 1] = (byte)(color >> 8);
                raw[at + 2] = (byte)color;
            }
        }

        using var compressed = new MemoryStream();
        // 像素数据按 PNG 的规定用 zlib 压缩
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(raw);
        }

        // 文件头块：宽、高、每通道 8 位、颜色类型 2（真彩色），其余三项用缺省的 0
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = 8;
        header[9] = 2;
        using var png = new MemoryStream();
        // 固定的 8 字节签名，后面依次是文件头、像素数据与结束三个块
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        Chunk(png, "IHDR", header);
        Chunk(png, "IDAT", compressed.ToArray());
        Chunk(png, "IEND", []);
        return png.ToArray();
    }

    /// <summary>
    /// WAV 提示音：8 kHz、8 位单声道的正弦波
    /// </summary>
    /// <param name="frequency">频率（Hz）</param>
    /// <param name="milliseconds">时长（毫秒）</param>
    /// <returns>内容</returns>
    public static byte[] Wav(int frequency, int milliseconds)
    {
        const int rate = 8000;
        var samples = rate * milliseconds / 1000;
        var wav = new byte[44 + samples];
        Encoding.ASCII.GetBytes("RIFF").CopyTo(wav, 0);
        BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(4), 36 + samples);
        Encoding.ASCII.GetBytes("WAVEfmt ").CopyTo(wav, 8);
        BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(16), 16);
        BinaryPrimitives.WriteInt16LittleEndian(wav.AsSpan(20), 1);
        BinaryPrimitives.WriteInt16LittleEndian(wav.AsSpan(22), 1);
        BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(24), rate);
        BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(28), rate);
        BinaryPrimitives.WriteInt16LittleEndian(wav.AsSpan(32), 1);
        BinaryPrimitives.WriteInt16LittleEndian(wav.AsSpan(34), 8);
        Encoding.ASCII.GetBytes("data").CopyTo(wav, 36);
        BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(40), samples);
        for (var i = 0; i < samples; i++)
        {
            // 首尾各 10% 渐入渐出，听起来不会爆音
            var envelope = Math.Min(1.0, Math.Min(i, samples - i) / (samples * 0.1));
            wav[44 + i] = (byte)(128 + (100 * envelope * Math.Sin(2 * Math.PI * frequency * i / rate)));
        }

        return wav;
    }

    /// <summary>
    /// 不透明的二进制内容（按种子确定，每次相同）
    /// </summary>
    /// <param name="length">长度</param>
    /// <param name="seed">种子</param>
    /// <returns>内容</returns>
    public static byte[] Binary(int length, uint seed)
    {
        // 线性同余：只要确定、不要随机
        var bytes = new byte[length];
        var state = seed;
        for (var i = 0; i < length; i++)
        {
            state = unchecked((state * 1664525u) + 1013904223u);
            bytes[i] = (byte)(state >> 24);
        }

        return bytes;
    }

    /// <summary>
    /// 转义 PDF 字符串里的反斜杠与括号
    /// </summary>
    /// <param name="text">文本，只能是 ASCII</param>
    /// <returns>转义后的文本</returns>
    private static string Escape(string text) => text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("(", "\\(", StringComparison.Ordinal).Replace(")", "\\)", StringComparison.Ordinal);

    /// <summary>
    /// 写一个 PNG 数据块
    /// </summary>
    /// <remarks>
    /// 数据块依次是长度、类型、数据与校验和，整数都是大端
    /// </remarks>
    /// <param name="png">输出流</param>
    /// <param name="type">块类型，四个 ASCII 字母</param>
    /// <param name="data">块数据</param>
    private static void Chunk(Stream png, string type, byte[] data)
    {
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        png.Write(number);
        // 校验和连类型一起算、不含长度，所以先把类型与数据拼在一起
        var typed = new byte[4 + data.Length];
        Encoding.ASCII.GetBytes(type).CopyTo(typed, 0);
        data.CopyTo(typed, 4);
        png.Write(typed);
        BinaryPrimitives.WriteUInt32BigEndian(number, Crc(typed));
        png.Write(number);
    }

    /// <summary>
    /// PNG 用的 CRC-32 校验和
    /// </summary>
    /// <param name="data">要校验的数据</param>
    /// <returns>校验和</returns>
    private static uint Crc(byte[] data)
    {
        var crc = 0xFFFFFFFFu;
        // 查表法：每个字节查一次，不必逐位算
        foreach (var b in data)
        {
            crc = _crcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
        }

        return crc ^ 0xFFFFFFFFu;
    }

    /// <summary>
    /// 预先算好每个字节值对应的 CRC 余数
    /// </summary>
    /// <returns>256 项的查找表</returns>
    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (var n = 0u; n < 256; n++)
        {
            var c = n;
            // 逐位算 8 次，多项式是反转写法的 0xEDB88320
            for (var k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            }

            table[n] = c;
        }

        return table;
    }
}
