// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.ComponentModel.DataAnnotations;

namespace XiHan.BasicApp.Workflow.Operations.WorkflowDefinitions;

/// <summary>
/// 把流程定义复制成另一个流程
/// </summary>
/// <param name="Id">被复制的定义 ID（任何状态）</param>
/// <param name="Name">新流程的名字，这一侧还没有用过</param>
/// <param name="DisplayName">新流程的显示名；不填沿用原来的</param>
public sealed record CopyWorkflowDefinitionRequest(
    Guid Id,
    [property: Required, StringLength(128, MinimumLength = 1), RegularExpression("^[a-z0-9][a-z0-9._-]{0,127}$")] string Name,
    [property: StringLength(100)] string? DisplayName = null);

/// <summary>
/// 导出的流程定义文件
/// </summary>
/// <param name="FileName">建议的文件名</param>
/// <param name="Content">文件内容（JSON），原样交给 <c>workflow-definitions.import</c> 即可导入</param>
/// <param name="Count">文件里的定义个数</param>
public sealed record ExportWorkflowDefinitionsResponse(string FileName, string Content, int Count);

/// <summary>
/// 导入流程定义文件
/// </summary>
/// <param name="Content">由 <c>workflow-definitions.export</c> 导出的文件内容</param>
public sealed record ImportWorkflowDefinitionsRequest([property: Required, StringLength(WorkflowDefinitionPackage.MaxLength, MinimumLength = 2)] string Content);

/// <summary>
/// 导入的结果
/// </summary>
/// <param name="Succeeded">建成草稿的定义</param>
/// <param name="Failed">没能导入的定义</param>
public sealed record ImportWorkflowDefinitionsResponse(IReadOnlyList<ImportedWorkflowDefinition> Succeeded, IReadOnlyList<WorkflowDefinitionImportFailure> Failed);

/// <summary>
/// 建成草稿的一个定义
/// </summary>
/// <param name="Index">在文件里的序号（从 0 开始）</param>
/// <param name="Id">新草稿的 ID</param>
/// <param name="Name">名字</param>
/// <param name="Version">新草稿的版本</param>
public sealed record ImportedWorkflowDefinition(int Index, Guid Id, string Name, int Version);

/// <summary>
/// 没能导入的一个定义
/// </summary>
/// <param name="Index">在文件里的序号（从 0 开始）</param>
/// <param name="Name">文件里写的名字；没写或不是文本时为空</param>
/// <param name="Code">错误码</param>
/// <param name="Message">按请求语言本地化的说明</param>
public sealed record WorkflowDefinitionImportFailure(int Index, string? Name, string Code, string Message);
