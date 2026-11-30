// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace XiHan.BasicApp.Contracts.Workflow;

/// <summary>
/// 运行期贡献的审批业务
/// </summary>
/// <remarks>
/// 启动之后才出现、随时可能撤回的审批业务（现在是插件的）；Workflow 的登记表在每次构造时把它们与启动时登记的合在一起，业务码与启动时登记的重复时以启动时的为准
/// 每次读取给出当时的全部业务，处理器的回调在调用方的作用域里执行
/// </remarks>
public interface IRuntimeWorkflowBusinesses
{
    /// <summary>
    /// 当前的全部业务
    /// </summary>
    IReadOnlyList<IWorkflowBusinessHandler> Businesses { get; }

    /// <summary>
    /// 业务的贡献者
    /// </summary>
    /// <remarks>
    /// 贡献者是能以自己的身份为这个业务发起与撤回审批的主体 ID（插件的清单 ID）；不是运行期业务为空
    /// </remarks>
    /// <param name="code">业务码</param>
    /// <returns>贡献者的主体 ID</returns>
    string? OwnerOf(string code);
}
