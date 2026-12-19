// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using XiHan.Framework.Persistence.Abstractions.UnitOfWork;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Runtime.Persistence;

/// <summary>
/// 在管道之外、独立作用域里开一个工作单元跑仓储
/// </summary>
/// <remarks>
/// 供 Authenticate 阶段的单例（会话门禁）、后台作业，以及必须在调用失败时也落库的写入（登录失败计数）使用
/// 不经 <c>App.InvokeAsync</c>：嵌套调用会再过一遍 Tenant / Authorize 阶段，而且会随外层调用一起回滚。平台级数据不带租户
/// </remarks>
public static class StoreScope
{
    /// <summary>
    /// 只读工作单元：读完即提交（只读工作单元没有事务）
    /// </summary>
    /// <param name="scopes">作用域工厂</param>
    /// <param name="read">读取，拿到的是自建作用域的服务</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>读到的结果</returns>
    public static async Task<T> ReadAsync<T>(IServiceScopeFactory scopes, Func<IServiceProvider, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scopes);
        ArgumentNullException.ThrowIfNull(read);
        // 自建作用域与工作单元，与调用自己的事务无关
        await using var scope = scopes.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await unitOfWork.BeginAsync(new UnitOfWorkOptions { IsReadOnly = true }, cancellationToken).ConfigureAwait(false);
        try
        {
            var result = await read(scope.ServiceProvider, cancellationToken).ConfigureAwait(false);
            (await unitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false)).ThrowIfFailure();
            return result;
        }
        catch
        {
            // 还没提交就出错才回滚；回滚不跟着调用方取消
            if (unitOfWork.State == UnitOfWorkState.Active)
            {
                await unitOfWork.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
            }

            throw;
        }
    }

    /// <summary>
    /// 在独立作用域里读主库
    /// </summary>
    /// <remarks>
    /// 只读工作单元缺省读从库，这里声明 <c>ReadsPrimary</c> 钉主库，写入照样被只读保护拦下
    /// 给决定授权的读取用（会话门禁、角色指派、权限规则、访问策略等）：这些结果进缓存，读到落后的从库时，被撤销的权限要等缓存过期才失效，从库一直落后就一直不失效
    /// 没配从库时与只读读取没有差别
    /// </remarks>
    /// <typeparam name="T">结果类型</typeparam>
    /// <param name="scopes">作用域工厂</param>
    /// <param name="read">读取</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>读到的结果</returns>
    public static async Task<T> ReadPrimaryAsync<T>(IServiceScopeFactory scopes, Func<IServiceProvider, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scopes);
        ArgumentNullException.ThrowIfNull(read);
        // 与只读读取同一套步骤，只是钉主库
        await using var scope = scopes.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await unitOfWork.BeginAsync(new UnitOfWorkOptions { IsReadOnly = true, ReadsPrimary = true }, cancellationToken).ConfigureAwait(false);
        try
        {
            var result = await read(scope.ServiceProvider, cancellationToken).ConfigureAwait(false);
            (await unitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false)).ThrowIfFailure();
            return result;
        }
        catch
        {
            // 还没提交就出错才回滚；回滚不跟着调用方取消
            if (unitOfWork.State == UnitOfWorkState.Active)
            {
                await unitOfWork.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
            }

            throw;
        }
    }

    /// <summary>
    /// 在读写工作单元里执行委托
    /// </summary>
    /// <remarks>
    /// 委托返回成功即提交，返回失败或抛出即回滚
    /// </remarks>
    /// <param name="scopes">作用域工厂</param>
    /// <param name="write">写入，拿到的是自建作用域的服务；返回失败即不提交</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>委托返回的失败，或提交的结果；提交失败作为结果返回</returns>
    public static async Task<Result> WriteAsync(IServiceScopeFactory scopes, Func<IServiceProvider, CancellationToken, Task<Result>> write, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scopes);
        ArgumentNullException.ThrowIfNull(write);
        // 自建作用域与工作单元：外层调用失败回滚时，这里写的照样留着
        await using var scope = scopes.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await unitOfWork.BeginAsync(UnitOfWorkOptions.Default, cancellationToken).ConfigureAwait(false);
        try
        {
            var outcome = await write(scope.ServiceProvider, cancellationToken).ConfigureAwait(false);
            // 委托返回失败：前面写的一起撤掉，失败原样交回
            if (outcome.IsFailure)
            {
                await unitOfWork.RollbackAsync(cancellationToken).ConfigureAwait(false);
                return outcome;
            }

            return await unitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            // 还没提交就抛出才回滚；回滚不跟着调用方取消
            if (unitOfWork.State == UnitOfWorkState.Active)
            {
                await unitOfWork.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
            }

            throw;
        }
    }
}
