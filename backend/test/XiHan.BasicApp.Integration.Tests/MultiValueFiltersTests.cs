// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text.Json;
using XiHan.BasicApp.Auditing;
using XiHan.BasicApp.Chat;
using XiHan.BasicApp.Chat.Domain.Entities;
using XiHan.BasicApp.Contracts.Auditing;
using XiHan.BasicApp.Contracts.Settings;
using XiHan.BasicApp.Identity;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.BasicApp.Maintenance;
using XiHan.BasicApp.Maintenance.Operations.Versions;
using XiHan.BasicApp.Notification;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.BasicApp.Reporting;
using XiHan.BasicApp.Reporting.Domain.Entities;
using XiHan.BasicApp.Runtime.Queries;
using XiHan.BasicApp.Settings;
using XiHan.BasicApp.Settings.Domain.Entities;
using XiHan.BasicApp.Tenancy;
using XiHan.BasicApp.Tenancy.Domain.Entities;
using XiHan.BasicApp.Workflow;
using XiHan.Framework.Scheduling.Abstractions.Jobs;
using XiHan.Framework.Scheduling.Abstractions.Schedules;
using XiHan.Framework.Workflow.Abstractions.Instances;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证列表的状态与类型一次可以筛多个
/// </summary>
/// <remarks>
/// 每个字段都接受逗号隔开的多个名称，选全部等于不筛；有一个不认识整条拒绝，不悄悄漏掉那一项
/// </remarks>
public sealed class MultiValueFiltersTests : IDisposable
{
    // 行上可以没有值的字段：没挂触发器的作业、还没结束的通话
    private static readonly string[] _optional = ["kind", "endReason"];

    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    /// <summary>
    /// 能多选的字段：操作路径、字段、全部取值、不支持时的错误码
    /// </summary>
    private static IEnumerable<(string Path, string Field, string[] Names, string Error)> Fields()
        =>
        [
            ("tenants:list", "status", Enum.GetNames<TenantStatus>(), TenancyErrors.QueryUnsupported),
            ("users:list", "status", Enum.GetNames<UserStatus>(), IdentityErrors.QueryUnsupported),
            ("users:list", "gender", Enum.GetNames<UserGender>(), IdentityErrors.QueryUnsupported),
            ("configs:list", "dataType", Enum.GetNames<ConfigDataType>(), SettingsErrors.QueryUnsupported),
            ("numbering-rules:list", "resetCycle", Enum.GetNames<NumberingResetCycle>(), SettingsErrors.QueryUnsupported),
            ("reports:list", "bodyType", Enum.GetNames<ReportBodyType>(), ReportingErrors.QueryUnsupported),
            ("versions:list", "status", Enum.GetNames<SchemaVersionStatus>(), MaintenanceErrors.QueryUnsupported),
            ("jobs:list", "source", Enum.GetNames<JobSource>(), MaintenanceErrors.QueryUnsupported),
            ("jobs:list", "kind", Enum.GetNames<JobScheduleKind>(), MaintenanceErrors.QueryUnsupported),
            ("condition-hits:list", "phase", Enum.GetNames<ConditionHitPhase>(), AuditingErrors.FilterValueInvalid),
            ("chat-audit:list", "messageType", Enum.GetNames<ChatMessageType>(), ChatErrors.QueryUnsupported),
            ("chat-audit:list-calls", "media", Enum.GetNames<ChatCallMedia>(), ChatErrors.QueryUnsupported),
            ("chat-audit:list-calls", "status", Enum.GetNames<ChatCallStatus>(), ChatErrors.QueryUnsupported),
            ("chat-audit:list-calls", "endReason", Enum.GetNames<ChatCallEndReason>(), ChatErrors.QueryUnsupported),
            ("telegram-chat-bindings:list", "status", Enum.GetNames<TelegramChatBindingStatus>(), NotificationErrors.QueryUnsupported),
            ("workflow-instances:list", "status", Enum.GetNames<WorkflowInstanceStatus>(), WorkflowErrors.QueryUnsupported),
            ("approvals:list-started", "status", Enum.GetNames<WorkflowInstanceStatus>(), WorkflowErrors.QueryUnsupported),
        ];

    private static string Body(string field, string value)
        => JsonSerializer.Serialize(new { filters = new[] { new { field, @operator = "in", value } } });

    private static async Task<int> TotalAsync(BasicAppTestServer server, string token, string path, string body)
    {
        var (response, json) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/{path}", body, token));
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{path} {body} → {(int)response.StatusCode} {json}");
        return json.GetProperty("total").GetInt32();
    }

    [Fact]
    public async Task EveryStatusAndKindFilter_TakesSeveralNames_AndRefusesUnknownOnes()
    {
        var (server, platform, _) = await SettingsTestHost.StartAsync(_database.ConnectionString);
        await using var running = server;
        var filled = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (path, field, names, error) in Fields())
        {
            var all = await TotalAsync(server, platform, path, "{}");
            if (all > 0)
            {
                filled.Add(path);
            }

            // 选全部等于不筛（没有值的行除外）；大小写与空格不影响
            var every = await TotalAsync(server, platform, path, Body(field, string.Join(',', names)));
            Assert.True(every == all || (every < all && _optional.Contains(field)), $"{path} {field}: {every} / {all}");
            Assert.Equal(every, await TotalAsync(server, platform, path, Body(field, string.Join(" , ", names).ToLowerInvariant())));

            // 有一个不认识、写成数字或一个都没给，整条拒绝
            foreach (var value in new[] { $"{names[0]},Nope", $"{names[0]},1", "," })
            {
                var (refused, body) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/{path}", Body(field, value), platform));
                Assert.Equal((path, value, HttpStatusCode.BadRequest, error), (path, value, refused.StatusCode, body.GetProperty("code").GetString()));
            }
        }

        // 新库就有数据的这几个，说明上面比的不是空表
        Assert.Superset(new HashSet<string>(["tenants:list", "users:list", "configs:list", "jobs:list"], StringComparer.Ordinal), filled);

        // 选一部分只出这一部分
        foreach (var (key, type, value) in new[] { ("probe.number", "Number", "1"), ("probe.boolean", "Boolean", "true"), ("probe.json", "Json", "{}") })
        {
            var (created, createdBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/configs", JsonSerializer.Serialize(new { key, name = key, group = "probe", dataType = type, value }), platform));
            Assert.True(created.StatusCode == HttpStatusCode.Created, createdBody.ToString());
        }

        var numbers = await TotalAsync(server, platform, "configs:list", Body("dataType", "Number"));
        var switches = await TotalAsync(server, platform, "configs:list", Body("dataType", "Boolean"));
        Assert.True(numbers > 0 && switches > 0);
        Assert.Equal(numbers + switches, await TotalAsync(server, platform, "configs:list", Body("dataType", "Number,Boolean")));
    }

    [Fact]
    public void Names_AreParsedTogether_OrNotAtAll()
    {
        Assert.Equal([TenantStatus.Active, TenantStatus.Expired], FilterEnums.Of<TenantStatus>(" active , Expired,"));
        foreach (var value in new[] { "", " , ", "Active,Nope", "0", "Active,1", "99" })
        {
            Assert.Null(FilterEnums.Of<TenantStatus>(value));
        }
    }
}
