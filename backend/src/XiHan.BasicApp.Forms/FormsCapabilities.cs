// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts;

namespace XiHan.BasicApp.Forms;

/// <summary>
/// 表单模块提供的能力
/// </summary>
public static class FormsCapabilities
{
    /// <summary>
    /// 表单能力：模板、已发布版本与单据
    /// </summary>
    public const string Forms = AppInfo.CapabilityPrefix + "forms";

    /// <summary>
    /// 能力版本
    /// </summary>
    public const int Version = 1;
}
