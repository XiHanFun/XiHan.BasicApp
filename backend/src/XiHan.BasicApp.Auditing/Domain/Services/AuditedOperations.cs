// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Security;
using XiHan.Framework.Kernel.Operations;

namespace XiHan.BasicApp.Auditing.Domain.Services;

/// <summary>
/// 哪些操作进操作日志
/// </summary>
/// <remarks>
/// 权限描述标了「审计」（D4 的 <see cref="PermissionDescriptor.Audited"/>）的权限所保护的操作，含运行期加载的插件按旁挂清单标的
/// 框架审计中间件的选择规则设为 <c>None</c>，由本包的中间件对这些操作显式声明审计动作，读操作因此不进操作日志（它们在访问日志里）
/// </remarks>
/// <param name="registered">已登记的全部权限描述</param>
public sealed class AuditedOperations(RegisteredPermissions registered)
{
    /// <summary>
    /// 操作是否进操作日志
    /// </summary>
    /// <param name="operation">操作描述</param>
    /// <returns>操作要求的权限标了审计为真；没有要求权限、或权限没登记都为假</returns>
    public bool IsAudited(OperationDescriptor operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        return operation.Contract.Permission is { } permission && registered.Find(permission) is { Audited: true };
    }
}
