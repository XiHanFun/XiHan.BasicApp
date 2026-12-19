// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Text;
using XiHan.BasicApp.Files.Domain.Entities;

namespace XiHan.BasicApp.Files.Infrastructure;

/// <summary>
/// 导出文件的写入端
/// </summary>
/// <remarks>
/// 先写表头，再一行一行写，最后收尾；内容直接写进调用方给的流（导出时是临时文件），不在内存里攒整份结果
/// </remarks>
public interface IExportSink : IAsyncDisposable
{
    /// <summary>
    /// 写一行（表头也是一行）
    /// </summary>
    /// <param name="cells">单元格文本</param>
    /// <param name="cancellationToken">取消令牌</param>
    Task WriteRowAsync(IReadOnlyList<string> cells, CancellationToken cancellationToken);

    /// <summary>
    /// 收尾（补齐文件结构）
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    Task CompleteAsync(CancellationToken cancellationToken);
}

/// <summary>
/// 导出写入端的工厂
/// </summary>
public static class ExportSinks
{
    /// <summary>
    /// 按格式建写入端
    /// </summary>
    /// <param name="format">格式</param>
    /// <param name="output">输出流（写入端不释放它）</param>
    /// <returns>写入端</returns>
    public static IExportSink Create(ExportFormat format, Stream output)
        => format == ExportFormat.Xlsx ? new XlsxExportSink(output) : new CsvExportSink(output);

    /// <summary>
    /// 结果文件的扩展名
    /// </summary>
    /// <param name="format">格式</param>
    /// <returns>扩展名（含点）</returns>
    public static string ExtensionOf(ExportFormat format) => format == ExportFormat.Xlsx ? ".xlsx" : ".csv";

    /// <summary>
    /// 结果文件的内容类型
    /// </summary>
    /// <param name="format">格式</param>
    /// <returns>内容类型</returns>
    public static string ContentTypeOf(ExportFormat format)
        => format == ExportFormat.Xlsx ? "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet" : "text/csv";
}

/// <summary>
/// CSV 写入端
/// </summary>
/// <remarks>
/// UTF-8 带 BOM（Excel 直接打开不乱码），CRLF 换行，含逗号、引号或换行的单元格加引号、引号成对转义
/// </remarks>
/// <param name="output">输出流</param>
internal sealed class CsvExportSink(Stream output) : IExportSink
{
    private readonly StreamWriter _writer = new(output, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), bufferSize: 65536, leaveOpen: true) { NewLine = "\r\n" };

    /// <inheritdoc />
    public async Task WriteRowAsync(IReadOnlyList<string> cells, CancellationToken cancellationToken)
    {
        for (var i = 0; i < cells.Count; i++)
        {
            if (i > 0)
            {
                await _writer.WriteAsync(',').ConfigureAwait(false);
            }

            await _writer.WriteAsync(Escape(cells[i]).AsMemory(), cancellationToken).ConfigureAwait(false);
        }

        await _writer.WriteLineAsync().ConfigureAwait(false);
    }

    /// <inheritdoc />
    public Task CompleteAsync(CancellationToken cancellationToken) => _writer.FlushAsync(cancellationToken);

    /// <inheritdoc />
    public ValueTask DisposeAsync() => _writer.DisposeAsync();

    /// <summary>
    /// 按 CSV 的规则转义一个单元格
    /// </summary>
    /// <param name="value">单元格文本</param>
    /// <returns>防过公式注入、需要时加了引号的文本</returns>
    private static string Escape(string value)
    {
        var safe = Neutralize(value);
        return safe.AsSpan().IndexOfAny(",\"\r\n") >= 0 ? $"\"{safe.Replace("\"", "\"\"", StringComparison.Ordinal)}\"" : safe;
    }

    /// <summary>
    /// 防公式注入
    /// </summary>
    /// <remarks>
    /// 以这些字符开头的单元格，电子表格软件打开时会当公式执行，前面加单引号；单个字符（如占位的 -）与普通数字（如负数、带加号的手机号）不是公式，保持原样。XLSX 写的是内联字符串，不会被当公式
    /// </remarks>
    /// <param name="value">单元格文本</param>
    /// <returns>可能被当公式的前面加了单引号，其余原样</returns>
    private static string Neutralize(string value)
    {
        // 开头不是公式引导符，或只有一个字符，都不会被当公式
        if (value.Length < 2 || value[0] is not ('=' or '+' or '-' or '@' or '\t' or '\r' or '\n'))
        {
            return value;
        }

        // 带正负号的普通数字放过，免得导出的负数变成文本
        return decimal.TryParse(value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out _) ? value : "'" + value;
    }
}

