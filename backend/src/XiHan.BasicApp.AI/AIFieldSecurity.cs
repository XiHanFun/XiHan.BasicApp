// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.AI.Domain.Entities;
using XiHan.BasicApp.AI.Operations.AiAssistants;
using XiHan.BasicApp.AI.Operations.AiPrompts;
using XiHan.BasicApp.AI.Operations.AiProviders;
using XiHan.BasicApp.AI.Operations.KnowledgeDocuments;
using XiHan.BasicApp.AI.Operations.McpServers;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Runtime.Queries;

namespace XiHan.BasicApp.AI;

/// <summary>
/// AI 模块的字段安全登记
/// </summary>
/// <remarks>
/// 提供商、提示词、助手、外部 MCP 服务（新建、修改、启停）与知识文档（摄入，没有修改）登记字段安全，规则由 Access 的中间件与响应过滤器统一套用
/// </remarks>
public static class AIFieldSecurity
{
    /// <summary>
    /// 登记本模块的实体与操作
    /// </summary>
    /// <param name="services">服务集合</param>
    public static void Register(IServiceCollection services)
        => services.AddFieldSecurity("ai", AIJsonContext.Default, fields => fields
            .Entity<AiProviderResponse>("ai.ai-providers", "ai.providers.title", "ai.providers.fields.")
                .Reads(ListAiProviders.Id, GetAiProvider.Id)
                .Creates(CreateAiProvider.Id)
                .Updates<UpdateAiProviderRequest>(UpdateAiProvider.Id, static (request, context) => FieldSecurityOriginal.FindAsync<SysAiProvider>(context, request.Id, AiProviderResponse.From))
                .Updates<SetAiProviderStatusRequest>(SetAiProviderStatus.Id, static (request, context) => FieldSecurityOriginal.FindAsync<SysAiProvider>(context, request.Id, AiProviderResponse.From))
                .Keyword("code", "name", "chatModel")
            .Entity<AiPromptDetailResponse>("ai.ai-prompts", "ai.prompts.title", "ai.prompts.fields.")
                .Reads(ListAiPrompts.Id, GetAiPrompt.Id)
                .Creates(CreateAiPrompt.Id)
                .Updates<UpdateAiPromptRequest>(UpdateAiPrompt.Id, static (request, context) => FieldSecurityOriginal.FindAsync<SysAiPrompt>(context, request.Id, AiPromptDetailResponse.From))
                .Updates<SetAiPromptStatusRequest>(SetAiPromptStatus.Id, static (request, context) => FieldSecurityOriginal.FindAsync<SysAiPrompt>(context, request.Id, AiPromptDetailResponse.From))
                .Keyword("code", "name")
            .Entity<AiAssistantResponse>("ai.ai-assistants", "ai.assistants.title", "ai.assistants.fields.")
                .Reads(ListAiAssistants.Id, GetAiAssistant.Id)
                .Creates(CreateAiAssistant.Id)
                .Updates<UpdateAiAssistantRequest>(UpdateAiAssistant.Id, static (request, context) => FieldSecurityOriginal.FindAsync<SysAiAssistant>(context, request.Id, AiAssistantResponse.From))
                .Updates<SetAiAssistantStatusRequest>(SetAiAssistantStatus.Id, static (request, context) => FieldSecurityOriginal.FindAsync<SysAiAssistant>(context, request.Id, AiAssistantResponse.From))
                .Keyword("code", "name")
            .Entity<KnowledgeDocumentDetailResponse>("ai.knowledge-documents", "ai.knowledge_documents.title", "ai.knowledge_documents.fields.")
                .Title("rawContent", "ai.knowledge_documents.detail_raw")
                .Title("embeddingProviderCode", "ai.knowledge_documents.form_provider")
                .Reads(ListKnowledgeDocuments.Id, GetKnowledgeDocument.Id)
                .Creates(IngestKnowledgeDocument.Id)
                .Keyword("title", "source")
            .Entity<McpServerResponse>("ai.mcp-servers", "ai.mcp_servers.title", "ai.mcp_servers.fields.")
                .Reads(ListMcpServers.Id, GetMcpServer.Id)
                .Creates(CreateMcpServer.Id)
                .Updates<UpdateMcpServerRequest>(UpdateMcpServer.Id, static (request, context) => FieldSecurityOriginal.FindAsync<SysAiMcpServer>(context, request.Id, static server => McpServerResponse.From(server, default)))
                .Updates<SetMcpServerStatusRequest>(SetMcpServerStatus.Id, static (request, context) => FieldSecurityOriginal.FindAsync<SysAiMcpServer>(context, request.Id, static server => McpServerResponse.From(server, default)))
                .Keyword("code", "name", "endpoint"));
}
