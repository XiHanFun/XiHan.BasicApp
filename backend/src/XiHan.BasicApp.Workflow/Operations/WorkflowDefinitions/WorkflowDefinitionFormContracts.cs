// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Forms;

namespace XiHan.BasicApp.Workflow.Operations.WorkflowDefinitions;

/// <summary>
/// 列出设计器可绑定的表单模板
/// </summary>
public sealed record ListWorkflowFormTemplatesRequest;

/// <summary>
/// 设计器可绑定的表单模板
/// </summary>
/// <param name="Enabled">表单模块是否开着（关掉时设计器不出绑定项）</param>
/// <param name="Items">启用且已发布的模板，带最新版本的字段</param>
public sealed record WorkflowFormTemplatesResponse(bool Enabled, IReadOnlyList<FormTemplateSummary> Items);
