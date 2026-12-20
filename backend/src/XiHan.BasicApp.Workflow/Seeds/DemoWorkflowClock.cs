// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts.Forms;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Workflow.Domain.Services;
using XiHan.Framework.Primitives;
using XiHan.Framework.Workflow.Abstractions.Definitions;
using XiHan.Framework.Workflow.Abstractions.Engine;
using XiHan.Framework.Workflow.Abstractions.Tasks;

namespace XiHan.BasicApp.Workflow.Seeds;

/// <summary>
/// 演示流程的时钟：比现在早 <see cref="Ago"/>
/// </summary>
/// <remarks>
/// 种子一口气发起并办完，照真实时间写办理用时全是 0 秒，审批效率页看不出东西。引擎、待办服务、定义目录、审批记录与表单记录
/// 各按容器里的实现另建一份、只把时间源换成它，其余依赖与调用的事务仍是作用域里的那一份；异步写的抄送与代理转交照真实时间
/// </remarks>
/// <param name="context">演示租户的调用上下文</param>
internal sealed class DemoWorkflowClock(InvocationContext context) : TimeProvider
{
    private readonly TimeProvider _now = context.Services.GetRequiredService<TimeProvider>();

    /// <summary>
    /// 比现在早多久
    /// </summary>
    public TimeSpan Ago { get; set; }

    /// <inheritdoc />
    public override DateTimeOffset GetUtcNow() => _now.GetUtcNow() - Ago;

    /// <summary>
    /// 走这个时钟的引擎
    /// </summary>
    /// <returns>引擎</returns>
    public IWorkflowEngine Engine() => Rebuild<IWorkflowEngine>(this);

    /// <summary>
    /// 走这个时钟的待办服务
    /// </summary>
    /// <param name="engine">走这个时钟的引擎</param>
    /// <returns>待办服务</returns>
    public IWorkflowTaskService Tasks(IWorkflowEngine engine) => Rebuild<IWorkflowTaskService>(engine, this);

    /// <summary>
    /// 走这个时钟的定义目录
    /// </summary>
    /// <returns>定义目录</returns>
    public IWorkflowDefinitionCatalog Catalog() => Rebuild<IWorkflowDefinitionCatalog>(this);

    /// <summary>
    /// 走这个时钟的审批记录
    /// </summary>
    /// <returns>审批记录</returns>
    public WorkflowTaskRecords Records() => Rebuild<WorkflowTaskRecords>(Rows());

    /// <summary>
    /// 走这个时钟的流程表单
    /// </summary>
    /// <returns>流程表单，表单模块关着时没有表单记录</returns>
    public WorkflowForms Forms()
    {
        IFormRecords[] records = [.. context.Services.GetServices<IFormRecords>().Select(r => (IFormRecords)ActivatorUtilities.CreateInstance(context.Services, r.GetType(), Rows(), this))];
        return Rebuild<WorkflowForms>([records]);
    }

    /// <summary>
    /// 走这个时钟的按侧读写
    /// </summary>
    /// <returns>按侧读写</returns>
    private SideRows Rows() => Rebuild<SideRows>(this);

    /// <summary>
    /// 照容器里的实现另建一份
    /// </summary>
    /// <param name="arguments">换进去的依赖，其余从容器里取</param>
    /// <returns>另建的那一份</returns>
    private T Rebuild<T>(params object[] arguments)
        where T : notnull
        => (T)ActivatorUtilities.CreateInstance(context.Services, context.Services.GetRequiredService<T>().GetType(), arguments);
}
