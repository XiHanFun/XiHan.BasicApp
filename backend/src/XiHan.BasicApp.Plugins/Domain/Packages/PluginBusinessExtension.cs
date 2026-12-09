// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json.Serialization;

namespace XiHan.BasicApp.Plugins.Domain.Packages;

/// <summary>
/// 插件贡献的审批业务
/// </summary>
/// <remarks>
/// 插件的一类单据走宿主的审批流：业务码即流程定义名，插件处理提交时经回调 <c>plugin-approvals.start</c> 发起；宿主在办理前、改动前、走到结论与中止时
/// 以调用方的凭据嵌套调用插件的回调操作，审批详情里加载插件的单据组件。插件的回调操作只给宿主调：不对外发布、不要权限码，加载之后核对
/// </remarks>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PluginBusinessExtension
{
    /// <summary>
    /// 扩展点：<see cref="PluginExtensionPoints.WorkflowBusiness"/>
    /// </summary>
    public string Point { get; set; } = string.Empty;

    /// <summary>
    /// 业务码：<c>&lt;短名&gt;.&lt;名&gt;</c>，也是流程定义名
    /// </summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// 显示名的前端文案键（插件 en-US 的文案里要有）
    /// </summary>
    public string NameKey { get; set; } = string.Empty;

    /// <summary>
    /// 单据组件：<c>web/</c> 下的 <c>.js</c> 模块，缺省导出组件
    /// </summary>
    /// <remarks>
    /// 审批详情传给它单据 ID、单据数据、查看方式（办理或查看）与当前节点；与脚本页面同一套要求（批准 <c>ui:script</c>、受信任的签名）
    /// </remarks>
    public string Form { get; set; } = string.Empty;

    /// <summary>
    /// 缺省定义：<c>workflows/</c> 下的 <c>.json</c>（WorkflowJson，名字即业务码）
    /// </summary>
    /// <remarks>
    /// 为空即先在流程设计器里建好同名定义才能发起；不为空时分区里还没有这个名字的定义，首次发起按它建并发布
    /// </remarks>
    public string? Definition { get; set; }

    /// <summary>
    /// 允许的结论
    /// </summary>
    /// <remarks>
    /// 为空即 <c>approved</c> / <c>rejected</c>
    /// </remarks>
    public IReadOnlyList<string> Outcomes { get; set; } = [];

    /// <summary>
    /// 回调插件的操作
    /// </summary>
    public PluginBusinessOperations Operations { get; set; } = new();
}

/// <summary>
/// 审批业务回调插件的操作
/// </summary>
/// <remarks>
/// 都是本插件的操作；请求是 JSON 对象，成员见各属性，失败即宿主那一步失败（办理与改动被拒、结束节点故障、详情不带单据）
/// </remarks>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PluginBusinessOperations
{
    /// <summary>
    /// 单据数据：<c>{ businessId }</c>，应答是给单据组件的 JSON 对象
    /// </summary>
    public string Data { get; set; } = string.Empty;

    /// <summary>
    /// 结论回写：<c>{ businessId, instanceId, outcome }</c>，要幂等（重试时再调）
    /// </summary>
    public string Outcome { get; set; } = string.Empty;

    /// <summary>
    /// 中止回写：<c>{ businessId, instanceId, status, reason }</c>
    /// </summary>
    /// <remarks>
    /// <c>status</c> 是 <c>canceled</c> 或 <c>terminated</c>；为空即不回调
    /// </remarks>
    public string? Aborted { get; set; }

    /// <summary>
    /// 办理前校验：<c>{ businessId, instanceId, taskId, nodeId, outcome, actorId }</c>
    /// </summary>
    /// <remarks>
    /// 为空即不校验
    /// </remarks>
    public string? Completing { get; set; }

    /// <summary>
    /// 改动前校验：<c>{ businessId, instanceId, kind }</c>
    /// </summary>
    /// <remarks>
    /// <c>kind</c> 是 <c>transfer</c>、<c>addAssignees</c>、<c>withdraw</c>、<c>cancel</c>、<c>terminate</c>、<c>retry</c>、<c>suspend</c>、<c>resume</c>、<c>return</c>、<c>reassign</c> 或 <c>jump</c>；为空即不校验
    /// </remarks>
    public string? Changing { get; set; }

    /// <summary>
    /// 写了的全部操作
    /// </summary>
    [JsonIgnore]
    public IEnumerable<string> All => new[] { Data, Outcome, Aborted, Completing, Changing }.OfType<string>();
}
