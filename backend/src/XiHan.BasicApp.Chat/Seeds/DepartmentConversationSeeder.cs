// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using XiHan.BasicApp.Chat.Domain.Entities;
using XiHan.BasicApp.Chat.Domain.Services;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.MultiTenancy;
using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.Runtime.MultiTenancy;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.MultiTenancy.Abstractions;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Chat.Seeds;

/// <summary>
/// 把已有部门群的名称与群主对齐到部门
/// </summary>
/// <remarks>
/// 号段 600 + 模块偏移 30。平时靠部门与归属的变更事件同步；聊天模块关着的那段时间没有人订阅，期间换过的负责人由它补上
/// 每次都对齐，原来就对得上的不写。逐个租户各开一次调用：停用、到期的租户跳过（没人在聊，启用后打开部门群时再对齐），独立库连不上的只记日志，都接着下一个，不拦住后面的种子与启动
/// </remarks>
/// <param name="runner">按租户发起调用的运行器</param>
/// <param name="sides">要遍历的各侧</param>
/// <param name="logger">日志</param>
public sealed partial class DepartmentConversationSeeder(ITenantScopeRunner runner, TenantSides sides, ILogger<DepartmentConversationSeeder> logger) : ISeeder
{
    /// <inheritdoc />
    public string Name => "chat.department-conversations";

    /// <inheritdoc />
    public int Order => SeedOrders.PlatformData + (SeedOrders.ModuleOffset * 3);

    /// <inheritdoc />
    public async ValueTask<Result> SeedAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var listed = await sides.ListAsync(context.CancellationToken).ConfigureAwait(false);
        if (!listed.TryGetValue(out var all))
        {
            return listed.Error!;
        }

        // 平台没有部门，也就没有部门群
        foreach (var tenantId in all.Where(static s => s != TenantIds.Platform))
        {
            var aligned = await runner.RunAsync(tenantId, AlignAsync, context.CancellationToken).ConfigureAwait(false);
            // 停用、到期的租户进不去，不算失败
            if (aligned.IsFailure && !string.Equals(aligned.Error!.Code, MultiTenancyErrors.Disabled, StringComparison.Ordinal))
            {
                LogSkipped(logger, tenantId, aligned.Error.Code);
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// 对齐一个租户的全部部门群
    /// </summary>
    /// <param name="context">这个租户的调用上下文</param>
    /// <returns>有一个对齐不了即失败，这个租户的改动一并回滚</returns>
    private static async ValueTask<Result> AlignAsync(InvocationContext context)
    {
        var side = SideRows.SideOf(context);
        var conversationIds = await context.Services.GetRequiredService<ChatStore>().Conversations(side)
            .Where(c => c.Type == ChatConversationType.Department)
            .Select(c => c.Id)
            .ToListAsync(context.CancellationToken).ConfigureAwait(false);
        var service = context.Services.GetRequiredService<ChatConversationService>();
        foreach (var conversationId in conversationIds)
        {
            var aligned = await service.AlignDepartmentAsync(side, conversationId, context.CancellationToken).ConfigureAwait(false);
            if (aligned.IsFailure)
            {
                return aligned.Error!;
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// 记下跳过了一个租户
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="tenantId">租户</param>
    /// <param name="code">失败的错误码</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Department conversations of tenant '{TenantId}' were not aligned: {Code}.")]
    private static partial void LogSkipped(ILogger logger, string tenantId, string code);
}
