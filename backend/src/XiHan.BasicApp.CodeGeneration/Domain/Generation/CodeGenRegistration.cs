// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text;
using XiHan.BasicApp.CodeGeneration.Domain.Entities;
using XiHan.BasicApp.CodeGeneration.Domain.Services;

namespace XiHan.BasicApp.CodeGeneration.Domain.Generation;

/// <summary>
/// 登记片段：<c>_registration/&lt;资源&gt;.md</c>
/// </summary>
/// <remarks>
/// 用户已定：片段由引擎拼出、不做成模板
/// 「加入已有包」按文件列出要人工合入的行（错误码序号写成待填 <c>NNN</c>）；「新建包」写明加进解决方案与宿主（层级由生成的 Feature 以 <c>[assembly: AppPackage]</c> 声明为 Tier 3，架构测试与前端模块门禁不另登记）
/// 操作 ID 已被别的包占用时在开头告警（只提示、不拦）
/// </remarks>
public static class CodeGenRegistration
{
    /// <summary>
    /// 新建包登记的页面图标
    /// </summary>
    public const string PageIcon = "lucide:table";

    /// <summary>
    /// 新建包登记的页面排序号
    /// </summary>
    public const int PageOrder = 100;

    /// <summary>
    /// 片段的路径
    /// </summary>
    /// <param name="context">生成上下文</param>
    public static string PathOf(CodeGenContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return $"_registration/{context.Resource}.md";
    }

    /// <summary>
    /// 拼出片段
    /// </summary>
    /// <param name="context">生成上下文</param>
    /// <param name="items">要登记的操作、权限码与错误码</param>
    /// <param name="takenOperations">已被占用的操作 ID</param>
    /// <returns>片段的 Markdown 正文</returns>
    public static string Build(CodeGenContext context, CodeGenItems items, IReadOnlyCollection<string> takenOperations)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(takenOperations);
        var md = new StringBuilder();
        md.Append("# ").Append(context.DisplayName).Append("（`").Append(context.Resource).AppendLine("`）的登记片段").AppendLine();
        // 操作 ID 已被别的包占用：照样出片段，在最前面提醒先改名再合入
        if (takenOperations.Count > 0)
        {
            md.AppendLine("> **注意**：下列操作 ID 已被别的包占用，合入前请改类名或资源名重新生成：").AppendLine(">");
            foreach (var id in takenOperations)
            {
                md.Append("> - `").Append(id).AppendLine("`");
            }

            md.AppendLine();
        }

        // 新建包只写怎么接进解决方案与宿主；加入已有包要逐个文件列出人工合入的行
        if (context.Table.Target == CodeGenTarget.NewPackage)
        {
            NewPackage(md, context);
        }
        else
        {
            ExistingPackage(md, context, items);
        }

