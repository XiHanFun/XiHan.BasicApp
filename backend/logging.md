来源：https://basicapp.docs.xihanfun.com/backend/logging

# 日志审计

本页讲 BasicApp 记哪几类业务日志、各自回答什么问题、怎么写入与查询、怎么用链路追踪把它们串起来，以及保留清理。适合要给自己的功能补审计的后端开发者，以及查问题、做合规审计的运维与审计人员。

这里的日志是存进数据库、在管理端页面上按人按事查的**业务审计日志**。程序自己的运行日志（控制台、文件、日志平台、OpenTelemetry）是另一回事，见[部署：日志](/deployment/logging)。

Auditing 包（Tier 2）负责日志的写入队列与查询面。九类日志里，八类是 Auditing 自己的按月分表，操作日志是框架的操作审计。日志页都是只读的，权限码只有 `read`，平台与租户两侧都有。

## 概念

### 日志回答的问题

不同的日志回答不同的问题，混在一张表里既难查也难控制体积：

| 问题 | 看哪类 |
| --- | --- |
| 谁在什么时候做了哪项敏感操作，成没成功 | 操作日志 |
| 某个时间段谁调了哪些接口、多慢、返回了什么状态 | 访问日志 |
| 谁登录、刷新、切租户、改密码、开两步验证，失败在哪 | 登录日志 |
| 线上出了未处理的异常，堆栈是什么、在哪台机器 | 异常日志 |
| 一条数据被谁从什么值改成了什么值 | 数据变更日志 |
| 谁给谁授了什么权限、改了数据范围 | 权限变更日志 |
| 访问策略或权限条件拦了谁、为什么 | 条件命中日志 |
| 第三方系统经开放接口调了什么、验签过没过 | 开放接口日志 |
| 我们调第三方（登录、AI 模型、Webhook）时发生了什么 | 出站调用日志 |

操作日志与数据变更日志常被混淆：操作日志记「做了什么动作」（`users.update` 成功），按操作是否标了审计决定记不记；数据变更日志记「数据变成了什么」（`nick_name` 从 A 改成 B），按实体是否全审计决定记不记。一次修改通常两者都有，用 trace-id 关联。

### 写入不影响业务

<PlatformAuditPipelineDiagram />

日志写入有两个原则：

- **不改变调用结果**。日志只进一个有界的进程内队列，不阻塞调用、不加入调用的事务；后台攒批落库，落库失败只记应用日志。审计存储不可用时宁可丢日志也不拒绝服务，丢了多少可以从应用日志的警告里看到。
- **按最终结果记**。调用结束时才按结果分发：权限变更与数据变更只在成功提交时记，登录不论成败都记，访问日志每次都记。

这样做的代价是日志不是强一致的：进程崩溃时队列里还没落库的会丢（正常停机会先刷完队列）。需要「操作与审计记录同生共死」的场景（如资金流水），应当把记录作为业务数据写在同一个事务里，而不是依赖审计日志。

### 按月分表

八类分表日志按发生时间落到当月的表（`sys_access_log_20261201` 这种，日期是当月 1 日）。日志只增不改、量大、按时间查，分表后单表体积可控，按时间范围查询时只扫涉及的月表。代价是不带时间范围的查询要扫全部月表（各表 `UNION ALL`），所以页面缺省都带时间范围。

## 九类日志

