// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using XiHan.BasicApp.Plugins.Domain.Packages;

namespace XiHan.BasicApp.Integration.Tests.Infrastructure;

/// <summary>
/// 把示例插件 CrmPlugin 的构建产物装成插件包
/// </summary>
/// <remarks>
/// 根上放两份清单、前端文案、页面描述、打印数据源的定义、审批业务的缺省流程与脚本的 <c>web/</c>，其余构建产物放进 <c>runtimes/&lt;当前运行时标识&gt;/</c>；旁挂清单的 <c>runtimes</c> 换成当前运行时标识，与包里有的一致
/// 脚本页面与审批单据组件要受信任的签名：包用本进程的测试密钥签名，宿主经 <see cref="Trust"/> 信任它；集成测试不跑前端构建，没构建过 <c>web/</c> 时缺的模块换成最小的 ES 模块（浏览器之外不执行）
/// 构建产物取与测试同一配置的输出：工程目录下的 <c>bin/&lt;配置&gt;/&lt;目标框架&gt;</c>，或 <c>--artifacts-path</c> 布局里的 <c>bin/CrmPlugin/&lt;配置&gt;</c>；测试工程引用示例插件只为让它先构建
/// </remarks>
internal static class CrmPluginPackage
{
    /// <summary>
    /// 短名
    /// </summary>
    public const string Name = "crm";

    /// <summary>
    /// 清单 ID
    /// </summary>
    public const string ManifestId = "xihan.samples.crm";

    /// <summary>
    /// 查看客户
    /// </summary>
    public const string Read = "crm.crm-customers.read";

    /// <summary>
    /// 新建客户
    /// </summary>
    public const string Create = "crm.crm-customers.create";

    /// <summary>
    /// 修改客户
    /// </summary>
    public const string Update = "crm.crm-customers.update";

    /// <summary>
    /// 删除客户
    /// </summary>
    public const string Delete = "crm.crm-customers.delete";

    /// <summary>
    /// 查看折扣申请
    /// </summary>
    public const string DiscountsRead = "crm.crm-discounts.read";

    /// <summary>
    /// 提交折扣申请
    /// </summary>
    public const string DiscountsCreate = "crm.crm-discounts.create";

    /// <summary>
    /// 示例插件的发布者
    /// </summary>
    public const string Publisher = "XiHanFun";

    /// <summary>
    /// 工作台小组件「最近的客户」的键
    /// </summary>
    public const string Widget = "crm.recent";

    /// <summary>
    /// 打印数据源「客户卡片」的编码
    /// </summary>
    public const string PrintDataSource = "crm.customer";

    /// <summary>
    /// 审批业务「折扣申请」的业务码
    /// </summary>
    public const string DiscountBusiness = "crm.discount";

    /// <summary>
    /// 看板（脚本页面）的模块在包里的路径
    /// </summary>
    public const string BoardModule = "web/board.js";

    /// <summary>
    /// 折扣申请的审批单据组件在包里的路径
    /// </summary>
    public const string DiscountFormModule = "web/discount-approval.js";

    /// <summary>
    /// 留在包根上的文件与目录
    /// </summary>
    private static readonly string[] _rootEntries = ["xihan.manifest.json", "basicapp.plugin.json", "locales/", "pages/", "prints/", "workflows/", "web/"];

    /// <summary>
    /// 包里必须有的脚本模块：没构建前端时补最小模块
    /// </summary>
    private static readonly string[] _modules = [BoardModule, DiscountFormModule];

    private static readonly ECDsa _signer = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    /// <summary>
    /// 安装时要批准的授予
    /// </summary>
    /// <remarks>
    /// 脚本、回调宿主的管道能力、发起审批的回调权限码与订阅的公开事件
    /// </remarks>
    public static string[] Grants { get; } = ["callback:plugins.plugin-approvals.start", "capability:kernel.pipeline", "event:" + UserCreatedTopic, "ui:script"];

    /// <summary>
    /// 示例插件订阅的公开事件
    /// </summary>
    public const string UserCreatedTopic = "basicapp.identity.user-created";

    /// <summary>
    /// 信任签这个包的测试密钥的配置
    /// </summary>
    public static KeyValuePair<string, string?>[] Trust { get; } =
    [
        new("BasicApp:Plugins:TrustedPublishers:0:Name", Publisher),
        new("BasicApp:Plugins:TrustedPublishers:0:PublicKey", Convert.ToBase64String(_signer.ExportSubjectPublicKeyInfo())),
    ];

    /// <summary>
    /// 示例插件的构建产物目录
    /// </summary>
    public static string Output { get; } = Locate();

    /// <summary>
    /// 装出插件包
    /// </summary>
    /// <param name="descriptor">写进包之前改旁挂清单</param>
    public static byte[] Build(Action<JsonObject>? descriptor = null)
    {
        var runtime = RuntimeInformation.RuntimeIdentifier;
        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            var present = new HashSet<string>(StringComparer.Ordinal);
            foreach (var file in Directory.EnumerateFiles(Output, "*", SearchOption.AllDirectories))
            {
                var path = Path.GetRelativePath(Output, file).Replace('\\', '/');
                var root = _rootEntries.Any(e => e.EndsWith('/') ? path.StartsWith(e, StringComparison.Ordinal) : path == e);
                var content = path == "basicapp.plugin.json" ? Descriptor(file, runtime, descriptor) : File.ReadAllBytes(file);
                using var stream = archive.CreateEntry(root ? path : $"runtimes/{runtime}/{path}").Open();
                stream.Write(content);
                present.Add(path);
            }

            foreach (var module in _modules.Where(m => !present.Contains(m)))
            {
                using var stream = archive.CreateEntry(module).Open();
                stream.Write("export default {}\n"u8);
            }
        }

        PluginSignature.SignAsync(buffer, _signer, CancellationToken.None).GetAwaiter().GetResult();
        return buffer.ToArray();
    }

    /// <summary>
    /// 旁挂清单，<c>runtimes</c> 换成当前运行时标识，再按调用方的要求改
    /// </summary>
    private static byte[] Descriptor(string file, string runtime, Action<JsonObject>? change)
    {
        var descriptor = JsonNode.Parse(File.ReadAllText(file))!.AsObject();
        descriptor["runtimes"] = new JsonArray(runtime);
        change?.Invoke(descriptor);
        return Encoding.UTF8.GetBytes(descriptor.ToJsonString());
    }

    /// <summary>
    /// 按测试自己的输出目录找到示例插件同一配置的输出
    /// </summary>
    private static string Locate()
    {
        var output = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        var backend = output;
        while (backend is not null && !File.Exists(Path.Combine(backend.FullName, "XiHan.BasicApp.slnx")))
        {
            backend = backend.Parent;
        }

        if (backend is null)
        {
            throw new InvalidOperationException("Cannot locate the backend directory from " + AppContext.BaseDirectory);
        }

        // 工程目录布局：test/<工程>/bin/<配置>/<目标框架>；artifacts 布局：bin/<工程>/<配置>
        string[] candidates =
        [
            Path.Combine(backend.FullName, "samples", "CrmPlugin", "bin", output.Parent!.Name, output.Name),
            Path.Combine(output.Parent.Parent!.FullName, "CrmPlugin", output.Name),
        ];
        return candidates.FirstOrDefault(static c => File.Exists(Path.Combine(c, "xihan.manifest.json")))
            ?? throw new InvalidOperationException($"The sample plugin has not been built; looked in {string.Join(", ", candidates)}.");
    }
}
