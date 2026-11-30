// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json.Serialization;
using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.Contracts.Workbench;
using XiHan.BasicApp.Plugins.Domain.Packages;
using XiHan.BasicApp.Plugins.Operations.PluginApprovals;
using XiHan.BasicApp.Plugins.Operations.Plugins;
using XiHan.BasicApp.Plugins.Operations.PluginViews;

namespace XiHan.BasicApp.Plugins;

/// <summary>
/// 插件模块操作的请求 / 响应序列化上下文
/// </summary>
/// <remarks>
/// 源生成；枚举按字符串。插件包里的旁挂清单（<see cref="PluginDescriptor"/>）与其中的扩展（<see cref="PluginWidgetExtension"/>）、页面描述（<see cref="PluginSchemaView"/>）与签名文件（<see cref="PluginSignatureDocument"/>）也经它读写；
/// 插件小组件的取数应答按内置小组件的形状（<see cref="WorkbenchWidgetData"/>）读
/// </remarks>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    NumberHandling = JsonNumberHandling.AllowReadingFromString,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(GetPluginRequest))]
[JsonSerializable(typeof(InspectPluginRequest))]
[JsonSerializable(typeof(InstallPluginRequest))]
[JsonSerializable(typeof(GrantPluginRequest))]
[JsonSerializable(typeof(UpgradePluginRequest))]
[JsonSerializable(typeof(RollbackPluginRequest))]
[JsonSerializable(typeof(PluginIdsRequest))]
[JsonSerializable(typeof(PluginResponse))]
[JsonSerializable(typeof(PluginDetailResponse))]
[JsonSerializable(typeof(PluginStatusResponse))]
[JsonSerializable(typeof(PluginDeletePreviewResponse))]
[JsonSerializable(typeof(PluginInspectionResponse))]
[JsonSerializable(typeof(PageResult<PluginResponse>))]
[JsonSerializable(typeof(PluginViewsRequest))]
[JsonSerializable(typeof(PluginViewsResponse))]
[JsonSerializable(typeof(PluginDescriptor))]
[JsonSerializable(typeof(PluginSchemaView))]
[JsonSerializable(typeof(PluginWidgetExtension))]
[JsonSerializable(typeof(PluginPrintExtension))]
[JsonSerializable(typeof(PluginPrintDataSourceFile))]
[JsonSerializable(typeof(PluginBusinessExtension))]
[JsonSerializable(typeof(StartPluginApprovalRequest))]
[JsonSerializable(typeof(StartPluginApprovalResponse))]
[JsonSerializable(typeof(WithdrawPluginApprovalRequest))]
[JsonSerializable(typeof(WithdrawPluginApprovalResponse))]
[JsonSerializable(typeof(WorkbenchWidgetData))]
[JsonSerializable(typeof(PluginSignatureDocument))]
[JsonSerializable(typeof(PageRequest))]
[JsonSerializable(typeof(BatchResult))]
public sealed partial class PluginsJsonContext : JsonSerializerContext;
