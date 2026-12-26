// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.ComponentModel.DataAnnotations;
using XiHan.BasicApp.AI.Domain.Entities;
using XiHan.BasicApp.AI.Domain.Services;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.AI.Operations.McpServers;

/// <summary>
/// 外部 MCP 服务
/// </summary>
/// <remarks>
/// 密钥不回显，只说有没有
/// </remarks>
/// <param name="Id">主键</param>
/// <param name="Code">编码，也是工具名的前缀</param>
/// <param name="Name">名称</param>
/// <param name="Endpoint">地址</param>
/// <param name="Authentication">密钥放在哪</param>
/// <param name="ParameterName">请求头或地址参数的名字</param>
/// <param name="HasSecret">是否设了密钥</param>
/// <param name="TimeoutSeconds">单次调用超时（秒）</param>
/// <param name="AllowTenants">是否开放给租户</param>
/// <param name="Status">状态</param>
/// <param name="SyncedAt">上次拉取工具的时间（UTC）；没拉取过或改了地址之后为空</param>
/// <param name="ToolCount">工具数</param>
/// <param name="ApprovedToolCount">已放行的工具数</param>
/// <param name="Order">排序号</param>
/// <param name="Remark">备注</param>
/// <param name="ConcurrencyStamp">并发戳：修改与启停时原样交回</param>
/// <param name="CreatedAt">创建时间（UTC）</param>
/// <param name="ModifiedAt">修改时间（UTC）</param>
public sealed record McpServerResponse(
    Guid Id,
    string Code,
    string Name,
    string Endpoint,
    McpAuthentication Authentication,
    string? ParameterName,
    bool HasSecret,
    int TimeoutSeconds,
    bool AllowTenants,
    AiStatus Status,
    DateTimeOffset? SyncedAt,
    int ToolCount,
    int ApprovedToolCount,
    int Order,
    string? Remark,
    string ConcurrencyStamp,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ModifiedAt)
{
    /// <summary>
    /// 从实体投影
    /// </summary>
    /// <param name="server">外部 MCP 服务</param>
    /// <param name="counts">工具数</param>
    /// <returns>响应</returns>
    public static McpServerResponse From(SysAiMcpServer server, McpToolCounts counts)
    {
        ArgumentNullException.ThrowIfNull(server);
        return new McpServerResponse(
            server.Id,
            server.Code,
            server.Name,
            server.Endpoint,
            server.Authentication,
            server.ParameterName,
            !string.IsNullOrEmpty(server.Secret),
            server.TimeoutSeconds,
            server.AllowTenants,
            server.Status,
            server.SyncedAt,
            counts.Total,
            counts.Approved,
            server.Order,
            server.Remark,
            server.ConcurrencyStamp,
            server.CreatedAt,
            server.ModifiedAt);
    }
}

/// <summary>
/// 一个服务的工具数
/// </summary>
/// <param name="Total">全部</param>
/// <param name="Approved">已放行</param>
public readonly record struct McpToolCounts(int Total, int Approved);

/// <summary>
/// 测试连接的结果
/// </summary>
/// <param name="Success">是否连上并读到了工具清单</param>
/// <param name="Message">不通的原因；通了为空</param>
/// <param name="ElapsedMilliseconds">耗时（毫秒）</param>
/// <param name="ServerName">对方报的名称</param>
/// <param name="ServerVersion">对方报的版本</param>
/// <param name="ToolCount">对方提供的工具数</param>
public sealed record McpServerTestResponse(bool Success, string? Message, long ElapsedMilliseconds, string? ServerName, string? ServerVersion, int ToolCount);

/// <summary>
/// 拉取工具的结果
/// </summary>
/// <param name="Success">是否拉到了；不通时下面的数都是 0，库里的工具不动</param>
/// <param name="Message">不通的原因；通了为空</param>
/// <param name="Added">新增的，未放行</param>
/// <param name="Changed">说明、参数或只读声明变了的，退回未放行</param>
/// <param name="Removed">对方不再提供而删掉的</param>
/// <param name="Skipped">没收的：重名、名字或参数格式过长、超出数量</param>
public sealed record McpServerSyncResponse(bool Success, string? Message, int Added, int Changed, int Removed, int Skipped);

/// <summary>
/// <c>mcp-servers.get</c>、<c>test</c> 与 <c>sync</c> 的请求
/// </summary>
/// <param name="Id">服务 ID</param>
public sealed record McpServerIdRequest(Guid Id);

/// <summary>
/// <c>mcp-servers.create</c> 的请求
/// </summary>
/// <remarks>
/// 密钥加密存储，只收可打印的 ASCII 字符（要写进请求头或地址）
/// </remarks>
/// <param name="Code">编码（唯一，建后不可改）：小写字母、数字与 <c>-</c>，会成为工具名的前缀</param>
/// <param name="Name">名称</param>
/// <param name="Endpoint">地址：绝对的 http 或 https 地址</param>
/// <param name="Authentication">密钥放在哪</param>
/// <param name="ParameterName">请求头或地址参数的名字：放在这两处时必填</param>
/// <param name="Secret">密钥：选了要密钥时必填</param>
/// <param name="TimeoutSeconds">单次调用超时（秒），连接也算在内</param>
/// <param name="AllowTenants">是否开放给租户；关着时只有平台一侧的提问能用</param>
/// <param name="Status">初始状态</param>
/// <param name="Order">排序号</param>
/// <param name="Remark">备注</param>
public sealed record CreateMcpServerRequest(
    [Required, StringLength(32, MinimumLength = 1), RegularExpression("^[a-z0-9][a-z0-9-]{0,31}$")] string Code,
    [Required, StringLength(200, MinimumLength = 1)] string Name,
    [Required, StringLength(500, MinimumLength = 1)] string Endpoint,
    McpAuthentication Authentication = McpAuthentication.None,
    [StringLength(100), RegularExpression("^[A-Za-z0-9][A-Za-z0-9._-]{0,99}$")] string? ParameterName = null,
    [StringLength(1000), RegularExpression("^[\\x20-\\x7E]*$")] string? Secret = null,
    [Range(1, 300)] int TimeoutSeconds = 30,
    bool AllowTenants = false,
    AiStatus Status = AiStatus.Active,
    [Range(0, int.MaxValue)] int Order = 0,
    [StringLength(500)] string? Remark = null) : IValidatableObject
{
    /// <inheritdoc />
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => McpServerRules.Validate(Name, Endpoint, Authentication, ParameterName);
}

