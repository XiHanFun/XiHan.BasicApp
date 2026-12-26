// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Events;
using XiHan.BasicApp.Contracts.Pages;
using XiHan.BasicApp.Contracts.Reporting;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Contracts.Workbench;
using XiHan.BasicApp.Contracts.Workflow;
using XiHan.BasicApp.Runtime;
using XiHan.BasicApp.Runtime.Seeding;
using XiHan.BasicApp.Workflow.Domain.Services;
using XiHan.BasicApp.Workflow.Handlers;
using XiHan.BasicApp.Workflow.Infrastructure;
using XiHan.BasicApp.Workflow.Jobs;
using XiHan.BasicApp.Workflow.Operations.Approvals;
using XiHan.BasicApp.Workflow.Queries;
using XiHan.BasicApp.Workflow.Seeds;
using XiHan.Framework.Kernel;
using XiHan.Framework.Kernel.Hosting;
using XiHan.Framework.Localization.Abstractions;
using XiHan.Framework.Messaging.Abstractions;
using XiHan.Framework.Persistence.Abstractions;
using XiHan.Framework.Primitives;
using XiHan.Framework.Primitives.Manifests;
using XiHan.Framework.Scheduling.Abstractions;
using XiHan.Framework.Scheduling.Abstractions.Jobs;
using XiHan.Framework.Security.Abstractions;
using XiHan.Framework.Workflow.Abstractions;
using XiHan.Framework.Workflow.Abstractions.Events;
using EngineCapabilities = XiHan.Framework.Workflow.Abstractions.WorkflowCapabilities;

[assembly: AppPackage("Workflow", AppPackageRanks.Module)]

namespace XiHan.BasicApp.Workflow;

/// <summary>
/// 工作流模块（Tier 3，可选）
/// </summary>
/// <remarks>
/// 引擎、定义目录与存储是框架的数据库工作流（宿主恒装，能力 <c>workflow.execution@1</c>）；本包登记组织类受理人（角色、部门、部门负责人、岗位、发起人主管与主管链）、
/// 审批业务登记表（各包经 Contracts 的 <c>AddWorkflowBusiness</c> 登记，同一业务码两次即启动失败）、定义与实例的管理操作、选人操作、权限目录与页面，
/// 以及演示数据打开时在演示租户里建演示流程及其多个版本、常用意见、审批代理，并经引擎发起与办理一批演示实例。宿主按 <c>BasicApp:Modules:Workflow:Enabled</c> 装配
/// </remarks>
public sealed class WorkflowFeature : IFeature
{
    /// <inheritdoc />
    public Manifest Manifest { get; } = new()
    {
        Id = AppInfo.ManifestIdPrefix + "workflow",
        Package = "XiHan.BasicApp.Workflow",
        Version = AppInfo.Version,
        Primitives = 1,
        Stability = Stability.Preview,
        Kind = ManifestKind.Capability,
        Provides = [new CapabilityDeclaration(WorkflowCapabilities.Workflow, WorkflowCapabilities.Version)],
        Requires =
        [
            new CapabilityRequirement(KernelCapabilities.Hosting, KernelCapabilities.Version),
            new CapabilityRequirement(PersistenceCapabilities.Relational, PersistenceCapabilities.Version),
            new CapabilityRequirement(SecurityCapabilities.Authorization, SecurityCapabilities.Version),
            new CapabilityRequirement(RuntimeCapabilities.Runtime, RuntimeCapabilities.Version),
            new CapabilityRequirement(EngineCapabilities.Execution, EngineCapabilities.Version),
            new CapabilityRequirement(SchedulingCapabilities.Jobs, SchedulingCapabilities.Version),
        ],
        Contributes = new Contributions
        {
            Permissions = WorkflowPermissions.All.Select(static p => p.Code).ToList(),
        },
        Entry = typeof(WorkflowFeature).FullName,
    };

