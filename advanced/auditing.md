来源：https://basicapp.docs.xihanfun.com/advanced/auditing

# 审计日志

谁改了这条数据、什么时候改的、为什么失败、调了哪个外部接口，系统都会自动记下来，业务代码不用写日志。每次请求有一个追踪 ID，9 类日志用它串在一起。

## 谁改了这条数据

打开「平台管理 › 系统日志 › 变更日志」，搜这条数据的主键（接口响应里的 `id`）。每次新增、修改、删除是一行：谁改的、什么时候、改了哪些字段，点开能对比变更前和变更后。

在这一行点「追踪」，能看到同一次请求还做了什么。一行都搜不到，看下面「记录改了哪些字段」。

## 这个人今天做了什么

打开「平台管理 › 系统日志 › 链路追踪」，维度选用户名、会话或客户端地址，选好时间范围，页面按时间列出他留下的所有日志。

用户报了错、要查那一次请求时，维度选「链路追踪 ID」，这个 ID 从哪里拿见[调试](/basics/debugging#查某一次请求)。

## 哪些事会被记下来

| 日志 | 什么时候记 |
| --- | --- |
| 访问日志 | 每次接口调用，被拒绝的也记 |
| 操作日志 | 调用了标记为审计的权限所保护的操作 |
| 变更日志 | 数据新增、修改、删除，带前后值 |
| 登录日志 | 登录、退出、刷新，失败的也记 |
| 权限日志 | 角色、用户、套餐的授权变化 |
| 异常日志 | 代码抛出异常，带堆栈 |
| 条件命中日志 | 访问策略或权限条件起了作用 |
| 开放接口日志 | 别的系统用签名调进来 |
| 出站调用日志 | 我们调别人的接口 |

租户只看得到自己的日志，平台页面上也只有平台自己的。

## 让自己的操作进操作日志

看权限码：登记时带上 `audited: true`，用这个权限码的操作就会记。增删改都应该带，查询不带：

```csharp [MyPackagePermissions.cs]
new(OrdersUpdate, "Update order", PermissionScope.Tenant, audited: true, description: "Edit orders."),
```

想在日志里多留一点说明，在操作里加一条细节：

```csharp
context.AddAuditDetail("reason", request.Reason);
```

## 记录改了哪些字段

实体继承 `AppAuditedEntity` 就会记，变更前、变更后和变更字段都有。`AppEntity` 不记。

写得很频繁、又不值得留痕的实体，标上 `[DiffLogIgnored]`：

```csharp
[DiffLogIgnored]
public sealed class OrderDraft : TenantScopedAuditedEntity
```

列名里有 `password`、`secret`、`token`、`hash`、`api_key` 等字样的，值会换成 `***`。自己的敏感列照这个规律起名，就不会把原文留在日志里。

::: warning 三种写法不留变更日志
- 不经仓储，直接用 SqlSugar 的 `Updateable`、`Deleteable` 改数据。
- 在定时任务、事件处理器里改数据。
- 调用最后失败了，数据已回滚。
:::

## 记录调用外部接口

登记 `HttpClient` 时加一句：

```csharp
context.Services.AddHttpClient("logistics").AddOutboundCallLog();
```

之后每次调用都会记下地址、状态码、耗时和正文摘要，密码、密钥、令牌这类字段自动遮住。完整的写法见[调用外部接口](/advanced/http-client)。

## 让普通端点也有名字

文件上传这类不是操作的端点，加一个过滤器，访问日志和变更日志才对得上名字；`audited: true` 表示操作日志也记一条，只读的端点写 `false`：

```csharp
endpoints.MapPost("/api/contracts/{id:guid}/attachments", UploadAsync)
    .AddEndpointFilter(new AuditedEndpointFilter("contracts.upload", audited: true));
```

## 日志会不会拖慢业务

不会。日志先放进内存队列，后台成批写库；写库慢了或者出错，业务照常返回。

代价是队列满了会丢掉新来的日志，并在程序日志里留一条警告。缺省能排 10000 条，流量大就调大 `BasicApp:Auditing:QueueCapacity`。

<PlatformAuditPipelineDiagram />

## 日志太多怎么办

- **保留天数**：缺省 180 天，每天凌晨清理。在参数配置里改 `auditing.retention-days`。
- **不记某些接口**：前端频繁轮询的接口，把操作 ID 写进 `BasicApp:Auditing:AccessLog:Exclude`。
- **查得慢**：日志每月一张表，查询时选上时间范围，只会扫用得到的那几张。

## 相关

- [监控与日志](/engineering/monitoring)：程序日志、指标和链路接到自己的监控系统
- [常见问题与排查](/reference/troubleshooting)：按错误码查原因
