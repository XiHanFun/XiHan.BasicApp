// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Plugins.Domain.Packages;

namespace XiHan.BasicApp.Plugins.Infrastructure;

/// <summary>
/// 一个已加载插件的审批业务
/// </summary>
/// <param name="Extension">旁挂清单里的那一项</param>
/// <param name="FormComponent">单据组件路径（<see cref="PluginExtensionPoints.FormComponentOf"/>）</param>
/// <param name="DefaultDefinition">缺省定义的 WorkflowJson 原文；没有为空</param>
public sealed record LoadedPluginBusiness(PluginBusinessExtension Extension, string FormComponent, string? DefaultDefinition);
