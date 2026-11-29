// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Files.Infrastructure;

/// <summary>
/// 导入文件读成的表
/// </summary>
/// <remarks>
/// 第一行是表头，其余是数据行（首格以 <c>#</c> 开头的说明行与整行为空的行不算）；单元格一律是文本（XLSX 的日期按单元格格式换成 <c>yyyy-MM-dd</c> 或 <c>yyyy-MM-ddTHH:mm:ss</c>，数字按不变区域写出），空单元格为空串
/// </remarks>
/// <param name="Header">表头</param>
/// <param name="Rows">数据行（与表头等宽，短的补空串）</param>
public sealed record ImportTable(IReadOnlyList<string> Header, IReadOnlyList<string[]> Rows);

/// <summary>
/// 读导入文件：CSV 与 XLSX
/// </summary>
/// <remarks>
/// XLSX 只读第一张工作表，按 Office Open XML 的 zip 结构自己解析（与导出的 <c>XlsxExportSink</c> 对称，不引第三方库）：共享字符串、行内字符串、数字、布尔与公式的缓存值；
/// 单元格格式是日期（内建格式 14–22、45–47，或自定义格式里有年月日时分秒）的数字按 1900 日期系统换成日期
/// CSV 按 RFC 4180：逗号分隔、双引号包裹与转义、引号里可以换行，去掉 UTF-8 BOM
/// </remarks>
public static class ImportTables
{
    private static readonly HashSet<int> _builtInDateFormats = [14, 15, 16, 17, 18, 19, 20, 21, 22, 45, 46, 47];

    /// <summary>
    /// 按扩展名读
    /// </summary>
    /// <param name="content">文件内容</param>
    /// <param name="fileName">文件名（定格式）</param>
    /// <param name="maxRows">数据行上限</param>
    /// <returns>表；格式不支持、读不了、没有表头或超过上限为 <c>FILES_VALIDATION</c></returns>
    public static Result<ImportTable> Read(Stream content, string fileName, int maxRows)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(fileName);
        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        if (!IsSupported(fileName))
        {
            return Error.Validation(FilesErrors.ImportFileUnsupported, FilesMessages.ImportFileUnsupported, MessageArguments.Of(("name", fileName)));
        }

        List<string[]> rows;
        try
        {
            rows = extension == ".xlsx" ? ReadXlsx(content, maxRows + 1) : ReadCsv(content, maxRows + 1);
        }
        catch (Exception exception) when (exception is InvalidDataException or XmlException or FormatException or DecoderFallbackException)
        {
            return Error.Validation(FilesErrors.ImportFileUnreadable, FilesMessages.ImportFileUnreadable, MessageArguments.Of(("name", fileName)));
        }

        if (rows.Count == 0)
        {
            return Error.Validation(FilesErrors.ImportFileEmpty, FilesMessages.ImportFileEmpty);
        }

        if (rows.Count > maxRows + 1)
        {
            return Error.Validation(FilesErrors.ImportTooManyRows, FilesMessages.ImportTooManyRows, MessageArguments.Of(("max", maxRows)));
        }

