// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace CrmPlugin;

/// <summary>
/// 一张折扣申请
/// </summary>
/// <param name="Id">申请 ID（也是审批的单据 ID）</param>
/// <param name="Customer">客户名称</param>
/// <param name="Percent">折扣（1 到 50）</param>
/// <param name="Status">状态：<c>pending</c>、<c>approved</c>、<c>rejected</c> 或 <c>withdrawn</c></param>
/// <param name="SubmittedBy">提交人（宿主随调用交来的主体 ID）</param>
internal sealed record Discount(Guid Id, string Customer, int Percent, string Status, string SubmittedBy);
