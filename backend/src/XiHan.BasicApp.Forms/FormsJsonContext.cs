// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json.Serialization;
using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Contracts.Forms;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.Forms.Operations.FormOptions;
using XiHan.BasicApp.Forms.Operations.FormTemplates;

namespace XiHan.BasicApp.Forms;

/// <summary>
/// 表单模块操作的请求 / 响应序列化上下文
/// </summary>
/// <remarks>
/// 源生成；枚举按字符串。版本记下的字段摘要也经它往返
/// </remarks>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    NumberHandling = JsonNumberHandling.AllowReadingFromString,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(FormTemplateIdRequest))]
[JsonSerializable(typeof(GetFormTemplateVersionRequest))]
[JsonSerializable(typeof(CreateFormTemplateRequest))]
[JsonSerializable(typeof(UpdateFormTemplateRequest))]
[JsonSerializable(typeof(PublishFormTemplateRequest))]
[JsonSerializable(typeof(SetFormTemplateStatusRequest))]
[JsonSerializable(typeof(FormTemplateIdsRequest))]
[JsonSerializable(typeof(FormTemplateResponse))]
[JsonSerializable(typeof(FormTemplateDetailResponse))]
[JsonSerializable(typeof(FormTemplateVersionsResponse))]
[JsonSerializable(typeof(FormTemplateVersionDetailResponse))]
[JsonSerializable(typeof(ListFormOptionSourcesRequest))]
[JsonSerializable(typeof(FormOptionSourcesResponse))]
[JsonSerializable(typeof(ListFormOptionsRequest))]
[JsonSerializable(typeof(FormOptionsResponse))]
[JsonSerializable(typeof(PageResult<FormTemplateResponse>))]
[JsonSerializable(typeof(IReadOnlyList<FormFieldInfo>))]
[JsonSerializable(typeof(PageRequest))]
[JsonSerializable(typeof(BatchResult))]
public sealed partial class FormsJsonContext : JsonSerializerContext;
