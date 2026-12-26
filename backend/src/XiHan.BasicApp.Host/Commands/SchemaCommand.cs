// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using XiHan.BasicApp.Runtime;
using XiHan.BasicApp.Runtime.Schema;
using XiHan.Framework.Hosting.CommandLine;
using XiHan.Framework.Hosting.CommandLine.Commands;
using XiHan.Framework.Hosting.CommandLine.Runtime;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Host.Commands;

/// <summary>
/// 结构升级与升级锁命令
/// </summary>
/// <remarks>
/// <c>schema upgrade</c>：执行平台库与已就绪的租户独立库比版本台账新的升级脚本、按实体建表补列，完成后输出报告；平台库失败即非零退出，
/// 只有租户独立库失败时照样输出报告（带失败的库与原因），再以失败退出
/// <c>schema plan</c>：只读预览每个库要执行的脚本、要建的表、列与索引，不执行；有读不到的租户库即非零退出
/// <c>schema release-lock [节点]</c>：不带节点名只看平台库的升级锁在谁手里，带了就释放那个节点占着的锁。锁还占着时整个站点都在维护、页面上的「释放升级锁」也打不开，只能从这里放
/// 关掉启动自动升级（<c>BasicApp:Schema:AutoUpgrade=false</c>）时由运维先跑 plan 看一眼、再跑 upgrade、再启动
/// 命令行上不启动应用（<see cref="RunBeforeStartAsync"/>）：新库上 Feature 一启动就要读写自己的表，升级与预览要排在它们之前，和正常启动同序；放锁同样不需要应用起来
/// </remarks>
public sealed class SchemaCommand : ICommand
{
    /// <summary>
    /// 命令名
    /// </summary>
    public const string CommandName = "schema";

    private const string UpgradeAction = "upgrade";
    private const string PlanAction = "plan";
    private const string ReleaseLockAction = "release-lock";

    /// <inheritdoc />
    public string Name => CommandName;

    /// <inheritdoc />
    public string DescriptionKey => HostMessages.SchemaDescription;

    /// <summary>
    /// 是不是 <c>schema upgrade</c>
    /// </summary>
    /// <param name="args">命令行参数</param>
    /// <returns>是这个动作为真</returns>
    public static bool IsUpgrade(IReadOnlyList<string> args) => IsAction(args, UpgradeAction);

    /// <summary>
    /// 是不是要在启动应用之前执行的 <c>schema</c> 动作
    /// </summary>
    /// <param name="args">命令行参数</param>
    /// <returns>是 <c>upgrade</c>、<c>plan</c> 或 <c>release-lock</c> 为真</returns>
    public static bool IsBeforeStart(IReadOnlyList<string> args) => IsAction(args, UpgradeAction) || IsAction(args, PlanAction) || IsAction(args, ReleaseLockAction);

    /// <summary>
    /// 不启动应用执行 <c>schema</c> 的一个动作
    /// </summary>
    /// <param name="args">命令行参数</param>
    /// <param name="services">宿主的服务（应用不用启动）</param>
    /// <param name="output">报告写到这里</param>
    /// <param name="error">失败写到这里</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>退出码</returns>
    public static Task<int> RunBeforeStartAsync(IReadOnlyList<string> args, IServiceProvider services, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        // 前两个参数是命令名与动作，节点名排在第三个
        if (IsAction(args, ReleaseLockAction))
        {
            return ReleaseLockBeforeStartAsync(args.ElementAtOrDefault(2), services, output, error, cancellationToken);
        }

        return IsAction(args, PlanAction)
            ? PlanBeforeStartAsync(services, output, error, cancellationToken)
            : UpgradeBeforeStartAsync(services, output, error, cancellationToken);
    }

    /// <summary>
    /// 不启动应用执行结构升级并输出报告
    /// </summary>
    /// <param name="services">宿主的服务（应用不用启动）</param>
    /// <param name="output">报告写到这里</param>
    /// <param name="error">失败写到这里</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>退出码</returns>
    public static async Task<int> UpgradeBeforeStartAsync(IServiceProvider services, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        var upgraded = await services.GetRequiredService<SchemaUpgrader>().UpgradeAsync(cancellationToken).ConfigureAwait(false);
        // 平台库失败，没有报告可给
        if (!upgraded.TryGetValue(out var report))
        {
            return await CommandLineFailure.WriteAsync(error, upgraded.Error!, services, null).ConfigureAwait(false);
        }

        // 报告总是先输出，看得到哪些库已经升好；有租户独立库失败时再以失败退出
        await output.WriteLineAsync(JsonSerializer.Serialize(report, HostJsonContext.Default.SchemaUpgradeReport)).ConfigureAwait(false);
        return report.Failures.Count == 0
            ? CommandLineExitCodes.Success
            : await CommandLineFailure.WriteAsync(error, TenantsFailed(report.Failures), services, null).ConfigureAwait(false);
    }

