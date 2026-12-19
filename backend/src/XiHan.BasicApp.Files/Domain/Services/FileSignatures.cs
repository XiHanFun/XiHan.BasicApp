// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace XiHan.BasicApp.Files.Domain.Services;

/// <summary>
/// 按文件头核对内容与扩展名是否相符
/// </summary>
/// <remarks>
/// 每个认得的扩展名对应一种签名，内容的开头要合这种签名；纯文本类没有固定文件头，按没有 NUL、控制字符很少、开头不是已知的二进制签名判断，不要求 UTF-8（中文系统导出的 CSV 常是 GBK）
/// 签名表里没有的扩展名（运维自己加进白名单的）只查内容不是可执行文件或脚本
/// 读取方给的文件头是内容的前 <see cref="HeadLength"/> 字节，不够长的给实际读到的
/// </remarks>
public static class FileSignatures
{
    /// <summary>
    /// 核对用的文件头长度
    /// </summary>
    public const int HeadLength = 64 * 1024;

    private static readonly Dictionary<string, Signature> _byExtension = new(StringComparer.Ordinal)
    {
        [".jpg"] = Signature.Jpeg,
        [".jpeg"] = Signature.Jpeg,
        [".png"] = Signature.Png,
        [".gif"] = Signature.Gif,
        [".webp"] = Signature.Webp,
        [".bmp"] = Signature.Bmp,
        [".ico"] = Signature.Ico,
        [".avif"] = Signature.Avif,
        [".pdf"] = Signature.Pdf,
        [".doc"] = Signature.Ole,
        [".xls"] = Signature.Ole,
        [".ppt"] = Signature.Ole,
        [".docx"] = Signature.Zip,
        [".xlsx"] = Signature.Zip,
        [".pptx"] = Signature.Zip,
        [".odt"] = Signature.Zip,
        [".ods"] = Signature.Zip,
        [".odp"] = Signature.Zip,
        [".zip"] = Signature.Zip,
        [".xhplugin"] = Signature.Zip,
        [".rtf"] = Signature.Rtf,
        [".rar"] = Signature.Rar,
        [".7z"] = Signature.SevenZip,
        [".gz"] = Signature.Gzip,
        [".tgz"] = Signature.Gzip,
        [".tar"] = Signature.Tar,
        [".mp3"] = Signature.Mp3,
        [".aac"] = Signature.Aac,
        [".wav"] = Signature.Wav,
        [".avi"] = Signature.Avi,
        [".ogg"] = Signature.Ogg,
        [".flac"] = Signature.Flac,
        [".mp4"] = Signature.IsoMedia,
        [".m4a"] = Signature.IsoMedia,
        [".mov"] = Signature.IsoMedia,
        [".webm"] = Signature.Matroska,
        [".mkv"] = Signature.Matroska,
        [".txt"] = Signature.Text,
        [".md"] = Signature.Text,
        [".csv"] = Signature.Text,
        [".json"] = Signature.Json,
        [".xml"] = Signature.Xml,
    };

    /// <summary>
    /// 签名表认不认得这个扩展名
    /// </summary>
    /// <param name="extension">规范化的扩展名（小写含点）</param>
    /// <returns>认得时为 <see langword="true"/></returns>
    public static bool IsKnown(string extension) => _byExtension.ContainsKey(extension);

    /// <summary>
    /// 内容合不合扩展名
    /// </summary>
    /// <remarks>
    /// 认得的扩展名按它的签名核对；认不得的只要内容不是可执行文件或脚本即算相符
    /// </remarks>
    /// <param name="extension">规范化的扩展名（小写含点）</param>
    /// <param name="head">内容的开头</param>
    /// <returns>相符时为 <see langword="true"/></returns>
    public static bool Matches(string extension, ReadOnlySpan<byte> head)
    {
        ArgumentNullException.ThrowIfNull(extension);
        return _byExtension.TryGetValue(extension, out var signature) ? Matches(signature, head) : !IsExecutable(head);
    }

