// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.AI.Domain.Entities;
using XiHan.BasicApp.AI.Domain.Services;
using XiHan.BasicApp.AI.Queries;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.Framework.AI.Mcp;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.AI.Operations.McpServers;

/// <summary>
/// 外部 MCP 服务列表
/// </summary>
/// <remarks>
/// <c>POST /api/mcp-servers:list</c>。筛选与排序见 <see cref="AiMcpServerQueries"/>
/// </remarks>
/// <param name="queries">外部 MCP 服务查询</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Permission = AIPermissions.McpServersRead)]
public sealed class ListMcpServers(AiMcpServerQueries queries) : IOperation<PageRequest, PageResult<McpServerResponse>>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "mcp-servers.list";

    /// <inheritdoc />
    public ValueTask<Result<PageResult<McpServerResponse>>> HandleAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        return queries.ListAsync(request, context);
    }
}

/// <summary>
/// 外部 MCP 服务详情
/// </summary>
/// <remarks>
/// <c>GET /api/mcp-servers/{id}</c>。密钥不回显
/// </remarks>
/// <param name="service">外部 MCP 服务规则</param>
/// <param name="queries">外部 MCP 服务查询</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Permission = AIPermissions.McpServersRead)]
public sealed class GetMcpServer(AiMcpServerService service, AiMcpServerQueries queries) : IOperation<McpServerIdRequest, McpServerResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "mcp-servers.get";

    /// <inheritdoc />
    public async ValueTask<Result<McpServerResponse>> HandleAsync(McpServerIdRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var found = await service.FindAsync(request.Id, context.CancellationToken).ConfigureAwait(false);
        return found.TryGetValue(out var server) ? await queries.ProjectAsync(server, context).ConfigureAwait(false) : found.Error!;
    }
}

/// <summary>
/// 新建外部 MCP 服务
/// </summary>
/// <remarks>
/// <c>POST /api/mcp-servers</c>。编码已被占用 <c>AI_CONFLICT_108</c>（并发重复由部分唯一索引兜住）；选了要密钥却没填 <c>AI_VALIDATION_108</c>；密钥加密存储。建好之后要拉取工具、逐个放行，助手才能勾选
/// </remarks>
/// <param name="servers">外部 MCP 服务仓储</param>
/// <param name="service">外部 MCP 服务规则</param>
/// <param name="ids">标识生成器</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Permission = AIPermissions.McpServersCreate)]
public sealed class CreateMcpServer(IRepository<SysAiMcpServer, Guid> servers, AiMcpServerService service, IIdGenerator<Guid> ids) : IOperation<CreateMcpServerRequest, McpServerResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "mcp-servers.create";

    /// <inheritdoc />
    public async ValueTask<Result<McpServerResponse>> HandleAsync(CreateMcpServerRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var needsSecret = request.Authentication != McpAuthentication.None;
        if (needsSecret && string.IsNullOrWhiteSpace(request.Secret))
        {
            return Error.Validation(AIErrors.McpSecretMissing, AIMessages.McpSecretMissing);
        }

        // 先查一遍占用，给出说得清的错误；两个请求同时建同一编码由唯一索引兜住
        if (await service.CodeTakenAsync(request.Code, context.CancellationToken).ConfigureAwait(false))
        {
            return Error.Conflict(AIErrors.McpServerCodeTaken, AIMessages.McpServerCodeTaken, MessageArguments.Of(("code", request.Code)));
        }

        var server = new SysAiMcpServer
        {
            Id = ids.NewId(),
            Code = request.Code,
            Name = request.Name.Trim(),
            Endpoint = request.Endpoint.Trim(),
            Authentication = request.Authentication,
            ParameterName = McpServerFields.ParameterNameOf(request.Authentication, request.ParameterName),
            // 说了不需要密钥，填了的也不存
            Secret = needsSecret ? service.Protect(request.Secret) : null,
            TimeoutSeconds = request.TimeoutSeconds,
            AllowTenants = request.AllowTenants,
            Status = request.Status,
            Order = request.Order,
            Remark = Texts.Trimmed(request.Remark),
        };
        var added = await servers.AddAsync(server, context.CancellationToken).ConfigureAwait(false);
        return added.IsSuccess ? McpServerResponse.From(server, default) : added.Error!;
    }
}