        var width = rows[0].Length;
        var header = rows[0].Select(static h => h.Trim()).ToList();
        var data = rows.Skip(1).Select(r => r.Length >= width ? r[..width] : [.. r, .. Enumerable.Repeat(string.Empty, width - r.Length)]).ToList();
        return new ImportTable(header, data);
    }

    /// <summary>
    /// 是不是认得的文件类型（按扩展名：<c>.csv</c>、<c>.xlsx</c>）
    /// </summary>
    /// <param name="fileName">文件名</param>
    /// <returns>认得为真</returns>
    public static bool IsSupported(string? fileName)
        => Path.GetExtension(fileName ?? string.Empty).ToLowerInvariant() is ".csv" or ".xlsx";

    /// <summary>
    /// 读 CSV
    /// </summary>
    internal static List<string[]> ReadCsv(Stream content, int limit)
    {
        using var reader = new StreamReader(content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), detectEncodingFromByteOrderMarks: true);
        var text = reader.ReadToEnd();
        var rows = new List<string[]>();
        var row = new List<string>();
        var cell = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < text.Length && text[i + 1] == '"')
                {
                    cell.Append('"');
                    i++;
                }
                else if (c == '"')
                {
                    quoted = false;
                }
                else
                {
                    cell.Append(c);
                }

                continue;
            }

            switch (c)
            {
                case '"' when cell.Length == 0:
                    quoted = true;
                    break;
                case ',':
                    row.Add(cell.ToString());
                    cell.Clear();
                    break;
                case '\r' or '\n':
                    if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                    {
                        i++;
                    }

                    row.Add(cell.ToString());
                    cell.Clear();
                    AddRow(rows, row);
                    row = [];
                    if (rows.Count > limit)
                    {
                        return rows;
                    }

                    break;
                default:
                    cell.Append(c);
                    break;
            }
        }

        if (cell.Length > 0 || row.Count > 0)
        {
            row.Add(cell.ToString());
            AddRow(rows, row);
        }

        return rows;
    }

    /// <summary>
    /// 读 XLSX 的第一张工作表
    /// </summary>
    internal static List<string[]> ReadXlsx(Stream content, int limit)
    {
        using var zip = new ZipArchive(content, ZipArchiveMode.Read, leaveOpen: true);
        var shared = ReadSharedStrings(zip);
        var dateStyles = ReadDateStyles(zip);
        var sheet = zip.GetEntry(FirstSheetPath(zip)) ?? throw new InvalidDataException("The workbook has no worksheet.");
        var rows = new List<string[]>();
        using var stream = sheet.Open();
        using var xml = XmlReader.Create(stream, new XmlReaderSettings { IgnoreWhitespace = true, DtdProcessing = DtdProcessing.Prohibit });
        var cells = new SortedDictionary<int, string>();
        string? type = null;
        var style = 0;
        var column = -1;
        string? raw = null;
        var inline = new StringBuilder();
        xml.Read();
        while (!xml.EOF)
        {
            if (xml.NodeType == XmlNodeType.Element && xml.LocalName == "c")
            {
                var reference = xml.GetAttribute("r");
                type = xml.GetAttribute("t");
                style = int.TryParse(xml.GetAttribute("s"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var s) ? s : 0;
                column = reference is null ? (cells.Count == 0 ? 0 : cells.Keys.Max() + 1) : ColumnOf(reference);
                raw = null;
                inline.Clear();
                if (xml.IsEmptyElement)
                {
                    cells[column] = string.Empty;
                }

                xml.Read();
            }
            else if (xml.NodeType == XmlNodeType.Element && xml.LocalName == "v")
            {
                raw = xml.ReadElementContentAsString();
            }
            else if (xml.NodeType == XmlNodeType.Element && xml.LocalName == "t")
            {
                inline.Append(xml.ReadElementContentAsString());
            }
            else if (xml.NodeType == XmlNodeType.EndElement && xml.LocalName == "c")
            {
                cells[column] = type switch
                {
                    "s" => int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var index) && index >= 0 && index < shared.Count ? shared[index] : string.Empty,
                    "inlineStr" => inline.ToString(),
                    "b" => raw == "1" ? "true" : "false",
                    "str" or "e" => raw ?? string.Empty,
                    _ => raw is null ? string.Empty : dateStyles.Contains(style) && double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var serial) ? DateOf(serial) : raw,
                };
                xml.Read();
            }
            else if (xml.NodeType == XmlNodeType.EndElement && xml.LocalName == "row")
            {
                AddRow(rows, cells.Count == 0 ? Array.Empty<string>() : [.. Enumerable.Range(0, cells.Keys.Max() + 1).Select(i => cells.GetValueOrDefault(i, string.Empty))]);
                cells.Clear();
                if (rows.Count > limit)
                {
                    return rows;
                }

                xml.Read();
            }
            else if (xml.NodeType == XmlNodeType.Element && xml.LocalName == "row" && xml.IsEmptyElement)
            {
                xml.Read();
            }
            else
            {
                xml.Read();
            }
        }

        return rows;
    }

    /// <summary>
    /// 1900 日期系统的序数换成日期文本：没有时间部分只写日期
    /// </summary>
    internal static string DateOf(double serial)
    {
        var date = DateTime.FromOADate(serial);
        return date.TimeOfDay == TimeSpan.Zero
            ? date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : date.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// 单元格引用（如 <c>AB12</c>）的列序号，从 0 起
    /// </summary>
    internal static int ColumnOf(string reference)
    {
        var column = 0;
        foreach (var c in reference)
        {
            if (c is < 'A' or > 'Z')
            {
                break;
            }

            column = (column * 26) + (c - 'A' + 1);
        }

        return column - 1;
    }

    private static void AddRow(List<string[]> rows, List<string> row) => AddRow(rows, row.ToArray());

    private static void AddRow(List<string[]> rows, string[] row)
    {
        if (row.Any(static c => !string.IsNullOrWhiteSpace(c)) && !row[0].TrimStart().StartsWith('#'))
        {
            rows.Add(row);
        }
    }

    private static string FirstSheetPath(ZipArchive zip)
    {
        // 工作簿里第一张表的关系 ID → 关系里的目标；找不到就按惯例取 sheet1
        var workbook = zip.GetEntry("xl/workbook.xml");
        var relations = zip.GetEntry("xl/_rels/workbook.xml.rels");
        if (workbook is null || relations is null)
        {
            return "xl/worksheets/sheet1.xml";
        }

        string? id = null;
        using (var stream = workbook.Open())
        using (var xml = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit }))
        {
            while (xml.Read())
            {
                if (xml.NodeType == XmlNodeType.Element && xml.LocalName == "sheet")
                {
                    id = xml.GetAttribute("id", "http://schemas.openxmlformats.org/officeDocument/2006/relationships");
                    break;
                }
            }
        }

        using (var stream = relations.Open())
        using (var xml = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit }))
        {
            while (xml.Read())
            {
                if (xml.NodeType == XmlNodeType.Element && xml.LocalName == "Relationship" && xml.GetAttribute("Id") == id && xml.GetAttribute("Target") is { } target)
                {
                    return target.StartsWith('/') ? target.TrimStart('/') : "xl/" + target;
                }
            }
        }

        return "xl/worksheets/sheet1.xml";
    }

    private static List<string> ReadSharedStrings(ZipArchive zip)
    {
        var strings = new List<string>();
        if (zip.GetEntry("xl/sharedStrings.xml") is not { } entry)
        {
            return strings;
        }

        using var stream = entry.Open();
        using var xml = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
        var current = new StringBuilder();
        var phonetic = 0;
        xml.Read();
        while (!xml.EOF)
        {
            if (xml.NodeType == XmlNodeType.Element && xml.LocalName == "si")
            {
                current.Clear();
                if (xml.IsEmptyElement)
                {
                    strings.Add(string.Empty);
                }

                xml.Read();
            }
            else if (xml.NodeType == XmlNodeType.Element && xml.LocalName == "rPh" && !xml.IsEmptyElement)
            {
                // 注音不进文本
                phonetic++;
                xml.Read();
            }
            else if (xml.NodeType == XmlNodeType.EndElement && xml.LocalName == "rPh")
            {
                phonetic--;
                xml.Read();
            }
            else if (xml.NodeType == XmlNodeType.Element && xml.LocalName == "t")
            {
                var text = xml.ReadElementContentAsString();
                if (phonetic == 0)
                {
                    current.Append(text);
                }
            }
            else if (xml.NodeType == XmlNodeType.EndElement && xml.LocalName == "si")
            {
                strings.Add(current.ToString());
                xml.Read();
            }
            else
            {
                xml.Read();
            }
        }

        return strings;
    }

    /// <summary>
    /// 单元格格式（<c>cellXfs</c> 的序号）里哪些是日期
    /// </summary>
    private static HashSet<int> ReadDateStyles(ZipArchive zip)
    {
        var dates = new HashSet<int>();
        if (zip.GetEntry("xl/styles.xml") is not { } entry)
        {
            return dates;
        }

        var customDates = new HashSet<int>();
        using var stream = entry.Open();
        using var xml = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
        var inCellXfs = false;
        var index = 0;
        while (xml.Read())
        {
            if (xml.NodeType == XmlNodeType.Element && xml.LocalName == "numFmt"
                && int.TryParse(xml.GetAttribute("numFmtId"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var custom)
                && IsDateFormat(xml.GetAttribute("formatCode")))
            {
                customDates.Add(custom);
            }
            else if (xml.NodeType == XmlNodeType.Element && xml.LocalName == "cellXfs")
            {
                inCellXfs = !xml.IsEmptyElement;
            }
            else if (xml.NodeType == XmlNodeType.EndElement && xml.LocalName == "cellXfs")
            {
                inCellXfs = false;
            }
            else if (inCellXfs && xml.NodeType == XmlNodeType.Element && xml.LocalName == "xf")
            {
                if (int.TryParse(xml.GetAttribute("numFmtId"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var format) && (_builtInDateFormats.Contains(format) || customDates.Contains(format)))
                {
                    dates.Add(index);
                }

                index++;
            }
        }

        return dates;
    }

    /// <summary>
    /// 自定义数字格式是不是日期
    /// </summary>
    /// <remarks>
    /// 去掉引号里的字面量与方括号里的颜色、条件后还有年月日时分秒
    /// </remarks>
    private static bool IsDateFormat(string? code)
    {
        if (string.IsNullOrEmpty(code))
        {
            return false;
        }

        var plain = new StringBuilder();
        var inQuote = false;
        var inBracket = false;
        foreach (var c in code)
        {
            if (c == '"')
            {
                inQuote = !inQuote;
            }
            else if (!inQuote && c == '[')
            {
                inBracket = true;
            }
            else if (!inQuote && c == ']')
            {
                inBracket = false;
            }
            else if (!inQuote && !inBracket)
            {
                plain.Append(char.ToLowerInvariant(c));
            }
        }

        var text = plain.ToString();
        return text.IndexOfAny(['y', 'd', 'h', 's']) >= 0 || (text.Contains('m') && !text.Contains('0'));
    }
}