        return md.ToString();
    }

    /// <summary>
    /// 写「新建包」的接入步骤
    /// </summary>
    /// <param name="md">片段正文，往后追加</param>
    /// <param name="context">生成上下文</param>
    private static void NewPackage(StringBuilder md, CodeGenContext context)
    {
        var ns = context.Namespace;
        var module = context.ModuleName;
        md.Append("## 新建包 `").Append(ns).AppendLine("`").AppendLine();
        md.AppendLine("包级文件只在第一次生成时写出，之后再加资源请选「加入已有包」。生成的 `" + module + "Feature.cs` 已声明这是 Tier 3 的包（可选模块，只依赖 Contracts 与 Runtime），架构测试与前端模块门禁据此收集，不另登记：").AppendLine();
        md.AppendLine("1. `backend/XiHan.BasicApp.slnx` 的 `/3.Optional/` 文件夹：").AppendLine();
        Code(md, "xml", $"<Project Path=\"src/{ns}/{ns}.csproj\" />");
        md.AppendLine("2. 宿主 `src/XiHan.BasicApp.Host/XiHan.BasicApp.Host.csproj`：").AppendLine();
        Code(md, "xml", $"<ProjectReference Include=\"../{ns}/{ns}.csproj\" />");
        md.AppendLine("3. 宿主 `BasicAppHost` 装配特性的地方：").AppendLine();
        Code(md, "csharp", $"xihan.UseFeature<{ns}.{module}Feature>();");
        md.AppendLine("4. 宿主 `BasicAppOpenApi` 的分组（序号按现有分组往后排）：").AppendLine();
        Code(md, "csharp", $"Group(\"{context.ModuleCode}\", 200),");
        md.AppendLine("5. 导出契约（`contracts export`）后在 `frontend` 运行 `pnpm gen:contracts`。").AppendLine();
        // 只生成后端时没有前端模块，不写这一步
        if (context.Table.Scope != CodeGenScope.BackendOnly)
        {
            md.AppendLine("6. 前端模块 `src/modules/" + context.ModuleCode + "` 随生成写出，不另登记；视图键 `" + context.Resource + "/index` 要全局唯一。").AppendLine();
        }
    }

    /// <summary>
    /// 写「加入已有包」要人工合入的行
    /// </summary>
    /// <param name="md">片段正文，往后追加</param>
    /// <param name="context">生成上下文</param>
    /// <param name="items">要登记的操作、权限码与错误码</param>
    private static void ExistingPackage(StringBuilder md, CodeGenContext context, CodeGenItems items)
    {
        var module = context.ModuleName;
        var cls = context.Table.ClassName;
        md.Append("## 加入已有包 `").Append(context.Namespace).AppendLine("`").AppendLine();
        md.AppendLine("生成的代码引用了下面这些登记项，按文件合入；错误码的 `NNN` 接着包里同类错误码往后编。").AppendLine();

        // 权限码：常量与权限目录里的登记项
        md.Append("### `").Append(module).AppendLine("Permissions.cs`").AppendLine();
        Code(md, "csharp", [.. items.Permissions.Select(static p => $"public const string {p.ConstName} = \"{p.Code}\";")]);
        md.AppendLine("`All`：").AppendLine();
        Code(md, "csharp", [.. items.Permissions.Select(p => $"new({p.ConstName}, \"{CodeGenTextEscaper.CSharpString(CodeGenPhrases.Text($"perm.{p.Action}.name", "en-US", ("name", context.DisplayName)))}\", PermissionScope.Tenant{(p.Audited ? ", audited: true" : string.Empty)}, description: \"{CodeGenTextEscaper.CSharpString(CodeGenPhrases.Text($"perm.{p.Action}.description", "en-US", ("name", context.DisplayName)))}\"),")]);

        // 页面登记，菜单与路由由它派生
        md.Append("### `").Append(module).AppendLine("Pages.cs`").AppendLine();
        Code(md, "csharp", $"public static PageDescriptor {context.ResourcePascal} {{ get; }} = new(\"{context.ModuleCode}.{context.Resource}\", \"/{context.ModuleCode}/{context.Resource}\", \"{context.ModuleCode}.{context.Resource.Replace('-', '_')}.title\", \"{PageIcon}\", {PageOrder}, {module}Permissions.{context.ResourcePascal}Read);");
        md.Append("并加进 `All`：`").Append(context.ResourcePascal).AppendLine("`。").AppendLine();

        // 错误码常量：序号写成 NNN，由合入的人接着编
        md.Append("### `").Append(module).AppendLine("Errors.cs`").AppendLine();
        Code(md, "csharp", [.. items.Errors.Select(static e => $"public const string {e.ConstName} = \"{e.Code}\";")]);

        // 消息键常量：每个操作的说明与每个错误的文案
        md.Append("### `").Append(module).AppendLine("Messages.cs`").AppendLine();
        Code(md, "csharp",
        [
            .. items.Operations.Select(static o => $"public const string {o.DescriptionConst} = \"{o.Key}.description\";"),
            .. items.Errors.SelectMany(static e => e.Messages).Select(static m => $"public const string {m.ConstName} = \"{m.Key}\";"),
        ]);

        // JSON 源生成要序列化的类型
        md.Append("### `").Append(module).AppendLine("JsonContext.cs`").AppendLine();
        md.AppendLine("已有的 `PageRequest`、`BatchResult` 不必重复。").AppendLine();
        Code(md, "csharp", [.. items.JsonTypes.Select(static t => $"[JsonSerializable(typeof({t}))]")]);

        // Feature 里的服务登记：勾了打印才多登记打印数据源
        md.Append("### `").Append(module).AppendLine("Feature.cs` 的 `Configure`").AppendLine();
        Code(md, "csharp", context.Can(CodeGenActions.Print)
            ? [$"context.Services.AddScoped<{cls}Queries>();", $"context.Services.AddPrintDataSource({cls}PrintDataSource.Definition);"]
            : [$"context.Services.AddScoped<{cls}Queries>();"]);

        // 枚举或关联实体在别的包里时，工程要引用那些包
        if (context.ReferencedPackages.Count > 0)
        {
            md.Append("### `").Append(context.Namespace).AppendLine(".csproj`").AppendLine();
            Code(md, "xml", [.. context.ReferencedPackages.Select(static p => $"<ProjectReference Include=\"../{p}/{p}.csproj\" />")]);
        }

        // 前端文案每个区域一段，只生成后端时没有
        if (context.Table.Scope != CodeGenScope.BackendOnly)
        {
            foreach (var locale in CodeGenPhrases.Locales)
            {
                md.Append("### `frontend/src/modules/").Append(context.ModuleCode).Append("/locales/").Append(locale).Append(".ts` 的 `").Append(context.ModuleCode).AppendLine("` 对象里").AppendLine();
                Code(md, "ts", CodeGenFrontendLocalization.Block(context, locale));
            }
        }

        // 后端消息目录每个区域一段
        foreach (var locale in CodeGenPhrases.Locales)
        {
            md.Append("### `Localization/").Append(locale).AppendLine(".json`").AppendLine();
            Code(md, "json", [.. CodeGenLocalization.Entries(context, items, locale, includeGroup: false).Select(static e => $"\"{e.Key}\": \"{System.Text.Json.JsonEncodedText.Encode(e.Value, System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping)}\",")]);
        }
    }

    /// <summary>
    /// 写一个围栏代码块
    /// </summary>
    /// <param name="md">片段正文，往后追加</param>
    /// <param name="language">代码块的语言</param>
    /// <param name="lines">代码，逐行写出</param>
    private static void Code(StringBuilder md, string language, params string[] lines)
    {
        md.Append("```").AppendLine(language);
        foreach (var line in lines)
        {
            md.AppendLine(line);
        }

        md.AppendLine("```").AppendLine();
    }
}