/// <summary>
/// 修改外部 MCP 服务
/// </summary>
/// <remarks>
/// <c>PUT /api/mcp-servers/{id}</c>。编码不可改；密钥留空即保留；交回的并发戳与当前的不同即冲突
/// 改了地址却没重新填密钥 <c>AI_VALIDATION_107</c>，改了地址之后它的工具全部退回未放行；选了要密钥却没有 <c>AI_VALIDATION_108</c>
/// </remarks>
/// <param name="servers">外部 MCP 服务仓储</param>
/// <param name="service">外部 MCP 服务规则</param>
/// <param name="queries">外部 MCP 服务查询</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Permission = AIPermissions.McpServersUpdate)]
public sealed class UpdateMcpServer(IRepository<SysAiMcpServer, Guid> servers, AiMcpServerService service, AiMcpServerQueries queries) : IOperation<UpdateMcpServerRequest, McpServerResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "mcp-servers.update";

    /// <inheritdoc />
    public async ValueTask<Result<McpServerResponse>> HandleAsync(UpdateMcpServerRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var found = await service.FindAsync(request.Id, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var server))
        {
            return found.Error!;
        }

        var endpoint = request.Endpoint.Trim();
        var moved = !string.Equals(server.Endpoint, endpoint, StringComparison.Ordinal);
        // 改成不需要密钥的，原来的不留；填了新的就换；没填的沿用原来的
        string? secret = null;
        if (request.Authentication != McpAuthentication.None)
        {
            secret = service.Protect(request.Secret) ?? server.Secret;
            if (secret is null)
            {
                return Error.Validation(AIErrors.McpSecretMissing, AIMessages.McpSecretMissing);
            }

            // 原来的密钥不能跟着改过的地址走：只有改配置权限的人也能把它发到自己的服务器
            if (moved && string.IsNullOrWhiteSpace(request.Secret))
            {
                return Error.Validation(AIErrors.ProviderSecretRequired, AIMessages.ProviderSecretRequired);
            }
        }

        // 带上读到的并发戳：与当前行不同即由仓储报冲突
        server.ConcurrencyStamp = request.ConcurrencyStamp;
        server.Name = request.Name.Trim();
        server.Endpoint = endpoint;
        server.Authentication = request.Authentication;
        server.ParameterName = McpServerFields.ParameterNameOf(request.Authentication, request.ParameterName);
        server.Secret = secret;
        server.TimeoutSeconds = request.TimeoutSeconds;
        server.AllowTenants = request.AllowTenants;
        server.Order = request.Order;
        server.Remark = Texts.Trimmed(request.Remark);
        // 换了地址，库里的工具清单就不是对方现在的了
        server.SyncedAt = moved ? null : server.SyncedAt;
        var updated = await servers.UpdateAsync(server, context.CancellationToken).ConfigureAwait(false);
        if (updated.IsFailure)
        {
            return updated.Error!;
        }

        // 新地址可能是另一个系统，工具要重新看过再放行
        if (moved)
        {
            var withdrawn = await service.WithdrawAsync(server.Id, context.CancellationToken).ConfigureAwait(false);
            if (withdrawn.IsFailure)
            {
                return withdrawn.Error!;
            }
        }

        return await queries.ProjectAsync(server, context).ConfigureAwait(false);
    }
}