    /// <summary>
    /// 不启动应用输出升级预览
    /// </summary>
    /// <param name="services">宿主的服务（应用不用启动）</param>
    /// <param name="output">预览写到这里</param>
    /// <param name="error">失败写到这里</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>退出码</returns>
    public static async Task<int> PlanBeforeStartAsync(IServiceProvider services, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        var planned = await services.GetRequiredService<SchemaUpgrader>().PlanAsync(cancellationToken).ConfigureAwait(false);
        // 平台库的预览都出不来，没有结果可给
        if (!planned.TryGetValue(out var plan))
        {
            return await CommandLineFailure.WriteAsync(error, planned.Error!, services, null).ConfigureAwait(false);
        }

        // 读得到的库照样输出预览；有读不到的租户库时再以失败退出
        await output.WriteLineAsync(JsonSerializer.Serialize(plan, HostJsonContext.Default.SchemaPlanResult)).ConfigureAwait(false);
        return plan.Failures.Count == 0
            ? CommandLineExitCodes.Success
            : await CommandLineFailure.WriteAsync(error, TenantsFailed(plan.Failures), services, null).ConfigureAwait(false);
    }

    /// <summary>
    /// 不启动应用查看或释放平台库的升级锁
    /// </summary>
    /// <param name="node">占着锁的节点；为空只看不放</param>
    /// <param name="services">宿主的服务（应用不用启动）</param>
    /// <param name="output">锁的状态写到这里</param>
    /// <param name="error">失败写到这里</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>退出码；锁不在这个节点手里即失败</returns>
    public static async Task<int> ReleaseLockBeforeStartAsync(string? node, IServiceProvider services, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        var upgrader = services.GetRequiredService<SchemaUpgrader>();
        // 写了节点名才放：先看清是谁占着、确认它不在了，再点名释放
        if (!string.IsNullOrWhiteSpace(node))
        {
            var released = await upgrader.ReleaseLockAsync(SchemaUpgrader.PlatformDatabase, node, cancellationToken).ConfigureAwait(false);
            if (!released.TryGetValue(out var done))
            {
                return await CommandLineFailure.WriteAsync(error, released.Error!, services, null).ConfigureAwait(false);
            }

            // 锁已经放开或换了节点：什么都没动，按失败退出，让脚本看得出来
            if (!done)
            {
                return await CommandLineFailure.WriteAsync(error, Error.Conflict(HostErrors.SchemaLockNotHeld, HostMessages.SchemaLockNotHeld, MessageArguments.Of(("node", node))), services, null).ConfigureAwait(false);
            }
        }

        // 只看或放完之后，都输出锁此刻的状态
        var state = await upgrader.PlatformLockAsync(cancellationToken).ConfigureAwait(false);
        if (!state.TryGetValue(out var current))
        {
            return await CommandLineFailure.WriteAsync(error, state.Error!, services, null).ConfigureAwait(false);
        }

        await output.WriteLineAsync(JsonSerializer.Serialize(current, HostJsonContext.Default.SchemaLockState)).ConfigureAwait(false);
        return CommandLineExitCodes.Success;
    }

    /// <inheritdoc />
    public async ValueTask<int> ExecuteAsync(CommandContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var action = context.Arguments.Count > 0 ? context.Arguments[0] : string.Empty;
        return action switch
        {
            UpgradeAction => await UpgradeBeforeStartAsync(context.Services, context.Output, context.Error, context.CancellationToken).ConfigureAwait(false),
            PlanAction => await PlanBeforeStartAsync(context.Services, context.Output, context.Error, context.CancellationToken).ConfigureAwait(false),
            ReleaseLockAction => await ReleaseLockBeforeStartAsync(context.Arguments.ElementAtOrDefault(1), context.Services, context.Output, context.Error, context.CancellationToken).ConfigureAwait(false),
            // 没写动作或动作不认识：按用法错误退出
            _ => await CommandLineFailure.WriteAsync(
                context.Error,
                Error.Validation(HostErrors.SchemaActionUnknown, HostMessages.SchemaActionUnknown, MessageArguments.Of(("action", action))),
                context.Services,
                null,
                CommandLineExitCodes.Usage).ConfigureAwait(false),
        };
    }

    /// <summary>
    /// 命令行是不是 <c>schema</c> 的某个动作
    /// </summary>
    /// <param name="args">命令行参数</param>
    /// <param name="action">动作</param>
    /// <returns>命令名与动作都对上为真</returns>
    private static bool IsAction(IReadOnlyList<string> args, string action)
    {
        ArgumentNullException.ThrowIfNull(args);
        return args.Count > 1 && string.Equals(args[0], CommandName, StringComparison.Ordinal) && string.Equals(args[1], action, StringComparison.Ordinal);
    }

    /// <summary>
    /// 有租户独立库失败时的错误
    /// </summary>
    /// <param name="failures">失败的库与原因</param>
    /// <returns>写明失败的个数与每个库原因的错误</returns>
    private static Error TenantsFailed(IReadOnlyList<SchemaUpgradeFailure> failures)
        => Error.Literal(RuntimeErrors.TenantDatabaseFailed, $"{failures.Count} tenant database(s) failed: " + string.Join("; ", failures.Select(static f => $"{f.Database} ({f.Code}): {f.Message}")));
}