/// <summary>
/// XLSX 写入端
/// </summary>
/// <remarks>
/// 一个工作表、内联字符串，直接写 OOXML 的五个部件；工作表部件最后写，行随到随写
/// </remarks>
internal sealed class XlsxExportSink : IExportSink
{
    private readonly ZipArchive _archive;
    private readonly Stream _sheet;
    private readonly StreamWriter _writer;
    private int _row;

    /// <summary>
    /// 写好固定的部件，打开工作表等着写行
    /// </summary>
    /// <remarks>
    /// 压缩包一次只能写一个条目：内容类型、关系与工作簿先写完关掉，工作表放最后一直开着，行直接写进去
    /// </remarks>
    /// <param name="output">输出流，写入端不释放它</param>
    public XlsxExportSink(Stream output)
    {
        _archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true);
        // 四个固定部件：内容类型、包关系、工作簿（一张 Sheet1）、工作簿到工作表的关系
        Part("[Content_Types].xml", """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/></Types>""");
        Part("_rels/.rels", """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>""");
        Part("xl/workbook.xml", """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets><sheet name="Sheet1" sheetId="1" r:id="rId1"/></sheets></workbook>""");
        Part("xl/_rels/workbook.xml.rels", """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/></Relationships>""");
        _sheet = _archive.CreateEntry("xl/worksheets/sheet1.xml", CompressionLevel.Optimal).Open();
        _writer = new StreamWriter(_sheet, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), bufferSize: 65536);
        _writer.Write("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData>""");
    }

    /// <inheritdoc />
    public async Task WriteRowAsync(IReadOnlyList<string> cells, CancellationToken cancellationToken)
    {
        // 行号从 1 起，表头占第 1 行；单元格一律写成内联字符串，不建共享字符串表，行才能随到随写
        _row++;
        var builder = new StringBuilder("<row r=\"").Append(_row).Append("\">");
        foreach (var cell in cells)
        {
            builder.Append("<c t=\"inlineStr\"><is><t xml:space=\"preserve\">").Append(SecurityElement.Escape(Clean(cell))).Append("</t></is></c>");
        }

        builder.Append("</row>");
        await _writer.WriteAsync(builder, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task CompleteAsync(CancellationToken cancellationToken)
    {
        await _writer.WriteAsync("</sheetData></worksheet>".AsMemory(), cancellationToken).ConfigureAwait(false);
        await _writer.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await _writer.DisposeAsync().ConfigureAwait(false);
        await _sheet.DisposeAsync().ConfigureAwait(false);
        _archive.Dispose();
    }

    /// <summary>
    /// XML 1.0 不允许的控制字符去掉（制表、换行、回车保留）
    /// </summary>
    /// <param name="value">单元格文本</param>
    /// <returns>没有非法字符时原样返回</returns>
    private static string Clean(string value)
        => value.Any(static c => c < 0x20 && c is not ('\t' or '\n' or '\r')) ? new string([.. value.Where(static c => c >= 0x20 || c is '\t' or '\n' or '\r')]) : value;

    /// <summary>
    /// 往压缩包里写一个固定内容的部件
    /// </summary>
    /// <param name="name">部件在包里的路径</param>
    /// <param name="content">部件的 XML</param>
    private void Part(string name, string content)
    {
        using var writer = new StreamWriter(_archive.CreateEntry(name, CompressionLevel.Optimal).Open(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        writer.Write(content);
    }
}
