// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.Hosting;
using XiHan.BasicApp.CodeGeneration.Domain.Entities;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.CodeGeneration.Domain.Generation;

/// <summary>
/// 写进项目的结果
/// </summary>
/// <param name="Written">写了几个文件</param>
/// <param name="Skipped">跳过的只首次写的文件（已存在）</param>
/// <param name="Roots">写到的根目录</param>
public sealed record CodeGenWriteResult(int Written, IReadOnlyList<string> Skipped, IReadOnlyList<string> Roots);

/// <summary>
/// 把产物写进项目
/// </summary>
/// <remarks>
/// 只在 Development 且打开 <c>BasicApp:CodeGeneration:EnableGenerateToProject</c> 时可用（方案 C1）；位置按配置的前后端根目录，不接受表配置给的任意路径；
/// 全部产物定好位置、都落在所属根目录之内才动磁盘，有一项不合即整体拒绝；每次覆盖的直接覆盖，只首次写的已存在即跳过；
/// 只首次写的文件已在、对应的生成部分却没有，说明是项目里原有的手写代码，整体拒绝（否则重复定义编译不过）
/// 产物路径相对前后端根目录；「加入已有包」要求包已在 <c>src/&lt;命名空间&gt;</c>；登记片段写在那一侧根目录的 <c>_registration/</c>
/// </remarks>
/// <param name="options">代码生成的选项</param>
/// <param name="environment">宿主环境</param>
public sealed class CodeGenProjectWriter(CodeGenerationOptions options, IHostEnvironment environment)
{
    private const string ManualSuffix = ".manual";
    private const string BackendKey = CodeGenerationOptions.Section + ":" + nameof(CodeGenerationOptions.BackendRootPath);
    private const string FrontendKey = CodeGenerationOptions.Section + ":" + nameof(CodeGenerationOptions.FrontendRootPath);

    /// <summary>
    /// 写进项目
    /// </summary>
    /// <param name="table">表配置</param>
    /// <param name="ns">包的命名空间</param>
    /// <param name="artifacts">产物</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>写了几个、跳过哪些、写到哪里；开关没开或有一处位置不合时为失败，磁盘不动</returns>
    public async Task<Result<CodeGenWriteResult>> WriteAsync(SysCodeGenTable table, string ns, IReadOnlyList<CodeGenArtifact> artifacts, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(artifacts);
        // 只在开发环境且打开了开关才能写，别的环境改用打包下载
        if (!environment.IsDevelopment() || !options.EnableGenerateToProject)
        {
            return Rejected(CodeGenerationMessages.ProjectDisabled);
        }

        string? backend = null;
        string? frontend = null;
        // 先定两侧的根目录，用得到哪一侧才要求配哪一侧；登记片段跟后端走，只生成前端时跟前端走
        if (artifacts.Any(static a => a.Side == CodeGenSide.Backend) || (artifacts.Any(static a => a.Side == CodeGenSide.Registration) && table.Scope != CodeGenScope.FrontendOnly))
        {
            var resolved = Root(options.BackendRootPath, BackendKey, static root => Directory.Exists(Path.Combine(root, "src")), CodeGenerationMessages.ProjectBackendRootInvalid);
            if (!resolved.TryGetValue(out backend))
            {
                return resolved.Error!;
            }

            // 加入已有包：包的工程得先在，否则写出的文件没有工程收
            var project = Path.Combine(backend, "src", ns, ns + ".csproj");
            if (table.Target == CodeGenTarget.ExistingPackage && !File.Exists(project))
            {
                return Rejected(CodeGenerationMessages.ProjectPackageMissing, ("project", ns), ("path", project));
            }
        }

        if (artifacts.Any(static a => a.Side == CodeGenSide.Frontend) || (artifacts.Any(static a => a.Side == CodeGenSide.Registration) && table.Scope == CodeGenScope.FrontendOnly))
        {
            var resolved = Root(options.FrontendRootPath, FrontendKey, static root => File.Exists(Path.Combine(root, "package.json")), CodeGenerationMessages.ProjectFrontendRootInvalid);
            if (!resolved.TryGetValue(out frontend))
            {
                return resolved.Error!;
            }
        }

        // 全部产物先定好位置、不动磁盘：有一个落到根目录外面就整体拒绝
        var plans = new List<(CodeGenArtifact Artifact, string Relative, string FullPath)>(artifacts.Count);
        foreach (var artifact in artifacts)
        {
            var root = artifact.Side switch
            {
                CodeGenSide.Backend => backend!,
                CodeGenSide.Frontend => frontend!,
                _ => backend ?? frontend!,
            };
            var relative = artifact.Side == CodeGenSide.Registration ? artifact.RelativePath : artifact.RelativePath.Replace('\\', '/');
            var full = Path.GetFullPath(Path.Combine(root, relative));
            if (!IsWithin(root, full))
            {
                return Rejected(CodeGenerationMessages.ProjectPathOutside, ("path", relative));
            }

            plans.Add((artifact, relative, full));
        }

        // 目标位置有项目里原有的手写文件也整体拒绝，写下去会重复定义
        var foreign = ForeignManual(plans);
        if (foreign is not null)
        {
            return foreign;
        }

        var written = 0;
        var skipped = new List<string>();
        // 位置都合规才开始写：只首次写的已存在就跳过，其余直接覆盖
        foreach (var (artifact, relative, full) in plans)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (artifact.WriteMode == CodeGenWriteMode.WriteOnce && File.Exists(full))
            {
                skipped.Add(relative);
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            await File.WriteAllTextAsync(full, artifact.Content, cancellationToken).ConfigureAwait(false);
            written++;
        }

        return new CodeGenWriteResult(written, skipped, [.. new[] { backend, frontend }.OfType<string>()]);
    }