| 日志 | 表（按月分表，表名里的日期是当月 1 日） | 写入方 | 操作 / 权限码 |
| --- | --- | --- | --- |
| 访问日志 | `sys_access_log_{year}{month}{day}` | `AuditLogMiddleware`：每次调用的协议、目标、状态、耗时、主体、客户端 | `access-logs.*` / `auditing.access-logs.read` |
| 操作日志 | `audit_record`（框架 `Auditing.Database`） | 框架 `AuditMiddleware`，标了 `audited` 的操作才记 | `operation-logs.*` / `auditing.operation-logs.read` |
| 登录日志 | `sys_login_log_{year}{month}{day}` | Identity 在调用里登记，成败都记 | `login-logs.*` / `auditing.login-logs.read` |
| 异常日志 | `sys_exception_log_{year}{month}{day}` | `AuditLogMiddleware`：调用里抛出的异常（取消除外） | `exception-logs.*` / `auditing.exception-logs.read` |
| 数据变更日志 | `sys_diff_log_{year}{month}{day}` | SqlSugar 差异事件（`OnDiffLogEvent`），按调用缓冲、成功才落库 | `diff-logs.*` / `auditing.diff-logs.read` |
| 权限变更日志 | `sys_permission_change_log_{year}{month}{day}` | Access / Tenancy 在调用里登记，成功才落库 | `permission-change-logs.*` / `auditing.permission-change-logs.read` |
| 条件命中日志 | `sys_condition_hit_{year}{month}{day}` | 访问策略与权限条件，与调用成败无关 | `condition-hits.*` / `auditing.condition-hits.read` |
| 开放接口日志 | `sys_open_api_log_{year}{month}{day}` | OpenPlatform 的验签中间件，每次调用无论成败 | `open-api-logs.*` / `auditing.open-api-logs.read` |
| 出站调用日志 | `sys_outbound_call_log_{year}{month}{day}` | 挂了出站调用日志处理器的具名 `HttpClient`（第三方登录、AI 模型、出站 Webhook），每次调用无论成败 | `outbound-call-logs.*` / `auditing.outbound-call-logs.read` |

每类都是 `list`（`POST /api/<资源>:list`，分页筛选）与 `get`（`GET /api/<资源>/{id}`）两个操作。分表日志的公共筛选：`occurredAt`（同时限定扫描的月表）、`traceId`、`userId`、`userName`、`sessionId`、`clientIp`；缺省按发生时间倒序。

个人中心另有两个自助操作（只要求登录，只看本人）：`my-login-logs.list`（本人的登录日志，每页 1–50 条）与 `my-activity.summary`（今天、本周、本月的登录、访问、操作次数与在线时长，以及近一年的每日活跃）。

### 隔离

日志是租户库实体，严格按上下文隔离：平台主体看平台一侧（平台主体、匿名调用、找不到租户的登录都记在 `platform`），租户主体看本租户。要看某个租户的日志，先切换到该租户。

### 各类的内容

- 操作日志：操作 ID、本地化的描述（取操作的 `.title`，按调用方语言）、结果与错误码、耗时、登录名与会话，以及客户端 IP、浏览器、系统、设备、归属地（经 `IIpRegionResolver` 离线库）。
- 登录日志：事件 `Login`、`Refresh`、`Logout`、`SwitchTenant`、`ImpersonationStart` / `ImpersonationStop`、`ChangePassword`、`TwoFactorChallenge` / `TwoFactorEnable` / `TwoFactorDisable` / `TwoFactorReset`、`RoleActivation`、`RecoveryCodesGenerate`、`StepUp`；验证码错误、节流拒绝与第二步码错都作为失败的登录带错误码记下，二次验证（`StepUp`，说明是验证方式）的码错、密码错与连错用完吊销同样作为失败带错误码记下。
- 异常日志：异常类型、消息、完整堆栈、来源与抛出位置，以及机器名、环境名与应用版本。以结果返回的失败（校验不过、没有权限、冲突）不是异常，不进异常日志，在访问日志里按错误码查。
- 数据变更日志：类型 `Insert`、`Update`、`Delete`、`Restore`（软删除标记由真变假）。只记经仓储写入的全审计实体（`AppAuditedEntity` 及其租户变体），实体类标 `[DiffLogIgnored]` 即不记（会话、个人偏好、账号安全、API 凭证、发送记录、OAuth 令牌等）；修改按主键配对前后值，列名含 password / hash / secret / token / salt 的值打码；只动了时间戳、操作人、并发戳的修改不记；作业与种子的写入不记。
- 权限变更日志：`RoleGrant` / `RoleRevoke` / `RoleDeny`、`RoleAssign` / `RoleUnassign` / `RoleAssignmentWindow`、`RoleDataScope`、`RoleDelete`、`RoleInheritance`、`UserGrant` / `UserDeny` / `UserRevoke`、`UserDataScope`、`Delegation`、`FieldSecurity`、`ConditionChange`、`ConstraintViolation`、`EditionPermissions`、`TenantEdition`、`TenantOwner`。
- 条件命中：来源（访问策略 / 权限条件）、时机（认证前、认证后、登录、授权）、动作与是否拦截、请求属性快照。
- 出站调用：客户端（`HttpClient` 名）、方法、目标主机与地址、状态码（连不上为空、另记异常）、耗时、业务键，详情带请求与响应正文的摘要（4096 字符）。查询串与 JSON、表单正文里名字像密码、密钥、令牌、签名的值打码；只读文本类正文，流式响应与长度未知或超过 1MB 的响应不读。调用里发起的归到这次调用的一侧、用户与 trace-id，链路时间线里与入站的日志排在一起；后台发起的落平台一侧。业务键取发起时 `Activity` 的 baggage `basicapp.business-key`。

