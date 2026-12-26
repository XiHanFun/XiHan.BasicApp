// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using XiHan.BasicApp.AI.Domain.Entities;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Runtime.Security;
using XiHan.Framework.AI.Mcp;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;
using Result = XiHan.Framework.Primitives.Result;

namespace XiHan.BasicApp.AI.Domain.Services;

/// <summary>
/// 外部 MCP 服务与它的工具的规则
/// </summary>
/// <remarks>
/// 编码唯一、建后不可改；密钥加密存储，改了地址不能沿用；工具逐个放行，说明、参数或只读声明变了就退回未放行
/// </remarks>
/// <param name="servers">外部 MCP 服务仓储</param>
/// <param name="tools">外部工具仓储</param>
/// <param name="assistants">助手仓储</param>
/// <param name="secrets">密钥保护</param>
/// <param name="ids">标识生成器</param>
public sealed class AiMcpServerService(
    IRepository<SysAiMcpServer, Guid> servers,
    IRepository<SysAiMcpTool, Guid> tools,
    IRepository<SysAiAssistant, Guid> assistants,
    ISecretProtector secrets,
    IIdGenerator<Guid> ids)
{
    /// <summary>
    /// 密钥的加密用途
    /// </summary>
    /// <remarks>
    /// 它参与加密：改了，库里已有的密钥全都解不开
    /// </remarks>
    public const string SecretPurpose = "XiHan.BasicApp.AI.McpServerSecret";

    /// <summary>
    /// 一个服务最多收多少个工具
    /// </summary>
    public const int MaxTools = 500;

    /// <summary>
    /// 工具的参数格式最多多少个字符
    /// </summary>
    public const int MaxSchemaLength = 64 * 1024;

    /// <summary>
    /// 服务编码与工具名之间的分隔
    /// </summary>
    /// <remarks>
    /// 编码里没有下划线，自带工具的名字里没有连着的两个，据此认出外部工具
    /// </remarks>
    private const string Separator = "__";

    /// <summary>
    /// 给模型用的工具名最多多少个字符
    /// </summary>
    private const int MaxNameLength = 64;

    /// <summary>
    /// 不存在
    /// </summary>
    /// <param name="id">服务 ID</param>
    /// <returns><c>AI_NOTFOUND_105</c></returns>
    public static Error NotFound(Guid id)
        => Error.NotFound(AIErrors.McpServerNotFound, AIMessages.McpServerNotFound, MessageArguments.Of(("id", id)));

    /// <summary>
    /// 是否是能连的地址
    /// </summary>
    /// <remarks>
    /// 绝对的 http 或 https 地址，不能把用户名与密码写在里面：列表和日志会露出来
    /// </remarks>
    /// <param name="value">地址</param>
    /// <returns>能连为真</returns>
    public static bool IsEndpoint(string? value)
        => Uri.TryCreate(value?.Trim(), UriKind.Absolute, out var uri)
           && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
           && uri.UserInfo.Length == 0;

    /// <summary>
    /// 是否能把密钥放进这个名字的请求头
    /// </summary>
    /// <remarks>
    /// <c>Content-Type</c> 这类只能描述正文的头写不进请求，存下来就会不带密钥去连
    /// </remarks>
    /// <param name="name">请求头名</param>
    /// <returns>能用为真</returns>
    public static bool IsHeaderName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        using var probe = new HttpRequestMessage();
        return probe.Headers.TryAddWithoutValidation(name, "value");
    }

    /// <summary>
    /// 是否是外部工具的名字
    /// </summary>
    /// <param name="name">工具名</param>
    /// <returns>带服务编码前缀为真</returns>
    public static bool IsExternal(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return name.Contains(Separator, StringComparison.Ordinal);
    }

    /// <summary>
    /// 给模型用的工具名
    /// </summary>
    /// <remarks>
    /// 模型接口只收字母、数字、<c>_</c> 与 <c>-</c>，至多 64 个字符；对方的名字放不进去时换掉不收的字符、截短，再接上原名的摘要保证不重名
    /// </remarks>
    /// <param name="code">服务的编码</param>
    /// <param name="remoteName">对方的工具名</param>
    /// <param name="hashed">是否总是接上摘要：与别的工具只有大小写不同时用</param>
    /// <returns>工具名</returns>
    public static string ToolNameOf(string code, string remoteName, bool hashed = false)
    {
        ArgumentNullException.ThrowIfNull(code);
        ArgumentNullException.ThrowIfNull(remoteName);
        var allowed = new string(remoteName.Select(static c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' ? c : '_').ToArray());
        var name = code + Separator + allowed;
        // 原样放得下的不改，模型看到的就是对方的名字
        if (!hashed && name.Length <= MaxNameLength && string.Equals(allowed, remoteName, StringComparison.Ordinal))
        {
            return name;
        }

        var digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(remoteName)))[..8];
        return $"{Texts.Clip(name, MaxNameLength - digest.Length - 1)}_{digest}";
    }

    /// <summary>
    /// 加密密钥
    /// </summary>
    /// <param name="plaintext">明文，空白即不存</param>
    /// <returns>密文；空白为 <see langword="null"/></returns>
    public string? Protect(string? plaintext)
        => string.IsNullOrWhiteSpace(plaintext) ? null : secrets.Protect(SecretPurpose, plaintext.Trim());

    /// <summary>
    /// 解开密钥，得出连接要用的配置
    /// </summary>
    /// <param name="server">外部 MCP 服务</param>
    /// <returns>连接配置；密钥解不开即 <c>AI_UNAVAILABLE_105</c>，放不进配置的请求头即 <c>AI_VALIDATION_109</c></returns>
    public Result<McpEndpoint> EndpointOf(SysAiMcpServer server)
    {
        ArgumentNullException.ThrowIfNull(server);
        string? secret = null;
        // 解不开不当成没有密钥：那样会不带密钥就去连
        if (server.Secret is not null && !secrets.TryUnprotect(SecretPurpose, server.Secret, out secret))
        {
            return Error.Unavailable(AIErrors.McpSecretUnreadable, AIMessages.McpSecretUnreadable, MessageArguments.Of(("code", server.Code)));
        }

        // 保存时查过；库里仍有这样的名字就报出来，不抛异常让整个回复失败
        if (secret is not null && server.Authentication == McpAuthentication.Header && !IsHeaderName(server.ParameterName!))
        {
            return Error.Validation(AIErrors.McpHeaderNameInvalid, AIMessages.McpHeaderNameInvalid, MessageArguments.Of(("name", server.ParameterName)));
        }

        return new McpEndpoint(server.Code, new Uri(server.Endpoint, UriKind.Absolute))
        {
            Credential = secret is null ? null : CredentialOf(server, secret),
            Timeout = TimeSpan.FromSeconds(server.TimeoutSeconds),
        };
    }

    /// <summary>
    /// 按 ID 取服务
    /// </summary>
    /// <param name="id">服务 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>服务；不存在即 <c>AI_NOTFOUND_105</c></returns>
    public async Task<Result<SysAiMcpServer>> FindAsync(Guid id, CancellationToken cancellationToken)
        => (await servers.FindAsync(id, cancellationToken).ConfigureAwait(false)).TryGetValue(out var server) ? server : NotFound(id);

    /// <summary>
    /// 编码是否已被别的服务占用
    /// </summary>
    /// <param name="code">编码</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>占用为真</returns>
    public async Task<bool> CodeTakenAsync(string code, CancellationToken cancellationToken)
        => await servers.CountAsync(EntityQuery.All<SysAiMcpServer>().Where(new Specification<SysAiMcpServer>(s => s.Code == code)), cancellationToken).ConfigureAwait(false) > 0;

    /// <summary>
    /// 这些服务里，工具还被助手勾选着的那些
    /// </summary>
    /// <param name="codes">服务的编码</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>还在用的编码</returns>
    public async Task<IReadOnlySet<string>> FindInUseAsync(IReadOnlyCollection<string> codes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(codes);
        var rows = await assistants.ListAsync(EntityQuery.All<SysAiAssistant>().Where(new Specification<SysAiAssistant>(a => a.Tools != null)), cancellationToken).ConfigureAwait(false);
        // 工具名里有下划线，数据库的模糊匹配会把它当通配符，所以取出来比
        var names = rows.SelectMany(static a => AiAssistantService.DeserializeTools(a.Tools)).ToHashSet(StringComparer.Ordinal);
        return codes.Where(code => names.Any(name => name.StartsWith(code + Separator, StringComparison.Ordinal))).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// 一个服务的全部工具
    /// </summary>
    /// <param name="serverId">服务 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>工具</returns>
    public async Task<IReadOnlyList<SysAiMcpTool>> ToolsOfAsync(Guid serverId, CancellationToken cancellationToken)
        => await tools.ListAsync(EntityQuery.All<SysAiMcpTool>().Where(new Specification<SysAiMcpTool>(t => t.ServerId == serverId)), cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// 一个服务的工具全部退回未放行
    /// </summary>
    /// <remarks>
    /// 换了地址就可能是另一个系统，之前看过的不算数
    /// </remarks>
    /// <param name="serverId">服务 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>写库的失败</returns>
    public async Task<Result> WithdrawAsync(Guid serverId, CancellationToken cancellationToken)
    {
        var approved = (await ToolsOfAsync(serverId, cancellationToken).ConfigureAwait(false)).Where(static t => t.IsApproved).ToList();
        foreach (var tool in approved)
        {
            tool.IsApproved = false;
        }

        return FirstFailure(await tools.UpdateRangeAsync(approved, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>
    /// 删掉一个服务的工具
    /// </summary>
    /// <param name="serverId">服务 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>写库的失败</returns>
    public async Task<Result> RemoveToolsAsync(Guid serverId, CancellationToken cancellationToken)
        => FirstFailure(await tools.RemoveRangeAsync(await ToolsOfAsync(serverId, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false));

    /// <summary>
    /// 把对方现在的工具并进库里
    /// </summary>
    /// <remarks>
    /// 按对方的工具名对应：新的加进来、缺省不放行；说明、参数或只读声明变了的更新并退回未放行；没变的保持原样；对方不再提供的删掉
    /// </remarks>
    /// <param name="server">外部 MCP 服务</param>
    /// <param name="remote">对方现在的工具</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>各有多少个；写库失败即返回那个失败</returns>
    public async Task<Result<McpToolChanges>> MergeAsync(SysAiMcpServer server, IReadOnlyList<McpRemoteTool> remote, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentNullException.ThrowIfNull(remote);
        var existing = (await ToolsOfAsync(server.Id, cancellationToken).ConfigureAwait(false)).ToDictionary(static t => t.RemoteName, StringComparer.Ordinal);
        // 名字或参数格式过长的、重名的与超出数量的不收
        var accepted = remote.Where(static t => t.Name is { Length: > 0 and <= SysAiMcpTool.MaxRemoteNameLength } && t.InputSchema.GetRawText().Length <= MaxSchemaLength)
            .DistinctBy(static t => t.Name, StringComparer.Ordinal)
            .Take(MaxTools)
            .ToList();
        // 有的数据库比较名字不分大小写，占用也按不分大小写算
        var names = existing.Values.Select(static t => t.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var added = new List<SysAiMcpTool>();
        var changed = new List<SysAiMcpTool>();
        foreach (var tool in accepted)
        {
            var description = Texts.Trimmed(tool.Description, SysAiMcpTool.MaxDescriptionLength);
            if (existing.Remove(tool.Name, out var current))
            {
                // 给模型看的内容一点没变，放行保持有效
                if (string.Equals(current.Description, description, StringComparison.Ordinal) && current.IsReadOnly == tool.IsReadOnly && JsonElement.DeepEquals(JsonElement.Parse(current.InputSchema), tool.InputSchema))
                {
                    continue;
                }

                current.Description = description;
                current.InputSchema = tool.InputSchema.GetRawText();
                current.IsReadOnly = tool.IsReadOnly;
                current.IsApproved = false;
                changed.Add(current);
                continue;
            }

            var name = ToolNameOf(server.Code, tool.Name);
            // 与已有的只差大小写，接上摘要
            if (!names.Add(name))
            {
                name = ToolNameOf(server.Code, tool.Name, hashed: true);
                names.Add(name);
            }

            added.Add(new SysAiMcpTool { Id = ids.NewId(), ServerId = server.Id, Name = name, RemoteName = tool.Name, Description = description, InputSchema = tool.InputSchema.GetRawText(), IsReadOnly = tool.IsReadOnly });
        }

        // 对应过的都已经从 existing 里拿走，剩下的就是对方不再提供的；先删再加，名字不会撞上
        var removed = existing.Values.ToList();
        foreach (var write in new Func<ValueTask<IReadOnlyList<Result>>>[]
        {
            () => tools.RemoveRangeAsync(removed, cancellationToken),
            () => tools.UpdateRangeAsync(changed, cancellationToken),
            () => tools.AddRangeAsync(added, cancellationToken),
        })
        {
            var written = FirstFailure(await write().ConfigureAwait(false));
            if (written.IsFailure)
            {
                return written.Error!;
            }
        }

        return new McpToolChanges(added.Count, changed.Count, removed.Count, remote.Count - accepted.Count);
    }

    /// <summary>
    /// 密钥与它放在请求的哪里
    /// </summary>
    /// <param name="server">外部 MCP 服务</param>
    /// <param name="secret">解开的密钥</param>
    /// <returns>连接用的密钥；配置成不需要密钥的为 <see langword="null"/></returns>
    private static McpCredential? CredentialOf(SysAiMcpServer server, string secret) => server.Authentication switch
    {
        McpAuthentication.Bearer => McpCredential.Bearer(secret),
        McpAuthentication.Header => McpCredential.Header(server.ParameterName!, secret),
        McpAuthentication.Query => McpCredential.Query(server.ParameterName!, secret),
        _ => null,
    };

    /// <summary>
    /// 逐项结果里的第一个失败
    /// </summary>
    /// <param name="results">逐项结果</param>
    /// <returns>第一个失败；没有失败即成功</returns>
    private static Result FirstFailure(IReadOnlyList<Result> results)
        => results.Where(static r => r.IsFailure).DefaultIfEmpty(Result.Success()).First();
}

/// <summary>
/// 一次拉取让工具变了多少
/// </summary>
/// <param name="Added">新增的，未放行</param>
/// <param name="Changed">变了的，退回未放行</param>
/// <param name="Removed">对方不再提供而删掉的</param>
/// <param name="Skipped">没收的：重名、名字或参数格式过长、超出数量</param>
public sealed record McpToolChanges(int Added, int Changed, int Removed, int Skipped);
