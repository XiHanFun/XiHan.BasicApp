// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Schema;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Events;
using XiHan.BasicApp.Realtime.Infrastructure;
using XiHan.Framework.Protocols.Http.OpenApi;

namespace XiHan.BasicApp.Host.Contracts;

/// <summary>
/// <c>contracts export</c> 命令：把接口文档与推送方法清单写到目录
/// </summary>
/// <remarks>
/// <c>contracts export --out &lt;目录&gt;</c>：把宿主装配后的接口文档（<c>openapi.json</c>，含操作、权限码扩展与普通端点）写到目录，不启动应用、不连数据库
/// 文档输入由框架 <see cref="OpenApiDocumentSource.FromServices"/> 组装，与 <c>MapXiHanOpenApi</c> 服务的 <c>/openapi.json</c> 同源（集成测试逐字节比对）
/// 同目录另出 <c>realtime.json</c>：Hub 路径与服务端推送的方法名清单（方案 5.11，不是第二份 API 文档）；<c>events.json</c>：插件可以订阅的公开事件与载荷的 JSON Schema（给插件开发者）
/// 前端 <c>gen-contracts</c> 读前两个文件，CI 的契约漂移门禁比对整个目录
/// </remarks>
public static class ContractsExporter
{
    /// <summary>
    /// 输出文件名
    /// </summary>
    public const string FileName = "openapi.json";

    /// <summary>
    /// 推送方法清单的文件名
    /// </summary>
    public const string RealtimeFileName = "realtime.json";

    /// <summary>
    /// 公开事件契约的文件名
    /// </summary>
    public const string EventsFileName = "events.json";

    /// <summary>
    /// 导出载荷 Schema 的选项
    /// </summary>
    /// <remarks>
    /// 载荷总有值：根与没标可空的成员都写成不可空，可空的照注解
    /// </remarks>
    private static readonly JsonSchemaExporterOptions _schemaOptions = new() { TreatNullObliviousAsNonNullable = true };

    /// <summary>
    /// 解析 <c>contracts export</c> 命令行
    /// </summary>
    /// <remarks>
    /// 写法 <c>contracts export --out &lt;目录&gt;</c>（或 <c>--out=&lt;目录&gt;</c>）
    /// </remarks>
    /// <param name="args">命令行参数</param>
    /// <param name="outputDirectory">输出目录，不是这条命令时为空</param>
    /// <returns>是这条命令即为真，不是这条命令返回假</returns>
    /// <exception cref="ArgumentException">是这条命令但缺 <c>--out</c>（用法错误）</exception>
    public static bool TryParse(IReadOnlyList<string> args, [NotNullWhen(true)] out string? outputDirectory)
    {
        ArgumentNullException.ThrowIfNull(args);
        outputDirectory = null;
        // 前两个参数对不上就不是这条命令，交给后面的启动方式
        if (args.Count < 2 || !string.Equals(args[0], "contracts", StringComparison.Ordinal) || !string.Equals(args[1], "export", StringComparison.Ordinal))
        {
            return false;
        }

        // 两种写法都收；一个 --out 都没有即用法错误
        for (var i = 2; i < args.Count; i++)
        {
            if (string.Equals(args[i], "--out", StringComparison.Ordinal) && i + 1 < args.Count)
            {
                outputDirectory = args[i + 1];
                return true;
            }

            if (args[i].StartsWith("--out=", StringComparison.Ordinal))
            {
                outputDirectory = args[i]["--out=".Length..];
                return true;
            }
        }

        throw new ArgumentException("Usage: contracts export --out <directory>");
    }