## 链路追踪

`traces.timeline`（`GET`，`auditing.traces.read`）：按一个维度把多类日志串成时间线。

| 维度 | 值 |
| --- | --- |
| trace-id | 一次请求的全部日志 |
| 用户 / 登录名 / 会话 / 客户端地址 | 某人、某端在一段时间里的行为 |

可限定时间范围、日志类型与每类条数（1–500，缺省 200，超出即标截断）。操作日志没有会话与地址列，按其他日志里出现过的 trace-id 反查。客户端每个请求自带 `traceparent`（W3C Trace Context），失败响应的 `traceId` 与之对应，排障时直接拿它查。前端的链路页另有流向图与时间分布。

同一个 trace-id 也出现在应用运行日志与分布式追踪里：业务日志里查到哪次调用出了问题，再拿 trace-id 去日志平台或追踪后端看那次调用的完整细节（见[健康与可观测性](./health-observability)）。

## 写入

- 八类分表日志走有界队列（`BasicApp:Auditing:QueueCapacity` 缺省 10000、`BatchSize` 缺省 200、`FlushIntervalSeconds` 缺省 1），后台按「日志类型 × 租户」分组批量落库，一组一个工作单元；队列满了丢弃新到的并计数，每 10 秒至多记一条 Warning 带累计丢弃数。共库与平台一侧直接写，独立库租户先经 `TenantShardScope` 绑定分片。
- 写日志不改变调用结果；一组落库失败只记日志、丢弃这一组，不重试。
- 停机时先把队列刷完再退出。
- 访问日志可整体关闭或按操作 ID 排除（`BasicApp:Auditing:AccessLog:Enabled` / `Exclude`），异常、登录与变更日志不受影响。
- 普通端点（上传、下载、头像）由宿主的端点过滤器登记端点身份与实际状态码，按 `files.upload` 这类名字记访问日志与数据变更；授权阶段就被拒绝的调用按框架带进上下文的端点名记，状态码按错误类别推出。

## 保留清理

