// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.AI.Domain.Entities;
using XiHan.BasicApp.AI.Domain.Services;
using XiHan.BasicApp.AI.Infrastructure;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.MultiTenancy;
using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.Runtime.Security;
using XiHan.BasicApp.Runtime.Seeding;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;
using FrameworkAIErrors = XiHan.Framework.AI.Abstractions.AIErrors;

namespace XiHan.BasicApp.AI.Seeds;

/// <summary>
/// 演示 AI 种子
/// </summary>
/// <remarks>
/// 号段 900 + 65，<c>BasicApp:Seed:EnableDemoData</c> 打开才写。提供商、提示词、外部 MCP 服务与助手在平台一侧：提供商覆盖 OpenAI 兼容网关、Azure、DeepSeek、自建 Ollama 等，启用与停用都有、恰好一个缺省；
/// 提示词分几类、带版本标签，含停用的；助手引用启用中的提示词与提供商、工具取工具目录里的只读操作，停用的助手才引用停用的提示词或提供商
/// 外部 MCP 服务四种密钥放法都有，含还没拉取过工具的与停用的；工具有放行与没放行的、只读与可能会改数据的，助手只勾启用的服务里放行了的
/// 知识文档平台与主演示租户两侧都有，索引状态只有已完成与失败两种终态（已完成的块数按原文长度与缺省切块算），不留待索引的，也没有后台作业会去重建
/// 端点都是 <c>example.com</c> 下的占位地址或本机回环、密钥是占位串：只有用户主动对话、检索或重建索引时才会去连，连不上即按失败返回；
/// 已完成的文档没有写进向量库：没配向量库时检索与删除它们会如实报知识库不可用，配了向量库后重建索引即可检索
/// 创建时间按演示时间线回写，所以经工作单元的连接直接插入；运营数据只首写：提供商、提示词、外部 MCP 服务（连同它的工具）与助手按编码，知识文档按一侧与标题（都含已删除的），写过就不再碰
/// </remarks>
/// <param name="runner">按租户发起调用的运行器</param>
/// <param name="unitOfWork">工作单元</param>
/// <param name="secrets">密钥保护</param>
/// <param name="changes">提供商变更标记</param>
/// <param name="options">种子配置</param>
/// <param name="clock">时钟</param>
/// <param name="ids">标识生成器</param>
public sealed class DemoAiSeeder(
    ITenantScopeRunner runner,
    SqlSugarUnitOfWork unitOfWork,
    ISecretProtector secrets,
    AiProviderChanges changes,
    SeedOptions options,
    TimeProvider clock,
    IIdGenerator<Guid> ids) : ISeeder
{
    // 占位密钥：形似真实密钥，任何服务都不认
    private const string PlaceholderKey = "sk-demo-0000000000000000-placeholder";

    // 框架缺省的切块：每块 1000 字符、相邻重叠 100
    private const int ChunkSize = 1000;
    private const int ChunkOverlap = 100;

    private static readonly DemoProvider[] _providers =
    [
        new("azure-gpt4o", "Azure OpenAI（华东）", "Azure", "gpt-4o", "text-embedding-3-large", "https://xihan-demo.openai.azure.example.com/openai/v1", AiStatus.Active, IsDefault: true, 2048, 0.3f, 60, 28, "企业合同内的主力模型，聊天与嵌入都走它"),
        new("deepseek-chat", "DeepSeek 对话", "DeepSeek", "deepseek-chat", null, "https://api.deepseek.example.com/v1", AiStatus.Active, IsDefault: false, 4096, 0.7f, 90, 27, "只开了对话模型，嵌入另走别家"),
        new("qwen-plus", "通义千问", "Custom", "qwen-plus", "text-embedding-v3", "https://dashscope.example.com/compatible-mode/v1", AiStatus.Active, IsDefault: false, 2048, 0.5f, 60, 26, "OpenAI 兼容模式接入"),
        new("openai-gateway", "OpenAI 兼容网关", "OpenAI", "gpt-4o-mini", "text-embedding-3-small", "https://llm-gateway.example.com/v1", AiStatus.Active, IsDefault: false, 1024, 0.2f, 30, 25, "公司统一的模型网关，按部门计费"),
        new("ollama-local", "本地 Ollama", "SelfHosted", "qwen2.5:7b", "nomic-embed-text", "http://127.0.0.1:11434/v1", AiStatus.Disabled, IsDefault: false, null, null, 120, 22, "演示环境没有本地模型服务，先停用"),
        new("moonshot-v1", "Kimi 长文本", "Moonshot", "moonshot-v1-32k", null, "https://api.moonshot.example.com/v1", AiStatus.Disabled, IsDefault: false, 8192, 0.3f, 120, 20, "试用额度用完，合同未续"),
        new("zhipu-glm", "智谱 GLM", "Custom", "glm-4-flash", "embedding-3", "https://open.bigmodel.example.com/api/paas/v4", AiStatus.Disabled, IsDefault: false, 2048, 0.6f, 60, 18, "评估中，暂不开放"),
    ];

    private static readonly DemoPrompt[] _prompts =
    [
        new("customer-service", "客服应答", "客服", "v3", "你是公司的在线客服。先确认客户的问题，再按知识库里的口径作答；涉及退款、赔付等承诺时请提示客户转人工。回答控制在 200 字以内，语气礼貌、直接。", AiStatus.Active, 27),
        new("hr-policy", "人事制度问答", "人事", "v2", "你是人力资源部的制度助手。只依据员工手册与考勤、请假、报销等制度回答，引用条款时注明出处；制度里没有的内容请明确说不知道，并建议联系 HRBP。", AiStatus.Active, 26),
        new("expense-review", "报销单预审", "财务", "v1.2", "你是财务预审助手。根据差旅报销标准核对用户给出的报销明细：逐项指出超标、缺票与科目不符的地方，最后给出“可提交 / 需修改”的结论。", AiStatus.Active, 25),
        new("meeting-minutes", "会议纪要整理", "办公", "v2", "把用户粘贴的会议记录整理成纪要：会议主题、参会人、结论、待办（负责人与截止日期）。保留原话里的数字与日期，不要编造没有提到的内容。", AiStatus.Active, 24),
        new("weekly-report", "周报润色", "办公", "v1", "把用户的工作要点润色成周报：本周完成、下周计划、风险与求助三段，每段不超过五条，用简洁的书面语。", AiStatus.Active, 23),
        new("code-review", "代码评审", "研发", "v2.1", "你是资深后端工程师。评审用户贴出的代码：先列出正确性问题，再列出可读性与性能建议，每条给出修改示例；不确定的地方直说。", AiStatus.Active, 22),
        new("sql-assistant", "SQL 助手", "研发", "v1", "根据用户描述的需求写 SQL，默认 PostgreSQL 方言；只写查询，不写删除与修改语句，并解释用到的索引。", AiStatus.Active, 21),
        new("contract-summary", "合同要点提取", "法务", "v1", "从用户提供的合同文本中提取：合同双方、标的、金额、期限、付款节点、违约责任与争议解决方式，用表格列出，并标出对我方不利的条款。", AiStatus.Active, 20),
        new("translator", "中英互译", "通用", "v1", "中文译成英文、英文译成中文；术语保持一致，产品名与人名不译，只输出译文。", AiStatus.Active, 19),
        new("onboarding-guide", "新人入职引导", "人事", "v1", "你是新员工的入职伙伴。按入职清单一步步引导：账号开通、设备领取、制度学习与导师见面；回答时附上对应的负责人或部门。", AiStatus.Active, 15),
        new("marketing-copy", "营销文案", "市场", "v0.9", "为用户描述的产品写三版营销文案：一句话标语、朋友圈短文案、详情页长文案。", AiStatus.Disabled, 14, "生成效果不稳定，暂停使用"),
        new("legacy-faq", "旧版 FAQ 机器人", "客服", "v1", "按常见问题列表逐条匹配用户的问题并返回固定答案。", AiStatus.Disabled, 28, "已由客服应答 v3 取代"),
    ];

    private static readonly DemoMcpServer[] _mcpServers =
    [
        new("maps", "地图与天气", "https://maps.example.com/mcp", McpAuthentication.Query, "key", AllowTenants: true, AiStatus.Active, 23, SyncedDaysAgo: 2, "按量计费，出行与天气类问题用它",
        [
            new("weather", "查询一个城市当天与未来三天的天气", """{"type":"object","properties":{"city":{"type":"string","description":"城市名"}},"required":["city"]}""", IsReadOnly: true, IsApproved: true),
            new("geocode", "把地址换成经纬度", """{"type":"object","properties":{"address":{"type":"string","description":"地址"}},"required":["address"]}""", IsReadOnly: true, IsApproved: true),
            new("driving_route", "规划两地之间的驾车路线", """{"type":"object","properties":{"from":{"type":"string","description":"起点"},"to":{"type":"string","description":"终点"}},"required":["from","to"]}""", IsReadOnly: true, IsApproved: false),
        ]),
        new("web-search", "联网搜索", "https://search.example.com/mcp", McpAuthentication.Bearer, null, AllowTenants: true, AiStatus.Active, 21, SyncedDaysAgo: 5, null,
        [
            new("search", "搜索网页，返回标题、摘要与链接", """{"type":"object","properties":{"query":{"type":"string","description":"关键字"},"limit":{"type":"integer","minimum":1,"maximum":20}},"required":["query"]}""", IsReadOnly: true, IsApproved: true),
            new("extract", "读取一个网页的正文", """{"type":"object","properties":{"url":{"type":"string","description":"网页地址"}},"required":["url"]}""", IsReadOnly: true, IsApproved: true),
        ]),
        new("project", "项目管理", "https://project.example.com/mcp", McpAuthentication.Header, "X-Api-Key", AllowTenants: false, AiStatus.Active, 17, SyncedDaysAgo: 1, "公司自己的项目系统，只给平台一侧用",
        [
            new("list_issues", "按项目与状态列出任务", """{"type":"object","properties":{"project":{"type":"string","description":"项目编码"},"status":{"type":"string","description":"任务状态"}},"required":["project"]}""", IsReadOnly: true, IsApproved: true),
            new("create_issue", "新建一个任务", """{"type":"object","properties":{"project":{"type":"string","description":"项目编码"},"title":{"type":"string","description":"标题"}},"required":["project","title"]}""", IsReadOnly: false, IsApproved: true),
            new("delete_issue", "删除一个任务", """{"type":"object","properties":{"id":{"type":"string","description":"任务编号"}},"required":["id"]}""", IsReadOnly: false, IsApproved: false),
        ]),
        new("handbook", "内部文档库", "https://handbook.example.com/mcp", McpAuthentication.None, null, AllowTenants: false, AiStatus.Active, 3, SyncedDaysAgo: null, "刚登记，还没拉取工具", []),
        new("crm", "客户资料", "https://crm.example.com/mcp", McpAuthentication.Bearer, null, AllowTenants: false, AiStatus.Disabled, 19, SyncedDaysAgo: 18, "对方接口改版，等新地址",
        [
            new("find_customer", "按名称查找客户", """{"type":"object","properties":{"name":{"type":"string","description":"客户名称"}},"required":["name"]}""", IsReadOnly: true, IsApproved: false),
        ]),
    ];

    private static readonly DemoAssistant[] _assistants =
    [
        new("hr-assistant", "人事助手", "回答考勤、请假、报销与福利等人事制度问题", "你好，我是人事助手，可以问我请假流程、年假天数或报销标准。", "hr-policy", "qwen-plus", true, "qwen-plus", ["departments_tree", "positions_list", "users_get"], IsDefault: true, AiStatus.Active, 26),
        new("it-helpdesk", "IT 服务台", "账号、设备与网络问题的一线支持", "你好，这里是 IT 服务台，请描述你遇到的问题。", "customer-service", "azure-gpt4o", true, "azure-gpt4o", ["departments_tree", "knowledge_documents_search", "users_list"], IsDefault: false, AiStatus.Active, 25),
        new("finance-assistant", "财务助手", "报销预审与费用科目咨询", "把报销明细发给我，我先帮你预审一遍。", "expense-review", "deepseek-chat", true, "azure-gpt4o", ["dict_items_list", "dicts_list"], IsDefault: false, AiStatus.Active, 24),
        new("office-assistant", "办公助理", "整理会议纪要、润色周报", "需要整理会议纪要还是润色周报？直接把内容贴过来。", "meeting-minutes", "openai-gateway", false, null, ["maps__weather", "web-search__search"], IsDefault: false, AiStatus.Active, 22),
        new("dev-copilot", "研发助手", "代码评审与 SQL 编写", "贴代码或描述需求，我来评审或写 SQL。", "code-review", "deepseek-chat", false, null, ["dicts_options", "permissions_list"], IsDefault: false, AiStatus.Active, 21),
        new("legal-assistant", "合同助手", "提取合同要点、标注风险条款", "上传或粘贴合同文本，我会列出要点与风险条款。", "contract-summary", "azure-gpt4o", true, "azure-gpt4o", [], IsDefault: false, AiStatus.Active, 19),
        new("translator", "翻译官", "中英互译，术语保持一致", "发给我要翻译的内容即可。", "translator", null, false, null, [], IsDefault: false, AiStatus.Active, 18),
        new("onboarding-buddy", "入职伙伴", "带新同事走完入职清单", "欢迎加入！我会带你一步步完成入职。", "onboarding-guide", "qwen-plus", true, "qwen-plus", ["departments_get", "memberships_list", "positions_get", "users_get"], IsDefault: false, AiStatus.Active, 15),
        new("marketing-writer", "文案助手", "营销文案生成（停用）", null, "marketing-copy", "moonshot-v1", false, null, [], IsDefault: false, AiStatus.Disabled, 14, "提示词与提供商都已停用"),
        new("local-lab", "本地模型试验", "接本地 Ollama 做离线试验", null, null, "ollama-local", true, "ollama-local", [], IsDefault: false, AiStatus.Disabled, 12, "等本地模型服务部署后再启用"),
    ];

    private static readonly DemoDocument[] _platformDocuments =
    [
        new("平台运维手册", KnowledgeSourceType.UploadFile, "ops-handbook.md", Text.OpsHandbook, "azure-gpt4o", 26),
        new("租户开通流程", KnowledgeSourceType.PasteText, null, Text.TenantOnboarding, "azure-gpt4o", 24),
        new("套餐与计费说明", KnowledgeSourceType.UploadFile, "editions-and-billing.pdf", Text.Editions, "openai-gateway", 21),
        new("常见工单答复", KnowledgeSourceType.PasteText, null, Text.TicketReplies, "openai-gateway", 12),
        new("数据安全白皮书", KnowledgeSourceType.UploadFile, "security-whitepaper.pdf", Text.SecurityWhitepaper, "azure-gpt4o", 9, FrameworkAIErrors.KnowledgeUnavailable, "知识库存储不可用：向量库连接超时。"),
        new("开放接口接入指南", KnowledgeSourceType.UploadFile, "open-api-guide.md", Text.OpenApiGuide, "openai-gateway", 4, FrameworkAIErrors.ModelTimeout, "调用 AI Provider 'openai-gateway' 超时。"),
    ];

    private static readonly DemoDocument[] _tenantDocuments =
    [
        new("员工手册（2026 版）", KnowledgeSourceType.UploadFile, "employee-handbook-2026.pdf", Text.EmployeeHandbook, "qwen-plus", 25),
        new("考勤与请假制度", KnowledgeSourceType.UploadFile, "attendance-and-leave.docx", Text.Attendance, "qwen-plus", 24),
        new("差旅报销标准", KnowledgeSourceType.PasteText, null, Text.Travel, "azure-gpt4o", 23),
        new("IT 设备申领指南", KnowledgeSourceType.UploadFile, "it-equipment.md", Text.ItEquipment, "azure-gpt4o", 20),
        new("新员工入职清单", KnowledgeSourceType.UploadFile, "onboarding-checklist.txt", Text.Onboarding, "qwen-plus", 18),
        new("销售话术 FAQ", KnowledgeSourceType.PasteText, null, Text.SalesFaq, "openai-gateway", 14),
        new("年会筹备方案", KnowledgeSourceType.PasteText, null, Text.AnnualParty, "qwen-plus", 6),
        new("信息安全规范", KnowledgeSourceType.UploadFile, "infosec-policy.pdf", Text.Infosec, "azure-gpt4o", 11, FrameworkAIErrors.ModelUnavailable, "AI Provider 'azure-gpt4o' 不可用：服务端返回 503。"),
        new("产品报价单（扫描件）", KnowledgeSourceType.UploadFile, "price-list-scan.pdf", string.Empty, "qwen-plus", 8, AIErrors.KnowledgeNoChunks, "未产生任何切片。"),
        new("旧版报销制度（已作废）", KnowledgeSourceType.PasteText, null, Text.OldTravel, "ollama-local", 16, AIErrors.KnowledgeProviderUnavailable, "嵌入提供商「ollama-local」不存在或已停用。"),
    ];

    /// <inheritdoc />
    public string Name => "ai.demo";

    /// <inheritdoc />
    public int Order => SeedOrders.Demo + 65;

    /// <inheritdoc />
    public async ValueTask<Result> SeedAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!options.EnableDemoData)
        {
            return Result.Success();
        }

        var ct = context.CancellationToken;
        var now = clock.GetUtcNow();
        // 租户一侧另起调用、用自己的连接：放在本调用写库之前，免得两个事务互相等锁
        var tenant = await runner.RunAsync(
            DemoRoster.TenantId,
            async ctx =>
            {
                await WriteDocumentsAsync(ctx.Services.GetRequiredService<SqlSugarUnitOfWork>(), DemoRoster.TenantId, _tenantDocuments, now, ctx.CancellationToken).ConfigureAwait(false);
                return Result.Success();
            },
            ct).ConfigureAwait(false);
        if (tenant.IsFailure)
        {
            return tenant;
        }

        await unitOfWork.EnsureTransactionAsync(ct).ConfigureAwait(false);
        var client = unitOfWork.ConnectionFor(typeof(SysAiProvider));

        var providerCodes = (await client.Queryable<SysAiProvider>().Select(p => p.Code).ToListAsync(ct).ConfigureAwait(false)).ToHashSet(StringComparer.Ordinal);
        // 已有缺省提供商时（运营先配好了）演示的都不抢缺省
        var hasDefault = await client.Queryable<SysAiProvider>().AnyAsync(p => p.IsDefault && !p.IsDeleted, ct).ConfigureAwait(false);
        var providers = _providers.Where(p => !providerCodes.Contains(p.Code)).Select(p => new SysAiProvider
        {
            Id = ids.NewId(),
            ConcurrencyStamp = Stamp(),
            CreatedAt = now.AddDays(-p.CreatedDaysAgo),
            Code = p.Code,
            Name = p.Name,
            Vendor = p.Vendor,
            ChatModel = p.ChatModel,
            EmbeddingModel = p.EmbeddingModel,
            Endpoint = p.Endpoint,
            ApiKey = p.Vendor == "SelfHosted" ? null : secrets.Protect(AiProviderService.ApiKeyPurpose, PlaceholderKey),
            MaxOutputTokens = p.MaxOutputTokens,
            Temperature = p.Temperature,
            TimeoutSeconds = p.TimeoutSeconds,
            IsDefault = p.IsDefault && !hasDefault,
            Status = p.Status,
            Order = Array.IndexOf(_providers, p) * 10 + 10,
            Remark = p.Remark,
        }).ToList();
        if (providers.Count > 0)
        {
            await client.Insertable(providers).ExecuteCommandAsync(ct).ConfigureAwait(false);
            // 调用提交之后由中间件重载提供商目录
            changes.Mark();
        }

        var promptCodes = (await unitOfWork.ConnectionFor(typeof(SysAiPrompt)).Queryable<SysAiPrompt>().Select(p => p.Code).ToListAsync(ct).ConfigureAwait(false)).ToHashSet(StringComparer.Ordinal);
        var prompts = _prompts.Where(p => !promptCodes.Contains(p.Code)).Select(p => new SysAiPrompt
        {
            Id = ids.NewId(),
            ConcurrencyStamp = Stamp(),
            CreatedAt = now.AddDays(-p.CreatedDaysAgo),
            Code = p.Code,
            Name = p.Name,
            Category = p.Category,
            Version = p.Version,
            Content = p.Content,
            Status = p.Status,
            Order = Array.IndexOf(_prompts, p) * 10 + 10,
            Remark = p.Remark,
        }).ToList();
        if (prompts.Count > 0)
        {
            await unitOfWork.ConnectionFor(typeof(SysAiPrompt)).Insertable(prompts).ExecuteCommandAsync(ct).ConfigureAwait(false);
        }

        // 排在助手之前：助手按工具名勾选外部工具
        await WriteMcpServersAsync(now, ct).ConfigureAwait(false);

        var assistantClient = unitOfWork.ConnectionFor(typeof(SysAiAssistant));
        var assistantCodes = (await assistantClient.Queryable<SysAiAssistant>().Select(a => a.Code).ToListAsync(ct).ConfigureAwait(false)).ToHashSet(StringComparer.Ordinal);
        var hasDefaultAssistant = await assistantClient.Queryable<SysAiAssistant>().AnyAsync(a => a.IsDefault && !a.IsDeleted, ct).ConfigureAwait(false);
        var assistants = _assistants.Where(a => !assistantCodes.Contains(a.Code)).Select(a => new SysAiAssistant
        {
            Id = ids.NewId(),
            ConcurrencyStamp = Stamp(),
            CreatedAt = now.AddDays(-a.CreatedDaysAgo),
            Code = a.Code,
            Name = a.Name,
            Description = a.Description,
            Greeting = a.Greeting,
            PromptCode = a.PromptCode,
            ProviderCode = a.ProviderCode,
            EnableKnowledge = a.EnableKnowledge,
            KnowledgeProviderCode = a.KnowledgeProviderCode,
            Tools = AiAssistantService.SerializeTools(a.Tools),
            IsDefault = a.IsDefault && !hasDefaultAssistant,
            Status = a.Status,
            Order = Array.IndexOf(_assistants, a) * 10 + 10,
            Remark = a.Remark,
        }).ToList();
        if (assistants.Count > 0)
        {
            await assistantClient.Insertable(assistants).ExecuteCommandAsync(ct).ConfigureAwait(false);
        }

        await WriteDocumentsAsync(unitOfWork, TenantIds.Platform, _platformDocuments, now, ct).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>
    /// 按原文长度算出的块数
    /// </summary>
    /// <param name="text">原文</param>
    public static int ChunksOf(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Length <= ChunkSize ? 1 : (int)Math.Ceiling((text.Length - ChunkOverlap) / (double)(ChunkSize - ChunkOverlap));
    }

    /// <summary>
    /// 一个新的并发戳
    /// </summary>
    /// <remarks>
    /// 这里经连接直接插入、不过仓储，并发戳要自己填
    /// </remarks>
    /// <returns>随机的 32 位十六进制文本</returns>
    private static string Stamp() => Guid.NewGuid().ToString("N");

    /// <summary>
    /// 按编码首写外部 MCP 服务与它们的工具
    /// </summary>
    /// <remarks>
    /// 写过的编码（含已删除的）连同工具都不再碰：运营收回的放行不会又被放开
    /// </remarks>
    /// <param name="now">现在的时刻，创建与拉取的时间从它往前推</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>表示写入的任务</returns>
    private async Task WriteMcpServersAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var client = unitOfWork.ConnectionFor(typeof(SysAiMcpServer));
        var codes = (await client.Queryable<SysAiMcpServer>().Select(s => s.Code).ToListAsync(cancellationToken).ConfigureAwait(false)).ToHashSet(StringComparer.Ordinal);
        foreach (var demo in _mcpServers.Where(s => !codes.Contains(s.Code)))
        {
            var server = new SysAiMcpServer
            {
                Id = ids.NewId(),
                ConcurrencyStamp = Stamp(),
                CreatedAt = now.AddDays(-demo.CreatedDaysAgo),
                Code = demo.Code,
                Name = demo.Name,
                Endpoint = demo.Endpoint,
                Authentication = demo.Authentication,
                ParameterName = demo.ParameterName,
                Secret = demo.Authentication == McpAuthentication.None ? null : secrets.Protect(McpConnector.SecretPurpose, PlaceholderKey),
                AllowTenants = demo.AllowTenants,
                Status = demo.Status,
                SyncedAt = demo.SyncedDaysAgo is { } days ? now.AddDays(-days) : null,
                Order = Array.IndexOf(_mcpServers, demo) * 10 + 10,
                Remark = demo.Remark,
            };
            await client.Insertable(server).ExecuteCommandAsync(cancellationToken).ConfigureAwait(false);

            var tools = demo.Tools.Select(t => new SysAiMcpTool
            {
                Id = ids.NewId(),
                ConcurrencyStamp = Stamp(),
                ServerId = server.Id,
                Name = AiMcpServerService.ToolNameOf(demo.Code, t.RemoteName),
                RemoteName = t.RemoteName,
                Description = t.Description,
                InputSchema = t.InputSchema,
                IsReadOnly = t.IsReadOnly,
                IsApproved = t.IsApproved,
            }).ToList();
            // 还没拉取过的服务没有工具
            if (tools.Count > 0)
            {
                await client.Insertable(tools).ExecuteCommandAsync(cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// 按标题首写一侧的知识文档
    /// </summary>
    /// <remarks>
    /// 写过的标题（含已删除的）不再碰：运营改过的保持原样，删掉的也不会再长回来
    /// </remarks>
    /// <param name="work">这一侧所用的工作单元</param>
    /// <param name="side">侧：<c>platform</c> 或租户 ID</param>
    /// <param name="documents">这一侧的演示文档</param>
    /// <param name="now">现在的时刻，创建时间从它往前推</param>
    /// <param name="cancellationToken">取消令牌</param>
    private async Task WriteDocumentsAsync(SqlSugarUnitOfWork work, string side, IReadOnlyList<DemoDocument> documents, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await work.EnsureTransactionAsync(cancellationToken).ConfigureAwait(false);
        var client = work.ConnectionFor(typeof(SysKnowledgeDocument));
        var titles = (await client.Queryable<SysKnowledgeDocument>().Where(d => d.TenantId == side).Select(d => d.Title).ToListAsync(cancellationToken).ConfigureAwait(false))
            .ToHashSet(StringComparer.Ordinal);
        // 带错误码的写成索引失败、块数为 0，其余按原文长度算出块数、写成已索引
        var rows = documents.Where(d => !titles.Contains(d.Title)).Select((d, index) => new SysKnowledgeDocument
        {
            Id = ids.NewId(),
            ConcurrencyStamp = Stamp(),
            TenantId = side,
            CreatedAt = now.AddDays(-d.CreatedDaysAgo),
            ModifiedAt = now.AddDays(-d.CreatedDaysAgo).AddMinutes(1),
            Title = d.Title,
            SourceType = d.SourceType,
            Source = d.Source,
            RawContent = d.Content,
            ChunkCount = d.ErrorCode is null ? ChunksOf(d.Content) : 0,
            EmbeddingProviderCode = d.Provider,
            Status = d.ErrorCode is null ? KnowledgeIndexStatus.Indexed : KnowledgeIndexStatus.Failed,
            ErrorCode = d.ErrorCode,
            ErrorMessage = d.ErrorMessage,
            Order = (index + 1) * 10,
        }).ToList();
        if (rows.Count > 0)
        {
            await client.Insertable(rows).ExecuteCommandAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 一个演示提供商
    /// </summary>
    private sealed record DemoProvider(string Code, string Name, string Vendor, string ChatModel, string? EmbeddingModel, string Endpoint, AiStatus Status, bool IsDefault, int? MaxOutputTokens, float? Temperature, int TimeoutSeconds, int CreatedDaysAgo, string? Remark);

    /// <summary>
    /// 一个演示提示词
    /// </summary>
    private sealed record DemoPrompt(string Code, string Name, string Category, string Version, string Content, AiStatus Status, int CreatedDaysAgo, string? Remark = null);

    /// <summary>
    /// 一个演示外部 MCP 服务
    /// </summary>
    /// <remarks>
    /// 拉取时间为空的是还没拉取过工具的
    /// </remarks>
    private sealed record DemoMcpServer(string Code, string Name, string Endpoint, McpAuthentication Authentication, string? ParameterName, bool AllowTenants, AiStatus Status, int CreatedDaysAgo, int? SyncedDaysAgo, string? Remark, DemoMcpTool[] Tools);

    /// <summary>
    /// 演示外部 MCP 服务的一个工具
    /// </summary>
    private sealed record DemoMcpTool(string RemoteName, string Description, string InputSchema, bool IsReadOnly, bool IsApproved);

    /// <summary>
    /// 一个演示助手
    /// </summary>
    private sealed record DemoAssistant(string Code, string Name, string Description, string? Greeting, string? PromptCode, string? ProviderCode, bool EnableKnowledge, string? KnowledgeProviderCode, string[] Tools, bool IsDefault, AiStatus Status, int CreatedDaysAgo, string? Remark = null);

    /// <summary>
    /// 一篇演示知识文档
    /// </summary>
    /// <remarks>
    /// 带错误码的是索引失败的，块数为 0
    /// </remarks>
    private sealed record DemoDocument(string Title, KnowledgeSourceType SourceType, string? Source, string Content, string Provider, int CreatedDaysAgo, string? ErrorCode = null, string? ErrorMessage = null);

    /// <summary>
    /// 演示知识文档的原文
    /// </summary>
    private static class Text
    {
        public const string OpsHandbook = """
            # 平台运维手册

            ## 值班与告警
            平台运维实行 7×24 小时轮值，值班表在每月 25 日前排好并同步到运维值班看板。告警分三级：P1 影响全部租户登录或数据写入，5 分钟内响应、30 分钟内给出处置结论；P2 影响单个租户或单个模块，15 分钟内响应；P3 为容量与性能预警，次日处理即可。

            ## 发布与回滚
            正式发布在每周二、周四晚上 22:00 之后进行，发布前确认表结构升级预览没有破坏性步骤。发布后观察 30 分钟：登录成功率、接口错误率与队列积压三项指标任一异常即回滚到上一版本镜像。

            ## 备份
            平台库每日 02:00 全量备份、每 15 分钟归档一次日志，备份保留 30 天；独立库租户的备份随租户合同约定。每季度做一次恢复演练，演练记录归档到运维手册附录。

            ## 常用排查
            登录失败先看认证日志里的失败原因，再看租户是否停用或到期；接口 5xx 先按追踪 ID 查请求日志，再看出站调用日志里有没有第三方超时。
            """;

        public const string TenantOnboarding = """
            租户开通流程：
            1. 销售在 CRM 里提交开通申请，写明租户名称、联系人、套餐与有效期。
            2. 平台运营在租户管理里新建租户，选择套餐，系统自动初始化内建角色与管理员账号。
            3. 管理员首次登录须修改初始密码，并按引导完成组织架构导入。
            4. 试用版有效期 14 天，到期前 5 天系统发站内信与邮件提醒；转正后在租户管理里改套餐与有效期即可，数据保留。
            5. 停用租户后成员无法登录，数据保留 90 天，期间可以恢复。
            """;

        public const string Editions = """
            套餐与计费说明

            免费版：最多 20 名成员，包含组织、权限、通知与审计等基础能力，不含工作流与报表。
            基础版：最多 100 名成员，增加工作流与表单，按年付费。
            专业版：最多 500 名成员，增加报表、打印模板与开放平台接口，支持企业单点登录对接。
            企业版：成员数不限，可选独立数据库部署，提供专属客户成功经理与 SLA 承诺。

            计费按自然年计算，年中升级按剩余天数补差价；降级在下一个计费周期生效。超出成员上限时不能再邀请新成员，已有成员不受影响。
            """;

        public const string TicketReplies = """
            常见工单答复口径：
            - 忘记密码：请在登录页点“忘记密码”，按邮箱或手机验证码重置；租户管理员也可以在成员管理里为成员重置。
            - 收不到验证码：先确认手机号或邮箱填写正确，再检查垃圾邮件箱；仍收不到请提供账号与时间，我们查发送记录。
            - 账号被锁定：连续输错密码 5 次会锁定 30 分钟，到时自动解锁，管理员也可以手动解锁。
            - 导入成员失败：下载失败明细，按提示修正后重新导入；同一手机号或邮箱不能重复。
            - 页面打不开：请清理浏览器缓存后重试，并告诉我们出现问题的页面地址与时间。
            """;

        public const string SecurityWhitepaper = """
            数据安全白皮书（摘要）

            平台按租户隔离数据：共享库的租户数据按租户标识过滤，独立库租户的数据落在各自的数据库里。传输全程 TLS 加密，口令以加盐散列保存，第三方密钥经数据保护加密后入库。
            所有管理操作写入审计日志，敏感字段在日志里打码；平台运维人员进入租户须经租户授权的运维支持成员身份，进入与操作都有记录。
            """;

        public const string OpenApiGuide = """
            # 开放接口接入指南

            1. 在“API 凭据”里创建 AppKey 与 AppSecret，选择允许调用的权限范围。
            2. 每次请求带上 X-Access-Key、X-Timestamp、X-Nonce 与 X-Signature 四个请求头，签名算法为 HMAC-SHA256，签名串是请求方法、路径、时间戳、随机数与请求体摘要按换行拼接。
            3. 时间戳与服务器时间相差不能超过 5 分钟，随机数 5 分钟内不能重复。
            4. 调用频率按凭据限流，超出返回 429，响应头里带重试等待时间。
            5. 事件推送请在 Webhook 订阅里配置接收地址，并用订阅的签名密钥校验请求。
            """;

        public const string EmployeeHandbook = """
            员工手册（2026 版）

            第一章 总则
            本手册适用于公司全体正式员工、试用期员工与实习生。员工应遵守国家法律法规与公司各项制度，诚实守信、保守公司商业秘密。

            第二章 工作时间
            公司实行标准工时制，工作日 9:00—18:00，午休 12:00—13:00。研发与运维岗位可申请弹性工作时间，核心工作时段为 10:00—16:00。

            第三章 薪酬与福利
            薪资于每月 10 日发放。公司为员工缴纳五险一金，另提供补充医疗保险、年度体检与节日福利。入职满一年的员工享有带薪年假 5 天，此后每满一年增加 1 天，最多 15 天。

            第四章 绩效
            绩效每半年考核一次，结果分为 S、A、B、C 四档，作为调薪、晋升与年终奖的依据。

            第五章 行为规范
            员工应爱护公司财物，不得利用职务之便谋取私利；对外发表涉及公司的言论须经品牌部门同意。违反规定的，视情节给予警告、记过直至解除劳动合同。

            第六章 离职
            试用期员工提前 3 天、正式员工提前 30 天提出离职申请，按离职清单完成工作交接、资产归还与账号注销后办理离职手续。
            """;

        public const string Attendance = """
            考勤与请假制度

            一、考勤：员工每天通过移动办公 App 打卡上下班，外出办公须提前在系统里提交外出申请。月度迟到累计超过 3 次的，由部门负责人约谈。
            二、请假类型：年假、事假、病假、婚假、产假、陪产假与丧假。事假按日扣减工资，病假需提供医院证明。
            三、审批：3 天以内由直属上级审批，3 天以上还需部门负责人审批，5 天以上抄送人力资源部。请假须在系统里提前提交，紧急情况可事后 2 个工作日内补办。
            四、年假：当年年假须在次年 3 月 31 日前休完，逾期作废。
            """;

        public const string Travel = """
            差旅报销标准：
            1. 交通：高铁二等座、飞机经济舱；部门负责人及以上可乘高铁一等座。市内交通凭票实报实销，单日不超过 150 元。
            2. 住宿：一线城市每晚不超过 600 元，其他城市每晚不超过 450 元。
            3. 补助：出差补助每天 100 元，含餐费，不再另报餐票。
            4. 报销：出差结束后 15 天内在系统里提交报销单，附发票与行程单；发票抬头须为公司全称，税号正确。
            5. 超标部分须在报销单里说明原因，由部门负责人与财务负责人审批。
            """;

        public const string ItEquipment = """
            # IT 设备申领指南

            - 新员工入职当天由 IT 发放笔记本电脑、显示器与门禁卡，研发岗位配 32G 内存机型。
            - 设备损坏请在 IT 服务台提交工单，注明资产编号；人为损坏按折旧价赔偿。
            - 软件安装只能从公司软件中心获取，禁止安装来历不明的软件。
            - 离职时须归还全部设备，由 IT 核对资产编号后签字。
            """;

        public const string Onboarding = """
            新员工入职清单
            第 1 天：签署劳动合同，领取电脑与门禁卡，开通邮箱、移动办公与代码仓库账号。
            第 1 周：完成员工手册与信息安全规范学习并通过测试，与导师见面，了解团队目标。
            第 1 个月：完成岗位培训，在导师指导下完成第一项独立任务，参加新人座谈会。
            试用期末：提交转正述职，由部门负责人与人力资源部共同评估。
            """;

        public const string SalesFaq = """
            销售话术 FAQ
            问：你们和其他同类产品比有什么优势？
            答：我们的权限与多租户在后端统一执行，接口一份契约同时提供 HTTP、gRPC 与 MCP，二次开发不需要改前端权限代码。
            问：可以私有化部署吗？
            答：可以。企业版支持独立数据库与私有化部署，交付时提供部署手册与升级脚本。
            问：试用期多长？
            答：试用版 14 天，期间功能与专业版一致，转正后数据保留。
            """;

        public const string AnnualParty = """
            年会筹备方案
            时间：1 月 16 日（周五）18:30；地点：公司附近酒店宴会厅。
            分工：行政负责场地与餐饮，市场部负责节目与主持，人力资源部负责评优颁奖，财务部负责预算控制。
            预算：人均 400 元，奖品预算 3 万元。各部门节目在 12 月 31 日前报名，1 月 10 日彩排。
            """;

        public const string Infosec = """
            信息安全规范
            一、账号：禁止共用账号，口令至少 12 位并开启两步验证；离开工位须锁屏。
            二、数据：客户数据只能存放在公司系统里，禁止拷贝到个人设备或上传到外部网盘。
            三、外发：对外发送含客户信息的文件须加密，并经部门负责人审批。
            四、事件：发现疑似泄露、钓鱼邮件或异常登录，立即报告信息安全组。
            """;

        public const string OldTravel = """
            旧版差旅报销标准（已作废，仅供查阅历史单据）：住宿一线城市每晚不超过 500 元，其他城市不超过 350 元，出差补助每天 80 元。
            """;
    }
}