    /// <summary>
    /// 两个扩展名的内容能不能互认
    /// </summary>
    /// <remarks>
    /// 秒传看不到内容，只能看命中的文件当初按哪种签名核对过：签名相同才算同一种内容；签名表认不得的扩展名只认同一个扩展名
    /// </remarks>
    /// <param name="stored">已有文件的扩展名</param>
    /// <param name="requested">这次给的扩展名</param>
    /// <returns>能互认时为 <see langword="true"/></returns>
    public static bool SameKind(string? stored, string requested)
    {
        ArgumentNullException.ThrowIfNull(requested);
        // 已有文件没有扩展名，说不清它当初按哪种签名核对过
        if (stored is null)
        {
            return false;
        }

        // 两个都认得就比签名，有一个认不得就要扩展名完全相同
        return _byExtension.TryGetValue(stored, out var left) && _byExtension.TryGetValue(requested, out var right)
            ? left == right
            : string.Equals(stored, requested, StringComparison.Ordinal);
    }

    /// <summary>
    /// 在给定的扩展名里认出内容是哪一种
    /// </summary>
    /// <remarks>
    /// 按给定的次序逐个核对，取第一个相符的；只给签名表认得的扩展名
    /// </remarks>
    /// <param name="head">内容的开头</param>
    /// <param name="extensions">候选的扩展名</param>
    /// <returns>认出的扩展名；都不符为 <see langword="null"/></returns>
    public static string? Identify(ReadOnlySpan<byte> head, IEnumerable<string> extensions)
    {
        ArgumentNullException.ThrowIfNull(extensions);
        foreach (var extension in extensions)
        {
            if (_byExtension.TryGetValue(extension, out var signature) && Matches(signature, head))
            {
                return extension;
            }
        }

        return null;
    }