    /// <summary>
    /// 生成文档与推送方法清单并写到 <paramref name="outputDirectory"/>
    /// </summary>
    /// <remarks>
    /// 把完整路径打到 stdout
    /// </remarks>
    /// <param name="app">装配好、没有启动的宿主</param>
    /// <param name="outputDirectory">输出目录，没有就建</param>
    /// <returns>进程退出码</returns>
    public static int Export(WebApplication app, string outputDirectory)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputDirectory);
        // 三份文件每次都整份重写，写完一份打出一份的路径
        var document = Build(app);
        Directory.CreateDirectory(outputDirectory);
        var path = Path.Combine(outputDirectory, FileName);
        File.WriteAllBytes(path, document);
        Console.Out.WriteLine(Path.GetFullPath(path));
        var realtime = Path.Combine(outputDirectory, RealtimeFileName);
        File.WriteAllBytes(realtime, BuildRealtime(app.Services));
        Console.Out.WriteLine(Path.GetFullPath(realtime));
        var events = Path.Combine(outputDirectory, EventsFileName);
        File.WriteAllBytes(events, BuildEvents());
        Console.Out.WriteLine(Path.GetFullPath(events));
        return 0;
    }

    /// <summary>
    /// 生成推送方法清单
    /// </summary>
    /// <remarks>
    /// 格式 <c>{"hubs":[{"path":"/hubs/chat","methods":[...],"invocations":[...]}, ...]}</c>：Hub 按路径排序，<c>methods</c> 是服务端推送的方法、
    /// <c>invocations</c> 是客户端可调的方法（没有即不写），都按字母序，缩进两格、LF 换行
    /// Hub 与方法名取自各包登记 Hub 时给的清单（<see cref="RealtimeHubContracts.Of"/>）：二开的包登记了 Hub 即一并导出，宿主不另列
    /// </remarks>
    /// <param name="services">宿主的服务</param>
    /// <returns>清单的 UTF-8 字节</returns>
    public static byte[] BuildRealtime(IServiceProvider services)
    {
        var hubs = RealtimeHubContracts.Of(services);
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true, NewLine = "\n" }))
        {
            writer.WriteStartObject();
            writer.WriteStartArray("hubs");
            foreach (var (path, methods, invocations) in hubs)
            {
                writer.WriteStartObject();
                writer.WriteString("path", path);
                WriteNames(writer, "methods", methods);
                if (invocations.Count > 0)
                {
                    WriteNames(writer, "invocations", invocations);
                }

                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        buffer.WriteByte((byte)'\n');
        return buffer.ToArray();
    }

    /// <summary>
    /// 生成公开事件契约
    /// </summary>
    /// <remarks>
    /// 格式 <c>{"events":[{"topic":"…","type":"…","package":"identity","description":"…","schema":{…}}, ...]}</c>：取 Contracts 的 <see cref="PublicEvents"/>，按主题排序；
    /// <c>type</c> 是 CloudEvents 的类型（与主题相同），<c>schema</c> 是载荷的 JSON Schema，由发出时用的同一份序列化元数据导出。缩进两格、LF 换行
    /// </remarks>
    /// <returns>契约的 UTF-8 字节</returns>
    public static byte[] BuildEvents()
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true, NewLine = "\n" }))
        {
            writer.WriteStartObject();
            writer.WriteStartArray("events");
            foreach (var item in PublicEvents.All.OrderBy(static e => e.Topic, StringComparer.Ordinal))
            {
                writer.WriteStartObject();
                writer.WriteString("topic", item.Topic);
                writer.WriteString("type", item.Topic);
                writer.WriteString("package", item.Package);
                writer.WriteString("description", item.Description);
                writer.WritePropertyName("schema");
                JsonSchemaExporter.GetJsonSchemaAsNode(item.Payload, _schemaOptions).WriteTo(writer);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        buffer.WriteByte((byte)'\n');
        return buffer.ToArray();
    }

    /// <summary>
    /// 写一组名称，按字母序排
    /// </summary>
    /// <param name="writer">写到哪里</param>
    /// <param name="property">属性名</param>
    /// <param name="names">名称</param>
    private static void WriteNames(Utf8JsonWriter writer, string property, IReadOnlyList<string> names)
    {
        writer.WriteStartArray(property);
        foreach (var name in names.Order(StringComparer.Ordinal))
        {
            writer.WriteStringValue(name);
        }

        writer.WriteEndArray();
    }

    /// <summary>
    /// 生成接口文档的字节
    /// </summary>
    /// <remarks>
    /// 标题与版本取 <see cref="AppInfo"/>，端点取宿主全部数据源，摘要按默认区域
    /// </remarks>
    /// <param name="app">装配好的宿主，启动与否都行</param>
    /// <returns>文档的 UTF-8 字节</returns>
    public static byte[] Build(WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var endpoints = ((IEndpointRouteBuilder)app).DataSources.SelectMany(static source => source.Endpoints);
        var source = OpenApiDocumentSource.FromServices(app.Services, BasicAppOpenApi.Options(), endpoints);
        return OpenApiDocumentBuilder.Build(source);
    }
}
