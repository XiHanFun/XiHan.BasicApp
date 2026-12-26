来源：https://basicapp.docs.xihanfun.com/basics/operation

# 写一个接口：操作

业务接口在这里叫操作：一个类只做一件事，写一次就能同时以 HTTP、gRPC 和 MCP 工具对外提供。路由、参数绑定、鉴权、校验、事务和接口文档都由管道处理，类里只剩业务。

## 最小的例子

新建一个小部件。操作类和它的请求、响应放在 `Operations/<资源>/` 下：

::: code-group

```csharp [Operations/Widgets/CreateWidget.cs]
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Permission = MyPackagePermissions.WidgetsCreate)]
public sealed class CreateWidget(IRepository<Widget, Guid> widgets, IIdGenerator<Guid> ids)
    : IOperation<CreateWidgetRequest, WidgetResponse>
{
    public const string Id = "widgets.create";

    public async ValueTask<Result<WidgetResponse>> HandleAsync(CreateWidgetRequest request, InvocationContext context)
    {
        var widget = new Widget { Id = ids.NewId(), Code = request.Code.Trim(), Name = request.Name.Trim() };
        var added = await widgets.AddAsync(widget, context.CancellationToken).ConfigureAwait(false);

        // 失败是返回值，原样往上交
        return added.IsFailure ? added.Error! : WidgetResponse.From(widget);
    }
}
```

```csharp [Operations/Widgets/WidgetContracts.cs]
public sealed record CreateWidgetRequest(
    [Required, StringLength(64, MinimumLength = 1)] string Code,
    [Required, StringLength(100, MinimumLength = 1)] string Name);

public sealed record WidgetResponse(Guid Id, string Code, string Name, DateTimeOffset CreatedAt)
{
    public static WidgetResponse From(Widget widget) => new(widget.Id, widget.Code, widget.Name, widget.CreatedAt);
}
```

```csharp [MyPackageJsonContext.cs]
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    NumberHandling = JsonNumberHandling.AllowReadingFromString,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(CreateWidgetRequest))]
[JsonSerializable(typeof(WidgetResponse))]
public sealed partial class MyPackageJsonContext : JsonSerializerContext;
```

:::

写完重启后端，打开 `http://localhost:9710/scalar`，`POST /api/widgets` 已经在里面。可照抄的真实代码在 `XiHan.BasicApp.Settings/Operations/Dicts`。

示例为了好读省略了 `using` 和 XML 文档注释，实际要写，缺注释编译不过。

- 目录和命名空间跟着操作 ID 走：`widgets.create` 放在 `Operations.Widgets`，`dict-items.list` 放在 `Operations.DictItems`。
- 参数注解（`[Required]`、`[Range]` 等）在进入操作之前就校验，不通过返回 400 `KERNEL_VALIDATION_003` 和逐个字段的原因。跨字段的规则让请求实现 `IValidatableObject`，照 `CreateUserRequest` 写。
- 每个操作还要有标题和说明的文案，它们是接口文档和操作日志里显示的名字，写法见[多语言与时区](/basics/i18n)。

## 路由怎么来

不写路由，由操作 ID `<资源>.<动词>` 推出来，资源用小写复数，多个单词用连字符：

| 动词 | 请求 | 路由 |
| --- | --- | --- |
| `create` | 任意 | `POST /api/widgets`，成功是 201 |
| `update` | 带 `Id` | `PUT /api/widgets/{id}` |
| `get` | 带 `Id` | `GET /api/widgets/{id}` |
| `list` | `PageRequest` | `POST /api/widgets:list` |
| `delete` | `Ids` 数组 | `DELETE /api/widgets?ids=…&ids=…` |
| 其他，如 `set-status` | 带 `Id` | `POST /api/widgets/{id}:set-status` |
| 其他，`ReadOnly = true` | 只有标量字段 | `GET /api/widgets:options` |

请求里叫 `Id` 的字段会进路径，所以引用别的资源时写全名，如 `DictId`。必须用固定地址时（对接约定好的外部系统），用 `HttpRoute = "POST /open/v1/orders"` 指定。

## 谁能调用

三种写法，选一种：

| 写法 | 谁能调 |
| --- | --- |
| `Permission = MyPackagePermissions.WidgetsCreate` | 有这个权限码的人，绝大多数操作用它 |
| `Policy = Policies.Authenticated` | 登录了就行，用于「我的资料」这类只碰本人数据的操作 |
| 都不写 | 任何人，要登记进 `OperationContractTests` 的匿名白名单，否则测试失败 |

权限码怎么声明见[权限码](/basics/permission)。改密钥、重置他人密码这类敏感操作再加 `StepUpMaxAge = StepUpMaxAges.Sensitive`：距上次验证身份超过 5 分钟，就要求重新验证。

## 同时给 gRPC 和 AI 用

`Expose` 决定发布到哪些协议，必须写，漏写编译报 `XHG004`。查询字典就同时给了网页、MCP 客户端和内置 AI 助手：

```csharp
[Operation(Id, Expose = Expose.Http | Expose.Mcp | Expose.Ai, Permission = SettingsPermissions.DictsRead)]
```

换协议不换规则：权限、租户和数据范围都照样生效。超出 `Http` 的操作必须只读，并登记到架构测试 `OperationExposureTests` 的 `_beyondHttp` 表里，防止不小心把写操作交给 AI。

## 分页

列表操作的请求统一用 `PageRequest`，响应统一用 `PageResult<T>`，查询写在 `Queries/` 里：

```csharp
public ValueTask<Result<PageResult<WidgetResponse>>> HandleAsync(PageRequest request, InvocationContext context)
    => queries.ListAsync(request, context);
```

`PageRequest` 带页码（每页最多 500 条，缺省 20）、关键字、最多 32 个筛选和 8 个排序。能筛哪些字段由查询代码决定，见[仓储与查询](/basics/query)。

## 批量

对已有数据的删除、启停只做批量形态，不另写单条的。响应用 `BatchResult`：一条不行不影响其余，HTTP 仍是 200，失败的逐条列在 `failed` 里。

```csharp
public sealed record WidgetIdsRequest([Required, MinLength(1), MaxLength(100)] IReadOnlyList<Guid> Ids);

// 循环里：不能删的记下原因，继续下一条
failed.Add(new BatchFailure(id, MyPackageErrors.WidgetNotFound, MyPackageMessages.WidgetNotFound.L(("id", id))));
// …
return new BatchResult(succeeded, failed);
```

完整写法看 `DeleteDicts.cs`。

## 几条会卡住人的规矩

- 接口文档里没有新操作：多半没重启后端，或包没装进宿主，见[能力包](/basics/package)。
- 新加的请求、响应类型没写进 `JsonContext`，编译报 `XHG002`。
- 请求写成 `record X(…)` 这种位置记录最省心；写成带属性的类型时用 `set` 不用 `init`，否则没传的字段会丢掉缺省值。
- 操作里不要再经管道调另一个操作，会报 `PERSISTENCE_VALIDATION_002`；共用的逻辑抽成服务。
- 文件上传下载、第三方回调、实时连接不是操作，写成普通端点，放在 `XiHan.BasicApp.Host/Endpoints`。

## 相关

- 前端怎么调到它：[契约与请求](/basics/contract)
- 在页面上试接口、打断点：[调试](/basics/debugging)