/// <summary>
/// 启用或停用外部 MCP 服务
/// </summary>
/// <remarks>
/// <c>POST /api/mcp-servers/{id}:set-status</c>。交回的并发戳与当前的不同即冲突；给了备注即替换备注
/// 停用之后助手的下一次回复不再带它的工具，回复照常
/// </remarks>
/// <param name="servers">外部 MCP 服务仓储</param>
/// <param name="service">外部 MCP 服务规则</param>
/// <param name="queries">外部 MCP 服务查询</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Permission = AIPermissions.McpServersUpdate)]
public sealed class SetMcpServerStatus(IRepository<SysAiMcpServer, Guid> servers, AiMcpServerService service, AiMcpServerQueries queries) : IOperation<SetMcpServerStatusRequest, McpServerResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "mcp-servers.set-status";

    /// <inheritdoc />
    public async ValueTask<Result<McpServerResponse>> HandleAsync(SetMcpServerStatusRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var found = await service.FindAsync(request.Id, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var server))
        {
            return found.Error!;
        }

        // 带上读到的并发戳：与当前行不同即由仓储报冲突
        server.ConcurrencyStamp = request.ConcurrencyStamp;
        server.Status = request.Status;
        // 备注没给就保留原来的
        server.Remark = Texts.Trimmed(request.Remark) ?? server.Remark;
        var updated = await servers.UpdateAsync(server, context.CancellationToken).ConfigureAwait(false);
        return updated.IsSuccess ? await queries.ProjectAsync(server, context).ConfigureAwait(false) : updated.Error!;
    }
}

/// <summary>
/// 批量删除外部 MCP 服务
/// </summary>
/// <remarks>
/// <c>DELETE /api/mcp-servers?ids=...</c>。逐项：不存在 <c>AI_NOTFOUND_105</c>，工具还被助手勾选着 <c>AI_CONFLICT_109</c>。它的工具一起删掉；软删除，同编码可以重建
/// </remarks>
/// <param name="servers">外部 MCP 服务仓储</param>
/// <param name="service">外部 MCP 服务规则</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Permission = AIPermissions.McpServersDelete)]
public sealed class DeleteMcpServers(IRepository<SysAiMcpServer, Guid> servers, AiMcpServerService service) : IOperation<McpServerIdsRequest, BatchResult>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "mcp-servers.delete";

    /// <inheritdoc />
    public async ValueTask<Result<BatchResult>> HandleAsync(McpServerIdsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var found = (await servers.FindManyAsync(request.Ids, context.CancellationToken).ConfigureAwait(false)).ToDictionary(static s => s.Id);
        var inUse = await service.FindInUseAsync(found.Values.Select(static s => s.Code).ToList(), context.CancellationToken).ConfigureAwait(false);
        var succeeded = new List<Guid>();
        var failed = new List<BatchFailure>();
        // 逐项删除：找不到的与在用的记进失败，不影响其余；写库出错才让整个调用失败，已删的一并回滚
        foreach (var id in request.Ids.Distinct())
        {
            if (!found.TryGetValue(id, out var server))
            {
                failed.Add(new BatchFailure(id, AIErrors.McpServerNotFound, AIMessages.McpServerNotFound.L(("id", id))));
                continue;
            }

            if (inUse.Contains(server.Code))
            {
                failed.Add(new BatchFailure(id, AIErrors.McpServerInUse, AIMessages.McpServerInUse.L(("code", server.Code))));
                continue;
            }

            // 工具跟着服务一起删，同编码重建时名字才不会撞上
            var cleared = await service.RemoveToolsAsync(id, context.CancellationToken).ConfigureAwait(false);
            if (cleared.IsFailure)
            {
                return cleared.Error!;
            }

            var removed = await servers.RemoveAsync(server, context.CancellationToken).ConfigureAwait(false);
            if (removed.IsFailure)
            {
                return removed.Error!;
            }

            succeeded.Add(id);
        }

        return new BatchResult(succeeded, failed);
    }
}

