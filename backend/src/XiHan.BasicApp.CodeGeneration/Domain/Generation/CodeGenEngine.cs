// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Scriban.Syntax;
using XiHan.BasicApp.CodeGeneration.Domain.Entities;
using XiHan.BasicApp.CodeGeneration.Domain.Services;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.CodeGeneration.Domain.Generation;

/// <summary>
/// 代码生成的管线：建上下文 → 选模板 → 渲染 → 产出
/// </summary>
/// <remarks>
/// 选模板时显式给了编码就用那几个，否则取启用的通用模板与本类型的模板；按生成范围裁（分组含 backend / frontend）；沿用已有实体时不出实体
/// 一份模板渲染失败即整次失败，原因带模板编码
/// 目标是「加入已有包」时去掉包级模板（分组 <c>*-package</c>）；
/// 引擎另外拼出「新建包」的 <c>Localization/&lt;区域&gt;.json</c> 与两种目标都有的 <c>_registration/&lt;资源&gt;.md</c>；
/// 一份模板渲染出空白即不产出这个文件（按勾选的操作一份模板一个文件）
/// </remarks>
/// <param name="builder">上下文的建法</param>
/// <param name="templates">模板仓储</param>
/// <param name="operations">操作登记表（查操作 ID 是否已被占用）</param>
public sealed class CodeGenEngine(CodeGenContextBuilder builder, IRepository<SysCodeGenTemplate, Guid> templates, OperationRegistry operations)
{
    /// <summary>
    /// 实体模板（自动部分）的编码
    /// </summary>
    public const string EntityTemplate = "backend.entity";

    /// <summary>
    /// 实体模板（手写部分）的编码
    /// </summary>
    public const string EntityManualTemplate = "backend.entity.manual";

    /// <summary>
    /// 渲染出一张表的全部产物
    /// </summary>
    /// <param name="tableId">表配置 ID</param>
    /// <param name="templateCodes">指定的模板编码；为空按表的生成模式取</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>全部产物；配置不合规、没有可用的模板或有一份渲染失败即整次失败</returns>
    public async Task<Result<IReadOnlyList<CodeGenArtifact>>> RenderAsync(Guid tableId, IReadOnlyList<string>? templateCodes, CancellationToken cancellationToken)
    {
        var built = await builder.BuildAsync(tableId, cancellationToken).ConfigureAwait(false);
        if (!built.TryGetValue(out var context))
        {
            return built.Error!;
        }

        // 选模板，裁掉这次用不上的
        var table = context.Table;
        var selected = Filter(await SelectAsync(table, templateCodes, cancellationToken).ConfigureAwait(false), context);
        if (selected.Count == 0)
        {
            return Error.Validation(CodeGenerationErrors.NoTemplates, CodeGenerationMessages.GenerateNoTemplates);
        }

        // 逐份渲染，有一份失败就整次失败，渲染为空白的不产出文件
        var items = CodeGenItems.Of(context);
        var model = CodeGenRenderer.Model(context, items);
        var artifacts = new List<CodeGenArtifact>();
        foreach (var template in selected)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var error = RenderOne(template, model, table, out var artifact);
            if (error is not null)
            {
                return error;
            }

            if (artifact is not null)
            {
                artifacts.Add(artifact);
            }
        }

        // 新建包的后端文案由引擎拼，只首次写：之后由人改
        var backend = table.Scope != CodeGenScope.FrontendOnly;
        if (backend && table.Target == CodeGenTarget.NewPackage)
        {
            artifacts.AddRange(CodeGenPhrases.Locales.Select(locale => new CodeGenArtifact(
                CodeGenSide.Backend,
                $"src/{context.Namespace}/Localization/{locale}.json",
                CodeGenLocalization.Json(CodeGenLocalization.Entries(context, items, locale, includeGroup: true)),
                TemplateCode: null,
                CodeGenWriteMode.WriteOnce)));
        }

