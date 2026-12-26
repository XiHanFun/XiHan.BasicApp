// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using XiHan.BasicApp.AI.Domain.Entities;
using XiHan.BasicApp.AI.Infrastructure;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;
using XiHan.Framework.Security.Abstractions.Permissions;

namespace XiHan.BasicApp.AI.Domain.Services;

/// <summary>
/// 助手能用哪些外部工具
/// </summary>
/// <remarks>
/// 每次回复开始时查一遍：工具已放行、服务启用、租户用的服务开放给了租户、提问人有使用外部工具的权限，缺一样就不带上
/// 带不上不算失败，回复照常；停用服务、收回放行或收回权限，下一次回复就生效
/// </remarks>
/// <param name="servers">外部 MCP 服务仓储</param>
/// <param name="tools">外部工具仓储</param>
/// <param name="permissions">权限判定</param>
/// <param name="connector">连接器</param>
/// <param name="loggers">日志工厂</param>
public sealed partial class AiExternalTools(IRepository<SysAiMcpServer, Guid> servers, IRepository<SysAiMcpTool, Guid> tools, IPermissionChecker permissions, McpConnector connector, ILoggerFactory loggers)
{
    /// <summary>
    /// 备好这次回复能用的外部工具
    /// </summary>
    /// <param name="names">助手勾选的外部工具名</param>
    /// <param name="context">提问人的调用上下文</param>
    /// <returns>这次回复的外部工具，用完要断开；权限判定不了即返回那个失败</returns>
    public async Task<Result<McpToolSession>> OpenAsync(IReadOnlyList<string> names, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(context);
        // 助手没勾外部工具，不用查
        if (names.Count == 0)
        {
            return McpToolSession.Empty;
        }

        var allowed = await permissions.HasPermissionAsync(context.GetSecurity(), AIPermissions.McpToolsExecute, context.CancellationToken).ConfigureAwait(false);
        // 判定本身失败不当成没有权限
        if (!allowed.TryGetValue(out var canUse))
        {
            return allowed.Error!;
        }

        if (!canUse)
        {
            return McpToolSession.Empty;
        }

        var approved = await tools.ListAsync(EntityQuery.All<SysAiMcpTool>().Where(new Specification<SysAiMcpTool>(t => t.IsApproved && names.Contains(t.Name))), context.CancellationToken).ConfigureAwait(false);
        var functions = new List<AITool>();
        var sessions = new List<McpServerSession>();
        foreach (var group in approved.GroupBy(static t => t.ServerId))
        {
            var found = await servers.FindAsync(group.Key, context.CancellationToken).ConfigureAwait(false);
            // 停用的服务，以及没开放给租户、现在是租户在问的，它的工具都不带
            if (!found.TryGetValue(out var server) || server.Status != AiStatus.Active || !(server.AllowTenants || TenantIds.IsPlatform(SideRows.SideOf(context))))
            {
                continue;
            }

            // 密钥解不开就连不了，同样不带；记日志让管理员知道要重填
            if (!connector.EndpointOf(server).TryGetValue(out var endpoint))
            {
                LogSecretUnreadable(loggers.CreateLogger<AiExternalTools>(), server.Code);
                continue;
            }

            var session = new McpServerSession(endpoint, connector, context, loggers.CreateLogger<McpServerSession>());
            sessions.Add(session);
            functions.AddRange(group.Select(tool => new McpToolFunction(tool, session)));
        }

        // 次序固定，模型每次看到的一样
        return new McpToolSession(functions.OrderBy(static f => f.Name, StringComparer.Ordinal).ToList(), sessions);
    }

    /// <summary>
    /// 这些名字里还存在的外部工具
    /// </summary>
    /// <remarks>
    /// 只看存不存在：停用服务或收回放行之后，助手里勾着的照样能保存
    /// </remarks>
    /// <param name="names">外部工具名</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>存在的名字</returns>
    public async Task<IReadOnlySet<string>> ExistingAsync(IReadOnlyList<string> names, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(names);
        var rows = names.Count == 0 ? [] : await tools.ListAsync(EntityQuery.All<SysAiMcpTool>().Where(new Specification<SysAiMcpTool>(t => names.Contains(t.Name))), cancellationToken).ConfigureAwait(false);
        return rows.Select(static t => t.Name).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// 记一条密钥解不开
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="code">服务的编码</param>
    [LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "The secret of MCP server {Code} cannot be decrypted; its tools are left out of the reply.")]
    private static partial void LogSecretUnreadable(ILogger logger, string code);
}