/// <summary>
/// 测试外部 MCP 服务的连接
/// </summary>
/// <remarks>
/// <c>POST /api/mcp-servers/{id}:test</c>。按库里的配置连上对方并读一遍工具清单（停用的也能测），不落库；不通不是失败的调用，原因写在结果里
/// 密钥解不开即 <c>AI_UNAVAILABLE_105</c>
/// </remarks>
/// <param name="service">外部 MCP 服务规则</param>
/// <param name="connector">连接器</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Permission = AIPermissions.McpServersExecute)]
public sealed class TestMcpServer(AiMcpServerService service, McpConnector connector) : IOperation<McpServerIdRequest, McpServerTestResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "mcp-servers.test";

    /// <inheritdoc />
    public async ValueTask<Result<McpServerTestResponse>> HandleAsync(McpServerIdRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var found = await service.FindAsync(request.Id, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var server))
        {
            return found.Error!;
        }

        var resolved = service.EndpointOf(server);
        if (!resolved.TryGetValue(out var endpoint))
        {
            return resolved.Error!;
        }

        var listing = await connector.ListToolsAsync(endpoint, context).ConfigureAwait(false);
        // 名称与版本是对方自己报的，多长都有可能
        return new McpServerTestResponse(
            listing.Tools is not null,
            listing.FailureReason,
            (long)listing.Elapsed.TotalMilliseconds,
            Texts.Trimmed(listing.ServerName, 200),
            Texts.Trimmed(listing.ServerVersion, 100),
            listing.Tools?.Count ?? 0);
    }
}

/// <summary>
/// 拉取外部 MCP 服务的工具
/// </summary>
/// <remarks>
/// <c>POST /api/mcp-servers/{id}:sync</c>。新的缺省不放行；说明、参数或只读声明变了的退回未放行；对方不再提供的删掉。停用的也能拉取
/// 不通不是失败的调用：原因写在结果里，库里的工具不动。密钥解不开即 <c>AI_UNAVAILABLE_105</c>
/// </remarks>
/// <param name="servers">外部 MCP 服务仓储</param>
/// <param name="service">外部 MCP 服务规则</param>
/// <param name="connector">连接器</param>
/// <param name="clock">时钟</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Permission = AIPermissions.McpServersExecute)]
public sealed class SyncMcpServer(IRepository<SysAiMcpServer, Guid> servers, AiMcpServerService service, McpConnector connector, TimeProvider clock) : IOperation<McpServerIdRequest, McpServerSyncResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "mcp-servers.sync";

    /// <inheritdoc />
    public async ValueTask<Result<McpServerSyncResponse>> HandleAsync(McpServerIdRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var found = await service.FindAsync(request.Id, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var server))
        {
            return found.Error!;
        }

        var resolved = service.EndpointOf(server);
        if (!resolved.TryGetValue(out var endpoint))
        {
            return resolved.Error!;
        }

        // 先连对方读完，再动库：等对方应答的时候不占着事务
        var listing = await connector.ListToolsAsync(endpoint, context).ConfigureAwait(false);
        // 没连上就什么都不改，免得把工具当成对方不提供了
        if (listing.Tools is not { } tools)
        {
            return new McpServerSyncResponse(false, listing.FailureReason, 0, 0, 0, 0);
        }

        // 先写服务这一行：连对方的时候别人改过它，这里就冲突，拉来的可能已经不是现在的地址
        server.SyncedAt = clock.GetUtcNow();
        var updated = await servers.UpdateAsync(server, context.CancellationToken).ConfigureAwait(false);
        if (updated.IsFailure)
        {
            return updated.Error!;
        }

        var merged = await service.MergeAsync(server, tools, context.CancellationToken).ConfigureAwait(false);
        return merged.TryGetValue(out var changes)
            ? new McpServerSyncResponse(true, null, changes.Added, changes.Changed, changes.Removed, changes.Skipped)
            : merged.Error!;
    }
}

/// <summary>
/// 新建与修改共用的取值
/// </summary>
internal static class McpServerFields
{
    /// <summary>
    /// 要存的请求头或地址参数的名字
    /// </summary>
    /// <param name="authentication">密钥放在哪</param>
    /// <param name="value">填的名字</param>
    /// <returns>去掉首尾空白的名字；不放在这两处的不存</returns>
    public static string? ParameterNameOf(McpAuthentication authentication, string? value)
        => authentication is McpAuthentication.Header or McpAuthentication.Query ? Texts.Trimmed(value) : null;
}
