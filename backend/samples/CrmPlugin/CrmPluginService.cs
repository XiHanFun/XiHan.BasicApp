// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Google.Protobuf;
using Grpc.Core;
using XiHan.Framework.Plugins.Protocol.V1;
using Status = XiHan.Framework.Plugins.Protocol.V1.Status;

namespace CrmPlugin;

/// <summary>
/// 插件服务：握手、生命周期、健康、客户与折扣申请的操作
/// </summary>
/// <remarks>
/// 操作的租户取宿主随调用交来的 Baggage <c>xihan.tenant</c>，调用方取 <c>xihan.principal</c>；失败只给错误码、消息键与参数，文案由宿主按握手的消息目录翻译成调用方的语言
/// 折扣申请走宿主的审批：提交时回调宿主发起审批，宿主在审批详情里取单据、走到结论与中止时回写。订阅宿主的公开事件「建了用户」，记成客户管理的动态
/// </remarks>
/// <param name="state">生命周期状态</param>
/// <param name="customers">客户</param>
/// <param name="discounts">折扣申请</param>
/// <param name="host">回调宿主的客户端</param>
/// <param name="activities">动态</param>
/// <param name="lifetime">进程生命周期</param>
internal sealed class CrmPluginService(PluginState state, CustomerStore customers, DiscountStore discounts, HostCallbacks host, ActivityStore activities, IHostApplicationLifetime lifetime) : Plugin.PluginBase
{
    /// <summary>
    /// 列出客户
    /// </summary>
    public const string ListOperation = "crm-customers.list";

    /// <summary>
    /// 新建客户
    /// </summary>
    public const string CreateOperation = "crm-customers.create";

    /// <summary>
    /// 修改客户
    /// </summary>
    public const string UpdateOperation = "crm-customers.update";

    /// <summary>
    /// 删除客户
    /// </summary>
    public const string DeleteOperation = "crm-customers.delete";

    /// <summary>
    /// 最近的客户：工作台小组件的取数操作，不对外发布
    /// </summary>
    public const string RecentOperation = "crm-customers.recent";

    /// <summary>
    /// 列出折扣申请
    /// </summary>
    public const string DiscountListOperation = "crm-discounts.list";

    /// <summary>
    /// 提交折扣申请：建单并回调宿主发起审批
    /// </summary>
    public const string DiscountCreateOperation = "crm-discounts.create";

    /// <summary>
    /// 审批详情里的单据数据（审批回调，不对外发布）
    /// </summary>
    public const string DiscountDataOperation = "crm-discounts.approval-data";

    /// <summary>
    /// 审批结论回写（审批回调，不对外发布）
    /// </summary>
    public const string DiscountOutcomeOperation = "crm-discounts.approval-outcome";

    /// <summary>
    /// 审批中止回写（审批回调，不对外发布）
    /// </summary>
    public const string DiscountAbortedOperation = "crm-discounts.approval-aborted";

    /// <summary>
    /// 列出动态
    /// </summary>
    public const string ActivitiesOperation = "crm-activities.list";

    /// <summary>
    /// 订阅的公开事件：宿主里建了一个用户
    /// </summary>
    public const string UserCreatedTopic = "basicapp.identity.user-created";

    /// <summary>
    /// 竞争订阅：宿主的多个实例里只有一个把事件交给插件
    /// </summary>
    private const string Competing = "competing";

    /// <summary>
    /// 折扣申请的审批业务码（流程定义名）
    /// </summary>
    public const string DiscountBusiness = "crm.discount";

    /// <summary>
    /// 宿主发起审批的回调操作
    /// </summary>
    private const string StartApprovalOperation = "plugin-approvals.start";

    /// <summary>
    /// 小组件列出的客户数
    /// </summary>
    private const int RecentCount = 5;

    /// <summary>
    /// 折扣的上限（百分比）
    /// </summary>
    private const int MaxPercent = 50;

    /// <summary>
    /// 租户的 Baggage 键
    /// </summary>
    private const string TenantKey = "xihan.tenant";

    /// <summary>
    /// 调用方的 Baggage 键
    /// </summary>
    private const string PrincipalKey = "xihan.principal";