    /// <summary>
    /// 内容的开头合不合一种签名
    /// </summary>
    /// <param name="signature">签名</param>
    /// <param name="head">内容的开头</param>
    /// <returns>相符为 <see langword="true"/></returns>
    private static bool Matches(Signature signature, ReadOnlySpan<byte> head) => signature switch
    {
        // 多数格式的文件头是固定字节，直接比；RIFF、ISO 媒体这类容器要再看里面装的是哪种
        Signature.Jpeg => head.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]),
        Signature.Png => head.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]),
        Signature.Gif => head.StartsWith("GIF87a"u8) || head.StartsWith("GIF89a"u8),
        Signature.Webp => IsRiff(head, "WEBP"u8),
        Signature.Bmp => head.Length >= 14 && head.StartsWith("BM"u8),
        Signature.Ico => head.StartsWith((ReadOnlySpan<byte>)[0x00, 0x00, 0x01, 0x00]),
        Signature.Avif => IsAvif(head),
        // PDF 的标记不一定在最开头，前 1024 字节里有就算
        Signature.Pdf => head[..Math.Min(head.Length, 1024)].IndexOf("%PDF-"u8) >= 0,
        Signature.Ole => head.StartsWith((ReadOnlySpan<byte>)[0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1]),
        Signature.Zip => head.StartsWith((ReadOnlySpan<byte>)[0x50, 0x4B, 0x03, 0x04]) || head.StartsWith((ReadOnlySpan<byte>)[0x50, 0x4B, 0x05, 0x06]),
        Signature.Rtf => head.StartsWith("{\\rtf"u8),
        Signature.Rar => head.StartsWith((ReadOnlySpan<byte>)[0x52, 0x61, 0x72, 0x21, 0x1A, 0x07]),
        Signature.SevenZip => head.StartsWith((ReadOnlySpan<byte>)[0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1C]),
        Signature.Gzip => head.StartsWith((ReadOnlySpan<byte>)[0x1F, 0x8B]),
        Signature.Tar => head.Length >= 262 && head.Slice(257, 5).SequenceEqual("ustar"u8),
        // MP3 与 AAC 可以没有标签、直接从音频帧开始：都有帧同步位，层位不为 0 是 MP3，为 0 是 AAC
        Signature.Mp3 => head.StartsWith("ID3"u8) || (head.Length >= 2 && head[0] == 0xFF && (head[1] & 0xE0) == 0xE0 && (head[1] & 0x06) != 0),
        Signature.Aac => head.StartsWith("ID3"u8) || head.StartsWith("ADIF"u8) || (head.Length >= 2 && head[0] == 0xFF && (head[1] & 0xF6) == 0xF0),
        Signature.Wav => IsRiff(head, "WAVE"u8),
        Signature.Avi => IsRiff(head, "AVI "u8),
        Signature.Ogg => head.StartsWith("OggS"u8),
        Signature.Flac => head.StartsWith("fLaC"u8) || head.StartsWith("ID3"u8),
        Signature.IsoMedia => IsIsoMedia(head),
        Signature.Matroska => head.StartsWith((ReadOnlySpan<byte>)[0x1A, 0x45, 0xDF, 0xA3]),
        // 文本没有固定文件头：先判断像不像纯文本，JSON 与 XML 再看第一个字符
        Signature.Text => IsText(head, out _),
        Signature.Json => IsText(head, out var json) && json is (byte)'{' or (byte)'[',
        Signature.Xml => IsText(head, out var xml) && xml == (byte)'<',
        _ => false,
    };

    /// <summary>
    /// RIFF 容器里装的是不是给定的格式
    /// </summary>
    /// <param name="head">内容的开头</param>
    /// <param name="form">格式标识，在第 9 到 12 字节</param>
    /// <returns>相符为 <see langword="true"/></returns>
    private static bool IsRiff(ReadOnlySpan<byte> head, ReadOnlySpan<byte> form)
        => head.Length >= 12 && head.StartsWith("RIFF"u8) && head.Slice(8, 4).SequenceEqual(form);

    /// <summary>
    /// ISO 基本媒体格式（MP4、MOV、M4A）
    /// </summary>
    /// <remarks>
    /// 第一个盒子是 ftyp，老的 QuickTime 文件也可能直接是 moov、mdat、free、skip、wide
    /// </remarks>
    /// <param name="head">内容的开头</param>
    /// <returns>相符为 <see langword="true"/></returns>
    private static bool IsIsoMedia(ReadOnlySpan<byte> head)
    {
        if (head.Length < 8)
        {
            return false;
        }

        // 每个盒子前 4 字节是长度，后 4 字节是类型
        var box = head.Slice(4, 4);
        return box.SequenceEqual("ftyp"u8) || box.SequenceEqual("moov"u8) || box.SequenceEqual("mdat"u8)
            || box.SequenceEqual("free"u8) || box.SequenceEqual("skip"u8) || box.SequenceEqual("wide"u8);
    }

    /// <summary>
    /// AVIF：ftyp 盒子的主品牌或兼容品牌里有 avif / avis
    /// </summary>
    /// <param name="head">内容的开头</param>
    /// <returns>是 AVIF 为 <see langword="true"/></returns>
    private static bool IsAvif(ReadOnlySpan<byte> head)
    {
        if (head.Length < 16 || !head.Slice(4, 4).SequenceEqual("ftyp"u8))
        {
            return false;
        }

        // 盒子的长度写在最前面 4 字节（大端），品牌只在这个盒子里找
        var size = (int)Math.Min((uint)(head[0] << 24 | head[1] << 16 | head[2] << 8 | head[3]), (uint)head.Length);
        for (var offset = 8; offset + 4 <= size; offset += 4)
        {
            // 主品牌在 8，之后 12 是次版本号，兼容品牌从 16 起
            if (offset == 12)
            {
                continue;
            }

            var brand = head.Slice(offset, 4);
            if (brand.SequenceEqual("avif"u8) || brand.SequenceEqual("avis"u8))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 内容开头是不是纯文本
    /// </summary>
    /// <remarks>
    /// 没有 NUL（带 UTF-16 字节序标记的除外）、控制字符不超过百分之一、开头不是可执行文件或已知的二进制签名
    /// </remarks>
    /// <param name="head">内容的开头</param>
    /// <param name="first">去掉字节序标记与空白后的第一个字符（ASCII 以外的为 0）</param>
    /// <returns>是纯文本为 <see langword="true"/></returns>
    private static bool IsText(ReadOnlySpan<byte> head, out byte first)
    {
        first = 0;
        // 有 UTF-16 字节序标记的直接算文本，只要找出第一个不是空白的字符
        var littleEndian = head.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xFE]);
        if (littleEndian || head.StartsWith((ReadOnlySpan<byte>)[0xFE, 0xFF]))
        {
            for (var i = 2; i + 1 < head.Length; i += 2)
            {
                var unit = littleEndian ? head[i] | head[i + 1] << 8 : head[i] << 8 | head[i + 1];
                if (unit is not (0x20 or 0x09 or 0x0A or 0x0D))
                {
                    first = unit < 0x80 ? (byte)unit : (byte)0;
                    break;
                }
            }

            return true;
        }

        // 没有标记的先排除可执行文件、脚本与已知的二进制格式
        if (IsExecutable(head) || IsBinary(head))
        {
            return false;
        }

        // 再数控制字符：有 NUL 就不是文本，其余的太多也不是
        var controls = 0;
        foreach (var value in head)
        {
            if (value == 0)
            {
                return false;
            }

            // 制表、换行、换页、回车与 ESC（终端日志的颜色）算正常
            if ((value < 0x20 && value is not (0x09 or 0x0A or 0x0C or 0x0D or 0x1B)) || value == 0x7F)
            {
                controls++;
            }
        }

        if (controls * 100 > head.Length)
        {
            return false;
        }

        // 跳过 UTF-8 标记与空白，取第一个字符
        var body = head.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]) ? head[3..] : head;
        var start = body.IndexOfAnyExcept((ReadOnlySpan<byte>)[0x20, 0x09, 0x0A, 0x0D]);
        first = start < 0 ? (byte)0 : body[start];
        return true;
    }

    /// <summary>
    /// 开头是不是已知的二进制格式（纯文本的扩展名不收）
    /// </summary>
    /// <param name="head">内容的开头</param>
    /// <returns>合其中一种签名为 <see langword="true"/></returns>
    private static bool IsBinary(ReadOnlySpan<byte> head)
    {
        foreach (var signature in (ReadOnlySpan<Signature>)[Signature.Jpeg, Signature.Png, Signature.Gif, Signature.Webp, Signature.Ico, Signature.Pdf, Signature.Ole, Signature.Zip, Signature.Rar, Signature.SevenZip, Signature.Gzip, Signature.Ogg, Signature.Matroska])
        {
            if (Matches(signature, head))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 开头是不是可执行文件或脚本
    /// </summary>
    /// <remarks>
    /// Windows 可执行文件（MZ）、ELF、Mach-O 与 Java 类文件、以 <c>#!</c> 开头的脚本、PHP 与 ASP / JSP 的服务端标记
    /// </remarks>
    /// <param name="head">内容的开头</param>
    /// <returns>是可执行文件或脚本为 <see langword="true"/></returns>
    private static bool IsExecutable(ReadOnlySpan<byte> head)
    {
        // 编译好的程序：文件头固定，直接比
        if (head.StartsWith("MZ"u8) || head.StartsWith((ReadOnlySpan<byte>)[0x7F, 0x45, 0x4C, 0x46])
            || head.StartsWith((ReadOnlySpan<byte>)[0xFE, 0xED, 0xFA, 0xCE]) || head.StartsWith((ReadOnlySpan<byte>)[0xFE, 0xED, 0xFA, 0xCF])
            || head.StartsWith((ReadOnlySpan<byte>)[0xCE, 0xFA, 0xED, 0xFE]) || head.StartsWith((ReadOnlySpan<byte>)[0xCF, 0xFA, 0xED, 0xFE])
            || head.StartsWith((ReadOnlySpan<byte>)[0xCA, 0xFE, 0xBA, 0xBE]))
        {
            return true;
        }

        // 脚本与服务端标记：前面可能有 UTF-8 标记与空白，跳过之后再看
        var body = head.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]) ? head[3..] : head;
        var start = body.IndexOfAnyExcept((ReadOnlySpan<byte>)[0x20, 0x09, 0x0A, 0x0D]);
        if (start < 0)
        {
            return false;
        }

        body = body[start..];
        return body.StartsWith("#!"u8) || StartsWithIgnoreCase(body, "<?php"u8) || body.StartsWith("<%"u8);
    }

    /// <summary>
    /// 是否以给定的前缀开头，不分大小写
    /// </summary>
    /// <param name="value">内容</param>
    /// <param name="prefix">前缀（小写 ASCII）</param>
    /// <returns>是为 <see langword="true"/></returns>
    private static bool StartsWithIgnoreCase(ReadOnlySpan<byte> value, ReadOnlySpan<byte> prefix)
    {
        if (value.Length < prefix.Length)
        {
            return false;
        }

        for (var i = 0; i < prefix.Length; i++)
        {
            if (char.ToLowerInvariant((char)value[i]) != (char)prefix[i])
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// 内容的签名种类
    /// </summary>
    /// <remarks>
    /// 同一种签名的几个扩展名，内容的开头分不出彼此
    /// </remarks>
    private enum Signature
    {
        Jpeg,
        Png,
        Gif,
        Webp,
        Bmp,
        Ico,
        Avif,
        Pdf,
        Ole,
        Zip,
        Rtf,
        Rar,
        SevenZip,
        Gzip,
        Tar,
        Mp3,
        Aac,
        Wav,
        Avi,
        Ogg,
        Flac,
        IsoMedia,
        Matroska,
        Text,
        Json,
        Xml,
    }
}