        // 新建包的前端文案也由引擎拼（同后端的 Localization），加入已有包写进登记片段
        if (table.Scope != CodeGenScope.BackendOnly && table.Target == CodeGenTarget.NewPackage)
        {
            artifacts.AddRange(CodeGenPhrases.Locales.Select(locale => new CodeGenArtifact(
                CodeGenSide.Frontend,
                $"src/modules/{context.ModuleCode}/locales/{locale}.ts",
                CodeGenFrontendLocalization.File(context, locale),
                TemplateCode: null,
                CodeGenWriteMode.WriteOnce)));
        }

        // 最后附登记片段，操作 ID 已被别的包占用的在里面告警
        var taken = items.Operations.Select(static o => o.Id).Where(id => operations.Find(id).HasValue).ToList();
        artifacts.Add(new CodeGenArtifact(CodeGenSide.Registration, CodeGenRegistration.PathOf(context), CodeGenRegistration.Build(context, items, taken), TemplateCode: null, CodeGenWriteMode.AlwaysOverwrite));
        return artifacts;
    }

    /// <summary>
    /// 裁掉这次用不上的模板
    /// </summary>
    /// <param name="candidates">选出的模板</param>
    /// <param name="context">生成上下文</param>
    /// <returns>要渲染的模板，顺序不变</returns>
    private static List<SysCodeGenTemplate> Filter(IEnumerable<SysCodeGenTemplate> candidates, CodeGenContext context)
        => [.. candidates.Where(t => context.Table.Scope switch
            {
                CodeGenScope.BackendOnly => IsBackend(t.TemplateGroup),
                CodeGenScope.FrontendOnly => IsFrontend(t.TemplateGroup),
                _ => true,
            })
            // 加入已有包时不要包级模板（分组以 -package 结尾）
            .Where(t => context.Table.Target == CodeGenTarget.NewPackage || t.TemplateGroup?.EndsWith("-package", StringComparison.OrdinalIgnoreCase) != true)
            // 沿用已有实体时不出实体，否则与它重复定义
            .Where(t => context.ExistingEntity is null || t.TemplateCode is not (EntityTemplate or EntityManualTemplate))];

    /// <summary>
    /// 模板分组是否属于后端
    /// </summary>
    /// <param name="group">模板分组</param>
    /// <returns>分组含 <c>backend</c> 为真</returns>
    private static bool IsBackend(string? group) => group?.Contains("backend", StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>
    /// 模板分组是否属于前端
    /// </summary>
    /// <param name="group">模板分组</param>
    /// <returns>分组含 <c>frontend</c> 为真</returns>
    private static bool IsFrontend(string? group) => group?.Contains("frontend", StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>
    /// 渲染一份模板
    /// </summary>
    /// <param name="template">模板</param>
    /// <param name="model">渲染用的变量</param>
    /// <param name="table">表配置，模板没给文件名时用它的类名</param>
    /// <param name="artifact">产物，出错或渲染为空白时为空</param>
    /// <returns>渲染出错或路径不合规的错误，没出错为空</returns>
    private static Error? RenderOne(SysCodeGenTemplate template, Scriban.Runtime.ScriptObject model, SysCodeGenTable table, out CodeGenArtifact? artifact)
    {
        artifact = null;
        string content;
        string fileName;
        string directory;
        try
        {
            content = CodeGenRenderer.Render(template.TemplateContent, model);
            // 没勾选对应的操作时模板渲染为空白，这个文件就不要
            if (string.IsNullOrWhiteSpace(content))
            {
                return null;
            }

            // 文件名与目录也是模板，用同一套变量渲染
            fileName = string.IsNullOrWhiteSpace(template.FileNameExpression) ? string.Empty : CodeGenRenderer.Render(template.FileNameExpression, model).Trim();
            directory = string.IsNullOrWhiteSpace(template.FilePathExpression) ? string.Empty : CodeGenRenderer.Render(template.FilePathExpression, model).Trim().Replace('\\', '/').Trim('/');
        }
        // 前两种是过滤器查出的配置问题（可能被 Scriban 包了一层），自带消息；第三种是模板本身的错，报出模板编码与原因
        catch (CodeGenRenderException exception)
        {
            return Error.Validation(CodeGenerationErrors.GenerationInvalid, exception.MessageKey, MessageArguments.Of([.. exception.Arguments]));
        }
        catch (ScriptRuntimeException exception) when (exception.InnerException is CodeGenRenderException inner)
        {
            return Error.Validation(CodeGenerationErrors.GenerationInvalid, inner.MessageKey, MessageArguments.Of([.. inner.Arguments]));
        }
        catch (Exception exception) when (exception is ScriptRuntimeException or InvalidOperationException)
        {
            return Error.Validation(CodeGenerationErrors.TemplateRenderFailed, CodeGenerationMessages.GenerateRenderFailed, MessageArguments.Of(("template", template.TemplateCode), ("reason", exception.Message)));
        }

        // 文件名没给按类名 + 扩展名
        if (fileName.Length == 0)
        {
            var extension = CodeGenDataSourceService.Trimmed(template.FileExtension) ?? ".cs";
            fileName = table.ClassName + (extension.StartsWith('.') ? extension : "." + extension);
        }

        var path = directory.Length == 0 ? fileName : $"{directory}/{fileName}";
        // 路径由模板拼出，写进项目之前先确认没有越出根目录
        if (!IsSafe(path))
        {
            return Error.Validation(CodeGenerationErrors.TemplateRenderFailed, CodeGenerationMessages.GeneratePathInvalid, MessageArguments.Of(("template", template.TemplateCode), ("path", path)));
        }

        // 分组两边都不属于的当登记片段，只进产物包
        var side = IsBackend(template.TemplateGroup) ? CodeGenSide.Backend : IsFrontend(template.TemplateGroup) ? CodeGenSide.Frontend : CodeGenSide.Registration;
        artifact = new CodeGenArtifact(side, path, content, template.TemplateCode, template.WriteMode);
        return null;
    }

    /// <summary>
    /// 产物路径是否安全
    /// </summary>
    /// <remarks>
    /// 只能落在那一侧的根目录之下：相对路径、不带盘符与 <c>..</c>
    /// </remarks>
    /// <param name="path">相对路径（正斜杠）</param>
    /// <returns>安全为真</returns>
    private static bool IsSafe(string path)
        => !Path.IsPathRooted(path)
            && !path.Contains(':', StringComparison.Ordinal)
            // 每一段都要有内容，不能是当前目录或上级目录
            && path.Split('/').All(static segment => segment.Length > 0 && segment is not ("." or ".."))
            && path.IndexOfAny(Path.GetInvalidPathChars()) < 0;

    /// <summary>
    /// 取这次要用的模板
    /// </summary>
    /// <param name="table">表配置</param>
    /// <param name="codes">指定的模板编码，为空按表的生成模式取</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>模板，按排序号再按编码</returns>
    private async Task<IReadOnlyList<SysCodeGenTemplate>> SelectAsync(SysCodeGenTable table, IReadOnlyList<string>? codes, CancellationToken cancellationToken)
    {
        // 指定了编码就只用那几份，不看启停与生成模式
        if (codes is { Count: > 0 })
        {
            var wanted = codes.Select(static c => c.Trim()).ToList();
            var chosen = await templates.ListAsync(EntityQuery.All<SysCodeGenTemplate>().Where(new Specification<SysCodeGenTemplate>(t => wanted.Contains(t.TemplateCode))), cancellationToken).ConfigureAwait(false);
            return [.. chosen.OrderBy(static t => t.Order).ThenBy(static t => t.TemplateCode, StringComparer.Ordinal)];
        }

        // 没指定：取启用的通用模板与这种生成模式的模板
        var type = table.TemplateType;
        var enabled = await templates.ListAsync(
            EntityQuery.All<SysCodeGenTemplate>().Where(new Specification<SysCodeGenTemplate>(t => t.Status == CodeGenStatus.Active && (t.TemplateType == CodeGenTemplateType.Universal || t.TemplateType == type))),
            cancellationToken).ConfigureAwait(false);
        return [.. enabled.OrderBy(static t => t.Order).ThenBy(static t => t.TemplateCode, StringComparer.Ordinal)];
    }
}