    /// <summary>
    /// 一张折扣申请的 JSON Schema
    /// </summary>
    private const string DiscountSchema = """{"type":"object","properties":{"id":{"type":"string","format":"uuid"},"customer":{"type":"string"},"percent":{"type":"integer"},"status":{"type":"string"}},"required":["id","customer","percent","status"]}""";

    /// <summary>
    /// 插件声明的全部操作
    /// </summary>
    private static readonly HashSet<string> _operations = new(StringComparer.Ordinal)
    {
        ListOperation, CreateOperation, UpdateOperation, DeleteOperation, RecentOperation,
        DiscountListOperation, DiscountCreateOperation, DiscountDataOperation, DiscountOutcomeOperation, DiscountAbortedOperation,
        ActivitiesOperation,
    };

    /// <summary>
    /// 一个客户的 JSON Schema
    /// </summary>
    private const string CustomerSchema = """{"type":"object","properties":{"id":{"type":"string","format":"uuid"},"name":{"type":"string"},"email":{"type":["string","null"]}},"required":["id","name"]}""";

    /// <inheritdoc />
    public override Task<HandshakeResponse> Handshake(HandshakeRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!request.ProtocolVersions.Contains(1u))
        {
            throw new RpcException(new Grpc.Core.Status(StatusCode.FailedPrecondition, "No common protocol version."));
        }

        if (!state.TryAdvance(LifecycleState.Declared, LifecycleState.Resolved))
        {
            throw OutOfOrder("Handshake");
        }

        var response = new HandshakeResponse
        {
            ProtocolVersion = 1,
            Primitives = 1,
            Manifest = state.ManifestJson,
            Sdk = new SdkInfo { Name = "CrmPlugin", Version = "1.0.0", Language = "csharp" },
        };
        response.Operations.Add(new OperationDeclaration
        {
            Id = ListOperation,
            Stability = "experimental",
            Expose = { "http" },
            Permission = "crm.crm-customers.read",
            RequestSchema = """{"type":"object","properties":{}}""",
            ResponseSchema = $$$"""{"type":"object","properties":{"items":{"type":"array","items":{{{CustomerSchema}}}}},"required":["items"]}""",
        });
        response.Operations.Add(new OperationDeclaration
        {
            Id = CreateOperation,
            Stability = "experimental",
            Expose = { "http" },
            Permission = "crm.crm-customers.create",
            RequestSchema = """{"type":"object","properties":{"name":{"type":"string","maxLength":64},"email":{"type":["string","null"],"maxLength":128}},"required":["name"]}""",
            ResponseSchema = CustomerSchema,
        });
        response.Operations.Add(new OperationDeclaration
        {
            Id = UpdateOperation,
            Stability = "experimental",
            Expose = { "http" },
            Permission = "crm.crm-customers.update",
            RequestSchema = """{"type":"object","properties":{"id":{"type":"string","format":"uuid"},"name":{"type":"string","maxLength":64},"email":{"type":["string","null"],"maxLength":128}},"required":["id","name"]}""",
            ResponseSchema = CustomerSchema,
        });
        response.Operations.Add(new OperationDeclaration
        {
            Id = DeleteOperation,
            Stability = "experimental",
            Expose = { "http" },
            Permission = "crm.crm-customers.delete",
            RequestSchema = """{"type":"object","properties":{"id":{"type":"string","format":"uuid"}},"required":["id"]}""",
            ResponseSchema = """{"type":"object","properties":{}}""",
        });
        response.Operations.Add(new OperationDeclaration
        {
            Id = RecentOperation,
            Stability = "experimental",
            Permission = "crm.crm-customers.read",
            RequestSchema = """{"type":"object","properties":{"days":{"type":"integer"},"offset":{"type":"integer"}}}""",
            ResponseSchema = """{"type":"object","properties":{"value":{"type":"integer"},"items":{"type":"array","items":{"type":"object","properties":{"id":{"type":"string"},"title":{"type":"string"},"kind":{"type":["string","null"]},"link":{"type":"string"}}}}},"required":["value","items"]}""",
        });
        response.Operations.Add(new OperationDeclaration
        {
            Id = DiscountListOperation,
            Stability = "experimental",
            Expose = { "http" },
            Permission = "crm.crm-discounts.read",
            RequestSchema = """{"type":"object","properties":{}}""",
            ResponseSchema = $$$"""{"type":"object","properties":{"items":{"type":"array","items":{{{DiscountSchema}}}}},"required":["items"]}""",
        });
        response.Operations.Add(new OperationDeclaration
        {
            Id = DiscountCreateOperation,
            Stability = "experimental",
            Expose = { "http" },
            Permission = "crm.crm-discounts.create",
            RequestSchema = """{"type":"object","properties":{"customer":{"type":"string","maxLength":64},"percent":{"type":"integer"}},"required":["customer","percent"]}""",
            ResponseSchema = DiscountSchema,
        });

