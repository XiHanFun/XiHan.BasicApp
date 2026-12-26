// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace XiHan.BasicApp.Runtime.Schema;

/// <summary>
/// 一个库的升级锁此刻的状态
/// </summary>
/// <param name="IsUpgrading">锁是不是占着</param>
/// <param name="Node">占着锁的节点；没占用为空</param>
/// <param name="StartedAt">这一轮升级的开始时间；没占用为空</param>
public sealed record SchemaLockState(bool IsUpgrading, string? Node, DateTimeOffset? StartedAt);