作业 `auditing.retention`（`BasicApp:Auditing:RetentionCron`，缺省每天 03:00 UTC）读平台的系统参数 `auditing.retention-days`（1–3650；值为空即 `BasicApp:Auditing:DefaultRetentionDays`，180 天；不合法即失败，不按错误的保留期删数据）。八类分表日志按平台与每个租户逐批（每批 1000 条，一批一个工作单元）删除，再单独清一遍操作审计表；一处失败只记日志、计入失败，不影响其他。删的是行，月表本身留着。见[定时任务](./scheduling#内建作业)。

## 演示数据

`BasicApp:Seed:EnableDemoData` 打开时，种子 `auditing.demo-logs`（号段 990）按演示名册写最近两周的九类日志：工作日白天多、夜里与周末少，平台与各租户两侧都有，访问结果、登录事件与失败码、操作的成败、权限变更类型、条件命中的来源与动作、出站状态都铺开。每次调用一个 trace-id，访问与操作日志之外的数据变更、权限变更、条件命中、出站与异常都挂在它上面；每个账号最后一次成功登录与账号上的最后登录时间一致，开放接口调用按名册的 AppKey 记在 Identity 演示种子写的凭证名下。trace-id 以 `de30` 开头，一侧已有这样的访问或登录日志即跳过，重复执行不加行；保留期清掉的不补回。

## 页面

`src/modules/auditing`：链路追踪与八个日志页（SchemaPage），详情抽屉、追踪跳转、时间线与流向图。开放接口日志挂在「集成中心 › 开放接口」目录下，其余（含链路追踪）在「平台管理 › 系统日志」下。

## 多实例下的语义

部署层面的配置见[多实例集群](/deployment/cluster)，日志本身在多实例下：

- **每个实例各有一个队列**，各自攒批写进同一个库、同一组月表；不需要协调。实例崩溃时只丢它自己队列里还没落库的部分。
- **异常日志带机器名**，看得出是哪个实例抛的；其余日志按 trace-id 关联，不区分实例。
- **保留清理在集群里只跑一次**，由调度保证。
- **队列容量按实例计**：`QueueCapacity` 是每个实例的上限，总的缓冲随实例数增加。

## 进阶与大型项目建议

- **查询务必带时间范围**。不带即扫全部月表，保留期越长越慢；页面缺省的时间范围别去掉，接口调用也照此办理。
- **访问日志是体积大户**。高频的轮询、健康检查类操作用 `BasicApp:Auditing:AccessLog:Exclude` 排除；必要时整体关闭访问日志，只保留操作、登录、变更与异常。
- **保留期按合规要求定**。等保、行业监管常要求日志保留六个月以上；更长期的留存应把日志导出到专门的日志或归档系统，而不是把数据库的保留期拉到十年。
- **关注丢弃警告**。应用日志里出现「The audit log queue is full」说明写入跟不上：先看数据库写入是否变慢，再考虑调大 `BatchSize` 与 `QueueCapacity`。
- **独立库租户的日志在它自己的库里**。备份、迁移这个租户时日志随之走；平台侧看不到它的日志，要先切换到这个租户。
- **出站调用别挂轮询**。长轮询（如 Telegram 拉取）每次都记一条会淹没有用的记录。

## 扩展与二次开发

- **让操作进操作日志**：操作所用的权限码在 `<包>Permissions.All` 里登记时标 `audited`，标了的操作就由框架记操作审计；不需要另写代码。
- **登记自定义的登录或权限变更**：在调用里经 `context.AddAuditLog(...)` 登记 Contracts 里的条目（`LoginLogEntry`、`PermissionChangeLogEntry`、`ConditionHitLogEntry`、`OpenApiLogEntry`），由 `AuditLogMiddleware` 在调用结束时按结果取走。
- **数据变更**：新实体继承 `AppAuditedEntity`（或租户变体）即自动记；不想记的（高频、含敏感数据）标 `[DiffLogIgnored]`。
- **出站调用**：给自己的具名 `HttpClient` 加 `.AddOutboundCallLog()`（Runtime）；想按业务对象检索时，发起前在 `Activity` 的 baggage 写 `basicapp.business-key`。
- **普通端点**：宿主映射的非操作端点经端点过滤器调用 `SetAuditedEndpoint` / `SetAuditedEndpointStatus` 登记身份与状态码，访问日志里才有可读的名字。

## 常见问题

**操作日志里没有某个操作？**
它的权限码没标 `audited`，或者是匿名操作。只读操作通常不标。

**数据变更日志是空的？**
检查实体是否继承全审计基类、是否标了 `[DiffLogIgnored]`；作业、种子与不经仓储的写入不记。调用失败回滚时也不记。

**接口报错了，异常日志里却没有？**
以结果返回的失败（校验、权限、冲突、不可用）不是异常。到访问日志里按 trace-id 或错误码查。

**租户管理员说看不到某些日志？**
平台一侧的日志（平台用户的操作、匿名调用、找不到租户的登录）只在平台侧可见。

## 延伸阅读

- [请求生命周期](./request-lifecycle) · [健康与可观测性](./health-observability) · [访问策略与权限条件](./access-policy) · [定时任务](./scheduling)
- [部署：日志](/deployment/logging) · [多实例集群](/deployment/cluster)