        // 审批回调只给宿主以调用方的凭据调：不对外发布、不要权限码（宿主加载后核对）
        response.Operations.Add(new OperationDeclaration
        {
            Id = DiscountDataOperation,
            Stability = "experimental",
            RequestSchema = """{"type":"object","properties":{"businessId":{"type":"string"}},"required":["businessId"]}""",
            ResponseSchema = DiscountSchema,
        });
        response.Operations.Add(new OperationDeclaration
        {
            Id = DiscountOutcomeOperation,
            Stability = "experimental",
            RequestSchema = """{"type":"object","properties":{"businessId":{"type":"string"},"instanceId":{"type":"string"},"outcome":{"type":"string"}},"required":["businessId","outcome"]}""",
            ResponseSchema = """{"type":"object","properties":{}}""",
        });
        response.Operations.Add(new OperationDeclaration
        {
            Id = DiscountAbortedOperation,
            Stability = "experimental",
            RequestSchema = """{"type":"object","properties":{"businessId":{"type":"string"},"instanceId":{"type":"string"},"status":{"type":"string"},"reason":{"type":["string","null"]}},"required":["businessId","status"]}""",
            ResponseSchema = """{"type":"object","properties":{}}""",
        });
        response.Operations.Add(new OperationDeclaration
        {
            Id = ActivitiesOperation,
            Stability = "experimental",
            Expose = { "http" },
            Permission = "crm.crm-customers.read",
            RequestSchema = """{"type":"object","properties":{}}""",
            ResponseSchema = """{"type":"object","properties":{"items":{"type":"array","items":{"type":"object","properties":{"id":{"type":"string"},"kind":{"type":"string"},"userName":{"type":"string"},"displayName":{"type":"string"},"at":{"type":"string"}}}}},"required":["items"]}""",
        });