    /// <summary>
    /// 写进项目被拒绝
    /// </summary>
    /// <param name="message">消息键</param>
    /// <param name="arguments">消息的参数</param>
    /// <returns>校验类错误；错误码固定，具体原因看消息</returns>
    private static Error Rejected(string message, params (string Name, object? Value)[] arguments)
        => Error.Validation(CodeGenerationErrors.ProjectWriteRejected, message, MessageArguments.Of(arguments));

    /// <summary>
    /// 核对并展开配置的根目录
    /// </summary>
    /// <remarks>
    /// 相对路径按宿主的内容根目录展开；目录要已存在，且像那一侧的根目录
    /// </remarks>
    /// <param name="configured">配置的路径，没配为空</param>
    /// <param name="key">配置键，报错时指明该配哪一项</param>
    /// <param name="looksRight">像不像那一侧的根目录（后端要有 <c>src</c>，前端要有 <c>package.json</c>）</param>
    /// <param name="invalid">路径不对时的消息键</param>
    /// <returns>展开后的绝对路径；没配、写法不合法、不存在或不像根目录为失败</returns>
    private Result<string> Root(string? configured, string key, Func<string, bool> looksRight, string invalid)
    {
        if (string.IsNullOrWhiteSpace(configured))
        {
            return Rejected(CodeGenerationMessages.ProjectRootMissing, ("key", key));
        }

        string root;
        try
        {
            root = Path.GetFullPath(configured.Trim(), environment.ContentRootPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            // 路径写法本身不合法，同样报成配置不对
            return Rejected(invalid, ("key", key), ("path", configured));
        }

        // 目录要在、还要像那一侧的根目录，免得配错路径写到别处去
        if (!Directory.Exists(root) || !looksRight(root))
        {
            return Rejected(invalid, ("key", key), ("path", root));
        }

        return root;
    }

    /// <summary>
    /// 找出会与产物冲突的原有手写文件
    /// </summary>
    /// <remarks>
    /// 只首次写的文件已在、对应的生成部分（模板编码去掉 <c>.manual</c>）却没有，说明它不是生成出来的，是项目里原有的
    /// </remarks>
    /// <param name="plans">全部产物与它们的落点</param>
    /// <returns>有冲突为拒绝的错误，没有为空</returns>
    private static Error? ForeignManual(IReadOnlyList<(CodeGenArtifact Artifact, string Relative, string FullPath)> plans)
    {
        foreach (var (artifact, relative, full) in plans)
        {
            // 只看已经在磁盘上的手写部分，其余不会撞上
            if (artifact.WriteMode != CodeGenWriteMode.WriteOnce || artifact.TemplateCode?.EndsWith(ManualSuffix, StringComparison.Ordinal) != true || !File.Exists(full))
            {
                continue;
            }

            var generatedCode = artifact.TemplateCode[..^ManualSuffix.Length];
            // 对应的生成部分这次要写、磁盘上却还没有：写下去就与原有的手写文件重复定义
            var generated = plans.FirstOrDefault(p => p.Artifact.TemplateCode == generatedCode);
            if (generated.Artifact is not null && !File.Exists(generated.FullPath))
            {
                return Rejected(CodeGenerationMessages.ProjectForeignManual, ("path", relative), ("generated", generated.Relative));
            }
        }

        return null;
    }

    /// <summary>
    /// 路径是否在根目录之内
    /// </summary>
    /// <remarks>
    /// 补上分隔符再比前缀，免得 <c>backend2</c> 被当成在 <c>backend</c> 里
    /// </remarks>
    /// <param name="root">根目录</param>
    /// <param name="candidate">已展开的绝对路径</param>
    /// <returns>在根目录之内为真</returns>
    private static bool IsWithin(string root, string candidate)
        => candidate.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
}