/// <summary>
/// <c>mcp-servers.update</c> 的请求
/// </summary>
/// <remarks>
/// 编码不可改；密钥留空即保留原密钥；启停走 <c>set-status</c>。并发戳与当前的不同即冲突（框架仓储判定）
/// </remarks>
/// <param name="Id">服务 ID</param>
/// <param name="ConcurrencyStamp">读到的并发戳</param>
/// <param name="Name">名称</param>
/// <param name="Endpoint">地址：绝对的 http 或 https 地址；改了就要重新填写密钥，工具也退回未放行</param>
/// <param name="Authentication">密钥放在哪；改成不需要密钥时原密钥删掉</param>
/// <param name="ParameterName">请求头或地址参数的名字：放在这两处时必填</param>
/// <param name="Secret">密钥，留空即不改</param>
/// <param name="TimeoutSeconds">单次调用超时（秒），连接也算在内</param>
/// <param name="AllowTenants">是否开放给租户；关着时只有平台一侧的提问能用</param>
/// <param name="Order">排序号</param>
/// <param name="Remark">备注</param>
public sealed record UpdateMcpServerRequest(
    Guid Id,
    [Required, StringLength(64, MinimumLength = 1)] string ConcurrencyStamp,
    [Required, StringLength(200, MinimumLength = 1)] string Name,
    [Required, StringLength(500, MinimumLength = 1)] string Endpoint,
    McpAuthentication Authentication = McpAuthentication.None,
    [StringLength(100), RegularExpression("^[A-Za-z0-9][A-Za-z0-9._-]{0,99}$")] string? ParameterName = null,
    [StringLength(1000), RegularExpression("^[\\x20-\\x7E]*$")] string? Secret = null,
    [Range(1, 300)] int TimeoutSeconds = 30,
    bool AllowTenants = false,
    [Range(0, int.MaxValue)] int Order = 0,
    [StringLength(500)] string? Remark = null) : IValidatableObject
{
    /// <inheritdoc />
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => McpServerRules.Validate(Name, Endpoint, Authentication, ParameterName);
}

/// <summary>
/// <c>mcp-servers.set-status</c> 的请求
/// </summary>
/// <param name="Id">服务 ID</param>
/// <param name="ConcurrencyStamp">读到的并发戳</param>
/// <param name="Status">目标状态</param>
/// <param name="Remark">操作备注：给了即替换备注，不给保留原备注</param>
public sealed record SetMcpServerStatusRequest(
    Guid Id,
    [Required, StringLength(64, MinimumLength = 1)] string ConcurrencyStamp,
    AiStatus Status,
    [StringLength(500)] string? Remark = null);

/// <summary>
/// <c>mcp-servers.delete</c> 的请求：集合入参
/// </summary>
/// <param name="Ids">服务 ID，1 到 100 个</param>
public sealed record McpServerIdsRequest([Required, MinLength(1), MaxLength(100)] IReadOnlyList<Guid> Ids);

/// <summary>
/// 新建与修改共用的跨字段校验
/// </summary>
internal static class McpServerRules
{
    /// <summary>
    /// 校验名称、地址与参数名
    /// </summary>
    /// <param name="name">名称</param>
    /// <param name="endpoint">地址</param>
    /// <param name="authentication">密钥放在哪</param>
    /// <param name="parameterName">请求头或地址参数的名字</param>
    /// <returns>不合格的各项</returns>
    public static IEnumerable<ValidationResult> Validate(string name, string endpoint, McpAuthentication authentication, string? parameterName)
    {
        // 只有空白的也算没填
        if (string.IsNullOrWhiteSpace(name))
        {
            yield return new ValidationResult(AIMessages.FieldBlank.L(), [nameof(CreateMcpServerRequest.Name)]);
        }

        if (!AiMcpServerService.IsEndpoint(endpoint))
        {
            yield return new ValidationResult(AIMessages.ProviderEndpointInvalid.L(), [nameof(CreateMcpServerRequest.Endpoint)]);
        }

        // 放在自定义的请求头或地址参数里，得知道叫什么
        if (authentication is McpAuthentication.Header or McpAuthentication.Query && string.IsNullOrWhiteSpace(parameterName))
        {
            yield return new ValidationResult(AIMessages.McpParameterNameRequired.L(), [nameof(CreateMcpServerRequest.ParameterName)]);
        }

        // 填了但不能当请求头用
        if (authentication == McpAuthentication.Header && !string.IsNullOrWhiteSpace(parameterName) && !AiMcpServerService.IsHeaderName(parameterName))
        {
            yield return new ValidationResult(AIMessages.McpHeaderNameInvalid.L(("name", parameterName)), [nameof(CreateMcpServerRequest.ParameterName)]);
        }
    }
}