        // 公开事件要平台批准（旁挂清单的 events）且只能竞争订阅
        response.Subscriptions.Add(new Subscription { Topic = UserCreatedTopic, Mode = Competing });
        response.Catalogs.Add(CrmCatalog.Create());
        return Task.FromResult(response);
    }

    /// <inheritdoc />
    public override Task<ConfigureResponse> Configure(ConfigureRequest request, ServerCallContext context)
        => state.TryAdvance(LifecycleState.Resolved, LifecycleState.Configured)
            ? Task.FromResult(new ConfigureResponse { Status = Ok() })
            : throw OutOfOrder("Configure");

    /// <inheritdoc />
    public override Task<StartResponse> Start(StartRequest request, ServerCallContext context)
        => state.TryAdvance(LifecycleState.Configured, LifecycleState.Ready)
            ? Task.FromResult(new StartResponse { Status = Ok() })
            : throw OutOfOrder("Start");

    /// <inheritdoc />
    public override Task<StopResponse> Stop(StopRequest request, ServerCallContext context)
    {
        if (!state.TryStop())
        {
            throw OutOfOrder("Stop");
        }

        // 先应答，再退出进程
        _ = Task.Run(async () =>
        {
            await Task.Delay(100).ConfigureAwait(false);
            lifetime.StopApplication();
        });
        return Task.FromResult(new StopResponse { Status = Ok() });
    }

    /// <inheritdoc />
    public override Task<HealthResponse> Health(HealthRequest request, ServerCallContext context) => Task.FromResult(CurrentHealth());

    /// <inheritdoc />
    public override async Task WatchHealth(HealthRequest request, IServerStreamWriter<HealthResponse> responseStream, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(responseStream);
        ArgumentNullException.ThrowIfNull(context);
        // 健康只在启停时变化：先发一次当前状态，之后保持连接直到宿主取消或进程停止
        using var stopping = CancellationTokenSource.CreateLinkedTokenSource(context.CancellationToken, lifetime.ApplicationStopping);
        await responseStream.WriteAsync(CurrentHealth(), stopping.Token).ConfigureAwait(false);
        try
        {
            await Task.Delay(Timeout.Infinite, stopping.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // 宿主取消或进程停止：正常结束流
        }
    }

    /// <inheritdoc />
    public override async Task<InvokeResponse> Invoke(InvokeRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 没声明过的操作是宿主调错了，按协议错误拒绝，不算业务失败
        if (!_operations.Contains(request.Operation))
        {
            throw new RpcException(new Grpc.Core.Status(StatusCode.Unimplemented, $"Operation '{request.Operation}' is not served by this plugin."));
        }

        // 还没启动好或已经停止：不接业务调用，以业务失败告诉宿主暂不可用
        if (state.State != LifecycleState.Ready)
        {
            return new InvokeResponse { Status = Failure("PLUGINS_UNAVAILABLE_001", "plugins.process.unavailable", new JsonObject { ["id"] = "xihan.samples.crm", ["state"] = state.State.ToString() }) };
        }

        // 租户只认宿主随调用交来的，没有即平台一侧
        var tenant = request.Metadata?.Baggage.TryGetValue(TenantKey, out var value) == true ? value : string.Empty;
        var payload = request.Payload.IsEmpty ? [] : JsonNode.Parse(request.Payload.ToStringUtf8())?.AsObject() ?? [];
        // 按操作 ID 分派；审批回调先按单据 ID 找到申请再处理，没声明的操作上面已经挡掉，落到最后一支的只有审批中止
        return request.Operation switch
        {
            ListOperation => Success(new JsonObject { ["items"] = new JsonArray([.. customers.List(tenant).Select(ToJson)]) }),
            RecentOperation => Recent(tenant),
            CreateOperation => Create(tenant, payload),
            UpdateOperation => Update(tenant, payload),
            DeleteOperation => Delete(tenant, payload),
            DiscountListOperation => Success(new JsonObject { ["items"] = new JsonArray([.. discounts.List(tenant).Select(ToJson)]) }),
            ActivitiesOperation => Success(new JsonObject { ["items"] = new JsonArray([.. activities.List(tenant).Select(ToJson)]) }),
            DiscountCreateOperation => await SubmitAsync(tenant, payload, request.Metadata, context.CancellationToken).ConfigureAwait(false),
            DiscountDataOperation => DiscountOf(tenant, payload, static (_, discount) => Success(ToJson(discount))),
            DiscountOutcomeOperation => DiscountOf(tenant, payload, (id, _) => Decide(tenant, id, payload)),
            _ => DiscountOf(tenant, payload, (id, discount) => Abort(tenant, id, discount)),
        };
    }

    /// <inheritdoc />
    public override Task<HandleEventResponse> HandleEvent(HandleEventRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);

        // 核对顺序：会话令牌（拦截器）→ 信封与方式 → 订阅 → 是否可服务（invocation.md §4）
        if (request.Envelope is not { } envelope || request.Mode is not ("" or Competing or "broadcast"))
        {
            throw new RpcException(new Grpc.Core.Status(StatusCode.InvalidArgument, "HandleEvent needs an envelope and a mode of 'competing' or 'broadcast'."));
        }

        var mode = request.Mode.Length == 0 ? Competing : request.Mode;
        if (envelope.Topic != UserCreatedTopic || mode != Competing)
        {
            return Task.FromResult(new HandleEventResponse { Status = Failure("KERNEL_NOTFOUND_001", "plugins.event.unsubscribed", new JsonObject { ["id"] = "xihan.samples.crm", ["topic"] = envelope.Topic, ["type"] = envelope.Type, ["mode"] = mode }) });
        }

        if (state.State != LifecycleState.Ready)
        {
            return Task.FromResult(new HandleEventResponse { Status = Failure("PLUGINS_UNAVAILABLE_001", "plugins.process.unavailable", new JsonObject { ["id"] = "xihan.samples.crm", ["state"] = state.State.ToString() }) });
        }

        // 动态按事件发生时的租户记（信封的租户随元数据交来，平台代租户建的用户在平台一侧）
        var tenant = request.Metadata?.Baggage.TryGetValue(TenantKey, out var value) == true ? value : string.Empty;
        var data = JsonNode.Parse(envelope.Data.ToStringUtf8())?.AsObject() ?? [];
        var at = DateTimeOffset.TryParse(envelope.Time, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time) ? time : DateTimeOffset.UtcNow;
        activities.Add(tenant, new Activity(envelope.Id, "user-joined", data["userName"]?.GetValue<string>() ?? string.Empty, data["displayName"]?.GetValue<string>() ?? string.Empty, at));
        return Task.FromResult(new HandleEventResponse { Status = Ok() });
    }

    /// <summary>
    /// 提交折扣申请并回调宿主发起审批
    /// </summary>
    /// <remarks>
    /// 先建成待审批，再以提交人的名义发起；发起失败即撤销提交，把宿主的失败原样交回
    /// </remarks>
    /// <param name="tenant">租户，平台一侧为空串</param>
    /// <param name="payload">请求：客户名称与折扣百分比</param>
    /// <param name="metadata">收到的调用元数据：发起人从里面取，并原样转发给宿主</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>建好的申请；校验不过或宿主没发起审批即失败</returns>
    private async Task<InvokeResponse> SubmitAsync(string tenant, JsonObject payload, InvocationMetadata? metadata, CancellationToken cancellationToken)
    {
        var customer = (payload["customer"]?.GetValue<string>() ?? string.Empty).Trim();
        var percent = payload["percent"]?.GetValue<int>() ?? 0;
        if (customer.Length == 0)
        {
            return new InvokeResponse { Status = Failure("CRM_VALIDATION_001", "crm.customer.name_required", null) };
        }

        if (percent is < 1 or > MaxPercent)
        {
            return new InvokeResponse { Status = Failure("CRM_VALIDATION_002", "crm.discount.percent_out_of_range", new JsonObject { ["max"] = MaxPercent }) };
        }

        // 发起人是调用方：宿主随调用交来认证过的主体 ID，回调本身以插件身份执行
        if (metadata?.Baggage.TryGetValue(PrincipalKey, out var principal) != true || !Guid.TryParse(principal, out var submitter))
        {
            return new InvokeResponse { Status = Failure("CRM_VALIDATION_003", "crm.discount.submitter_unknown", null) };
        }

        var discount = discounts.Create(tenant, customer, percent, principal);
        var started = await host.InvokeAsync(StartApprovalOperation, new JsonObject
        {
            ["businessCode"] = DiscountBusiness,
            ["businessId"] = discount.Id.ToString("D"),
            ["title"] = $"{customer} {percent}%",
            ["starterId"] = submitter.ToString("D"),
            ["variables"] = new JsonObject { ["percent"] = percent },
        }, metadata, cancellationToken).ConfigureAwait(false);
        if (started.Status is not { Ok: true })
        {
            discounts.Remove(tenant, discount.Id);
            return new InvokeResponse { Status = started.Status };
        }

        return Success(ToJson(discount));
    }

    /// <summary>
    /// 按请求里的单据 ID 找本租户的申请，找不到即失败
    /// </summary>
    /// <param name="tenant">租户，平台一侧为空串</param>
    /// <param name="payload">请求，单据 ID 在 <c>businessId</c></param>
    /// <param name="then">找到之后怎么处理</param>
    /// <returns>处理的应答；找不到即 <c>CRM_NOTFOUND_002</c></returns>
    private InvokeResponse DiscountOf(string tenant, JsonObject payload, Func<Guid, Discount, InvokeResponse> then)
    {
        var text = payload["businessId"]?.GetValue<string>() ?? string.Empty;
        return Guid.TryParse(text, out var id) && discounts.Find(tenant, id) is { } discount
            ? then(id, discount)
            : new InvokeResponse { Status = Failure("CRM_NOTFOUND_002", "crm.discount.not_found", new JsonObject { ["id"] = text }) };
    }

    /// <summary>
    /// 结论回写：<c>approved</c> 即通过，其余即驳回
    /// </summary>
    /// <remarks>
    /// 重试时再调，同一结论幂等
    /// </remarks>
    /// <param name="tenant">租户，平台一侧为空串</param>
    /// <param name="id">申请 ID</param>
    /// <param name="payload">请求，结论在 <c>outcome</c></param>
    /// <returns>空的成功应答</returns>
    private InvokeResponse Decide(string tenant, Guid id, JsonObject payload)
    {
        var outcome = payload["outcome"]?.GetValue<string>();
        discounts.SetStatus(tenant, id, outcome == "approved" ? "approved" : "rejected");
        return Success(new JsonObject());
    }

    /// <summary>
    /// 中止回写：还待审批的置为已撤回
    /// </summary>
    /// <param name="tenant">租户，平台一侧为空串</param>
    /// <param name="id">申请 ID</param>
    /// <param name="discount">找到的申请，看它现在的状态</param>
    /// <returns>空的成功应答，状态没改也算成功</returns>
    private InvokeResponse Abort(string tenant, Guid id, Discount discount)
    {
        // 已经有结论的保持原样，中止晚到也不覆盖它
        if (discount.Status == "pending")
        {
            discounts.SetStatus(tenant, id, "withdrawn");
        }

        return Success(new JsonObject());
    }

    /// <summary>
    /// 最近的客户：总数与最后加进来的几位，与内置列表小组件同一形状
    /// </summary>
    /// <param name="tenant">租户，平台一侧为空串</param>
    /// <returns><c>value</c> 是客户总数，<c>items</c> 是列出的几位</returns>
    private InvokeResponse Recent(string tenant)
    {
        var all = customers.List(tenant);
        // 列表按名称排，这里另按加进来的次序倒着取
        var items = all.OrderByDescending(static c => c.Sequence).Take(RecentCount).Select(static c => (JsonNode)new JsonObject
        {
            ["id"] = c.Id.ToString(),
            ["title"] = c.Name,
            ["kind"] = c.Email,
            ["link"] = "/plugins/crm/customers",
        });
        return Success(new JsonObject { ["value"] = all.Count, ["items"] = new JsonArray([.. items]) });
    }

    /// <summary>
    /// 新建客户：名称去掉首尾空白后不能为空
    /// </summary>
    /// <param name="tenant">租户，平台一侧为空串</param>
    /// <param name="payload">请求：名称与可不填的邮箱</param>
    /// <returns>建好的客户；名称为空即 <c>CRM_VALIDATION_001</c></returns>
    private InvokeResponse Create(string tenant, JsonObject payload)
    {
        var name = (payload["name"]?.GetValue<string>() ?? string.Empty).Trim();
        if (name.Length == 0)
        {
            return new InvokeResponse { Status = Failure("CRM_VALIDATION_001", "crm.customer.name_required", null) };
        }

        var email = payload["email"]?.GetValue<string>();
        return Success(ToJson(customers.Create(tenant, name, string.IsNullOrWhiteSpace(email) ? null : email.Trim())));
    }

    /// <summary>
    /// 修改客户：只改得到本租户的，名称同样不能为空
    /// </summary>
    /// <param name="tenant">租户，平台一侧为空串</param>
    /// <param name="payload">请求：客户 ID、名称与可不填的邮箱</param>
    /// <returns>改后的客户；名称为空即 <c>CRM_VALIDATION_001</c>，这个租户下没有它即 <c>CRM_NOTFOUND_001</c></returns>
    private InvokeResponse Update(string tenant, JsonObject payload)
    {
        var text = payload["id"]?.GetValue<string>() ?? string.Empty;
        var name = (payload["name"]?.GetValue<string>() ?? string.Empty).Trim();
        if (name.Length == 0)
        {
            return new InvokeResponse { Status = Failure("CRM_VALIDATION_001", "crm.customer.name_required", null) };
        }

        var email = payload["email"]?.GetValue<string>();
        // ID 写错与别的租户的客户一律按不存在处理
        return Guid.TryParse(text, out var id) && customers.Update(tenant, id, name, string.IsNullOrWhiteSpace(email) ? null : email.Trim()) is { } customer
            ? Success(ToJson(customer))
            : new InvokeResponse { Status = Failure("CRM_NOTFOUND_001", "crm.customer.not_found", new JsonObject { ["id"] = text }) };
    }

    /// <summary>
    /// 删除客户：只删得掉本租户的
    /// </summary>
    /// <param name="tenant">租户，平台一侧为空串</param>
    /// <param name="payload">请求，客户 ID 在 <c>id</c></param>
    /// <returns>空的成功应答；这个租户下没有它即 <c>CRM_NOTFOUND_001</c></returns>
    private InvokeResponse Delete(string tenant, JsonObject payload)
    {
        var text = payload["id"]?.GetValue<string>() ?? string.Empty;
        return Guid.TryParse(text, out var id) && customers.Delete(tenant, id)
            ? Success(new JsonObject())
            : new InvokeResponse { Status = Failure("CRM_NOTFOUND_001", "crm.customer.not_found", new JsonObject { ["id"] = text }) };
    }

    /// <summary>
    /// 当前健康：状态即插件的生命周期状态，健康项 <c>crm</c> 可服务时健康
    /// </summary>
    private HealthResponse CurrentHealth()
    {
        var current = state.State;
        var response = new HealthResponse { State = current };
        response.Items.Add(new HealthItem { Name = "crm", Status = current == LifecycleState.Ready ? HealthStatus.Healthy : HealthStatus.Unhealthy });
        return response;
    }

    /// <summary>
    /// 客户的 JSON
    /// </summary>
    /// <param name="customer">客户</param>
    /// <returns>JSON 对象</returns>
    private static JsonNode ToJson(Customer customer)
        => new JsonObject { ["id"] = customer.Id.ToString("D"), ["name"] = customer.Name, ["email"] = customer.Email };

    /// <summary>
    /// 动态的 JSON
    /// </summary>
    /// <param name="activity">动态</param>
    /// <returns>JSON 对象，时间是 ISO 8601</returns>
    private static JsonNode ToJson(Activity activity)
        => new JsonObject { ["id"] = activity.Id, ["kind"] = activity.Kind, ["userName"] = activity.UserName, ["displayName"] = activity.DisplayName, ["at"] = activity.At.ToString("O", CultureInfo.InvariantCulture) };

    /// <summary>
    /// 折扣申请的 JSON
    /// </summary>
    /// <param name="discount">折扣申请</param>
    /// <returns>JSON 对象</returns>
    private static JsonNode ToJson(Discount discount)
        => new JsonObject { ["id"] = discount.Id.ToString("D"), ["customer"] = discount.Customer, ["percent"] = discount.Percent, ["status"] = discount.Status };

    /// <summary>
    /// 次序不对的生命周期调用，以 <c>FailedPrecondition</c> 拒绝、状态不变
    /// </summary>
    /// <param name="rpc">被拒绝的调用名，写进错误说明</param>
    /// <returns>要抛出的协议错误</returns>
    private RpcException OutOfOrder(string rpc)
        => new(new Grpc.Core.Status(StatusCode.FailedPrecondition, $"'{rpc}' is not accepted in state '{state.State}'."));

    /// <summary>
    /// 成功状态
    /// </summary>
    private static Status Ok() => new() { Ok = true };

    /// <summary>
    /// 成功应答，载荷是 JSON 对象
    /// </summary>
    /// <param name="payload">结果</param>
    /// <returns>成功应答</returns>
    private static InvokeResponse Success(JsonNode payload)
        => new() { Status = Ok(), Payload = ByteString.CopyFrom(Encoding.UTF8.GetBytes(payload.ToJsonString())) };

    /// <summary>
    /// 业务失败：错误码、消息键与参数，文案留空由宿主翻译
    /// </summary>
    /// <param name="code">错误码</param>
    /// <param name="messageKey">消息键，宿主据它翻译文案</param>
    /// <param name="details">文案里的参数，没有为空</param>
    /// <returns>失败状态</returns>
    private static Status Failure(string code, string messageKey, JsonObject? details)
        => new() { Ok = false, Error = new Error { Code = code, MessageKey = messageKey, Details = details?.ToJsonString(JsonSerializerOptions.Default) ?? string.Empty } };
}