    /// <inheritdoc />
    public void Configure(FeatureContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Services.AddMessageCatalog(WorkflowMessages.Catalog);
        context.Services.AddGeneratedRepositories();
        context.Services.AddSingleton(static services => WorkflowOptions.FromConfiguration(services.GetRequiredService<IConfiguration>()));
        context.Services.AddScoped<WorkflowBusinessRegistry>();
        context.Services.AddScoped<WorkflowTexts>();
        context.Services.AddScoped<WorkflowLookup>();
        context.Services.AddScoped<WorkflowTaskRecords>();
        context.Services.AddScoped<WorkflowOwnTasks>();
        context.Services.AddScoped<WorkflowRecordQueries>();
        context.Services.AddScoped<WorkflowStatisticsQueries>();
        context.Services.AddScoped<WorkflowApprovals>();
        context.Services.AddScoped<WorkflowBusinessAborts>();
        context.Services.AddScoped<WorkflowBusinessChanges>();
        context.Services.AddScoped<WorkflowNotifier>();
        context.Services.AddScoped<WorkflowDelegations>();
        context.Services.AddScoped<WorkflowOpinions>();

        // 表单：表单模块经 Contracts 的 IFormRecords 接入，关掉时没有实现
        context.Services.AddScoped<WorkflowForms>();
        context.Services.AddScoped<ApprovalForms>();
        context.Services.AddScoped<WorkflowFormUploads>();

        // 审批业务：发起、撤回与进度给业务包用；结论在结束节点经结果处理器回写（同一个事务）
        context.Services.AddScoped<IWorkflowBusinessService, WorkflowBusinessService>();
        context.Services.AddWorkflowOutcomeHandler<WorkflowBusinessOutcomeDispatcher>();

        // 通知：待办与抄送、转办、催办、故障（竞争消费，按消息 ID 去重）
        context.Services.AddMessageHandler<TaskCreatedHandler>(WorkflowTopics.TaskCreated);
        context.Services.AddMessageHandler<TaskTransferredHandler>(WorkflowTopics.TaskTransferred);
        context.Services.AddMessageHandler<TaskUrgedHandler>(WorkflowTopics.TaskUrged);
        context.Services.AddMessageHandler<InstanceFaultedHandler>(WorkflowTopics.InstanceFaulted);

        // 公开事件：审批业务的顶层实例走到结论，转发给插件等关心结果的一方；登记后 Webhook 订阅才列出，模块关掉时不登记
        context.Services.AddMessageHandler<ApprovalCompletedRelay>(WorkflowTopics.InstanceCompleted);
        context.Services.AddPublicEvent(Topics.WorkflowApprovalCompleted);
        foreach (var (task, topic) in WorkflowTaskEventRelay.Relayed)
        {
            context.Services.AddMessageHandler<WorkflowTaskEventRelay>(task);
            context.Services.AddPublicEvent(topic);
        }
        context.Services.AddScoped<IWorkbenchWidgetProvider, WorkflowWidgets>();

        // 构造一次登记表：同一业务码登记两次在启动阶段就失败；配置写错的值也在启动阶段失败
        // 业务处理器依赖工作单元，作用域只能异步释放；启动核对是同步的，这里同步等释放完（没打开过连接，立即完成）
        context.AddStartupCheck(static services =>
        {
            _ = services.GetRequiredService<WorkflowOptions>();
            var scope = services.CreateAsyncScope();
            try
            {
                _ = scope.ServiceProvider.GetRequiredService<WorkflowBusinessRegistry>();
            }
            finally
            {
                scope.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
        });
        context.Services.AddAssigneeProvider<RoleAssigneeProvider>();
        context.Services.AddAssigneeProvider<DepartmentAssigneeProvider>();
        context.Services.AddAssigneeProvider<DepartmentLeaderAssigneeProvider>();
        context.Services.AddAssigneeProvider<PositionAssigneeProvider>();
        context.Services.AddAssigneeProvider<StarterLeaderAssigneeProvider>();
        context.Services.AddAssigneeProvider<StarterLeaderChainAssigneeProvider>();
        context.Services.AddPermissionCatalog("workflow", WorkflowPermissions.All);

        // 字段安全：定义与实例只登记读的部分（引擎表没有应用实体，取不到写入的原值）
        WorkflowFieldSecurity.Register(context.Services);
        context.Services.AddPageCatalog("workflow", WorkflowPages.All);
        foreach (var permission in WorkflowPermissions.All)
        {
            context.AddPermission(permission.ToDefinition());
        }

        context.Services.AddReportDataset<WorkflowInstanceReportDataset>(WorkflowInstanceReportDataset.Definition);
        context.Services.AddSeeder<WorkflowDemoSeeder>();
        context.Services.AddSeeder<DemoWorkflowOpinionSeeder>();
        context.Services.AddSeeder<DemoWorkflowDelegationSeeder>();
        context.Services.AddSeeder<DemoWorkflowVersionSeeder>();
        context.Services.AddSeeder<DemoWorkflowInstanceSeeder>();
        context.Services.AddJob<ReceiptCleanupJob>(new JobName(ReceiptCleanupJob.Name), ReceiptCleanupJob.Schedule);
        context.AddGeneratedOperations();
    }
}
