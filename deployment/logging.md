来源：https://basicapp.docs.xihanfun.com/deployment/logging

# 日志

本页说明后端运行日志的去向、格式与级别调整，SQL 诊断日志，以及审计日志在容量与保留上要注意的事，适用于部署与运维人员。各类审计日志记什么、怎么查，见[日志审计](../backend/logging)。

## 三路日志

后端产生三路日志，去向和用途都不一样：

<DeployOpsLogFlowDiagram />

| | 运行日志 | 审计日志 | 遥测日志 |
| --- | --- | --- | --- |
| 内容 | 程序自己的事件：启动、特性与健康项状态、后台作业、SQL 诊断、未处理异常 | 访问、操作、登录、异常、数据变更、权限变更等，按人按事查 | 运行日志的同一批记录，按 OpenTelemetry 的格式 |
| 去向 | 控制台 | 平台库与租户库，按月分表 | OTLP 端点 |
| 谁来收 | 容器运行时、systemd、Kubernetes 节点 | 后端自己写 | OpenTelemetry Collector 等 |
| 在哪看 | `docker logs`、`journalctl`、日志平台 | 「平台管理 › 系统日志」 | 可观测性后端 |
| 保留多久 | 由收集方决定 | 保留清理作业，缺省 180 天 | 由可观测性后端决定 |

排查问题时先看运行日志：启动失败、依赖断开、作业出错都只在这里。用户报「操作失败」时，拿前端提示里的 `traceId` 在运行日志里搜 `Unhandled exception during invocation '<traceId>'`，再到「系统日志 › 链路追踪」看同一条链路的审计记录。

## 运行日志

### 去向

后端用 ASP.NET Core 的缺省日志提供程序：控制台、调试输出与 EventSource，Windows 上另有事件日志。**不写日志文件**，运行日志只走标准输出，由外面的进程管理者收走：

| 部署方式 | 怎么看 | 轮转与保留 |
| --- | --- | --- |
| Docker Compose | `docker compose logs -f backend`、`docker compose logs --since 10m backend` | 缺省的 `json-file` 驱动不轮转，见下文 |
| systemd | `journalctl -u xihan-basicapp -f`（见 [Linux 服务器](./linux)） | journald 自己按 `SystemMaxUse` 等配置清理 |
| Supervisor | `supervisorctl tail -f xihan-basicapp`，文件在 `/var/log/supervisor/xihan-basicapp.log`（见 [用 Supervisor 托管](./linux#用-supervisor-托管)） | 按 `stdout_logfile_maxbytes`、`stdout_logfile_backups` 轮转 |
| Windows | 控制台输出由托管方式收走（见 [Windows 部署](./windows)）；缺省的事件日志提供程序另把警告及以上写进「应用程序」事件日志 | 事件日志的大小上限 |
| Kubernetes | `kubectl logs`，或节点上的采集代理 | 由 kubelet 按容器日志大小轮转 |

`init` 服务与 `schema`、`seed` 等命令以命令模式运行：日志全部写到标准错误，标准输出只留命令的结果（JSON），可以放心重定向或用管道交给脚本处理。

Docker 的 `json-file` 驱动缺省不限大小，长期运行会占满磁盘。在每个服务上加：

```yaml
  backend:
    logging:
      driver: json-file
      options:
        max-size: "50m"
        max-file: "5"
```

或者在 Docker 守护进程的 `daemon.json` 里给所有容器设缺省值。驱动与选项见 Docker 文档 [JSON File logging driver](https://docs.docker.com/engine/logging/drivers/json-file/)。

### 格式

缺省是 .NET 的 `simple` 格式，每条两行起，第一行是级别缩写、类别与事件 ID：

```text
info: XiHan.Framework.Kernel.Hosting.App[774325246]
      Application state is 'Ready'.
warn: XiHan.Framework.Kernel.Hosting.PeriodicHealthContributor[444618737]
      Health item 'persistence.sqlsugar.database' changed from Ready to Degraded: KERNEL_UNAVAILABLE_005 Health probe 'persistence.sqlsugar.database' failed: System.Threading.Tasks.TaskCanceledException
```

交给日志平台时改成 JSON，一条一行，带时间戳与结构化参数：

```bash
Logging__Console__FormatterName=json
Logging__Console__FormatterOptions__TimestampFormat=yyyy-MM-ddTHH:mm:ss.fffK
Logging__Console__FormatterOptions__UseUtcTimestamp=true
```

实测输出：

```json
{"Timestamp":"2026-12-03T08:44:44.045+00:00","EventId":774325246,"LogLevel":"Information","Category":"XiHan.Framework.Kernel.Hosting.App","Message":"Application state is 'Ready'.","State":{"State":"Ready","{OriginalFormat}":"Application state is '{State}'."}}
```

启动时宿主还会在控制台打印一段字符画 Logo 与框架、应用、环境、运行时的版本信息，这几行不是 JSON。日志平台要求每行都是 JSON 时，用 `XiHan__Kernel__Banner__Enabled=false` 关掉它。格式选项见微软文档[控制台日志格式](https://learn.microsoft.com/zh-cn/dotnet/core/extensions/logging/console-log-formatter)。

### 级别

`appsettings.json` 的缺省：

```json
"Logging": {
  "LogLevel": {
    "Default": "Information",
    "Microsoft.AspNetCore": "Warning"
  }
}
```

开发环境另把 `XiHan` 开到 `Debug`。生产上按类别前缀调，越具体的前缀越优先：

```bash
# 框架与 BasicApp 的调试日志
Logging__LogLevel__XiHan=Debug
```

类别名里带点号（如只看某个模块的 `XiHan.BasicApp.Notification`、记每个 HTTP 请求的 `Microsoft.AspNetCore.Hosting.Diagnostics`）时，shell 的 `export` 写不了这样的变量名，写进 Compose 的 `environment`，或者用下面的文件配置。

环境变量改了要重启。**不重启调级别**，把级别写进文件配置：

- 直接部署：在发布目录放一份 `appsettings.Production.json`（与 `ASPNETCORE_ENVIRONMENT` 对应），改完保存即生效。
- 容器与 Kubernetes：发布目录在镜像里，不便改。设环境变量 `XIHAN_CONFIG_PATH` 指向一个挂载目录，目录里的 `*.json` 都作为配置加载并监听变化（框架的[配置目录](https://framework.docs.xihanfun.com/configuration/config-directory)）。

```json
{
  "Logging": {
    "LogLevel": {
      "Microsoft.AspNetCore.Hosting.Diagnostics": "Information"
    }
  }
}
```

两种方式都实测过：改文件后几秒内新请求就开始记 `Request starting HTTP/1.1 GET …`，进程没有重启。注意环境变量排在文件之后，同一个键在环境变量里写过，文件里改就不起作用。

### 常用的类别

| 类别 | 内容 |
| --- | --- |
| `XiHan.Framework.Kernel.Hosting.App` | 能力图与管道（启动时各一大段）、各特性进入的状态、`Application state is '<状态>'.` |
| `XiHan.Framework.Kernel.Hosting.PeriodicHealthContributor` | 健康项状态变化 `Health item '<名>' changed from <旧> to <新>`，探测抛错 `The health probe of '<名>' threw.` |
| `XiHan.Framework.Kernel.Diagnostics.ObserveMiddleware` | 调用中的未处理异常 `Unhandled exception during invocation '<traceId>'.`，带完整堆栈 |
| `XiHan.BasicApp.Runtime.Schema.SchemaUpgrader` | 表结构升级 `Database schema upgraded from <旧> to <新> (<n> steps).` |
| `XiHan.BasicApp.Sql` | SQL 诊断，见下文 |
| `Microsoft.Hosting.Lifetime` | `Now listening on: …`、`Application started.`、停止 |
| `XiHan.Framework.Scheduling.*` | 作业调度的领导租约 `Acquired the leader lease for 'scheduling.jobs'.`、节点失联回收 |
| `XiHan.BasicApp.Auditing.*` | 审计日志队列满、落库失败、保留清理的结果 |

能力图与管道两段很长，每次启动都打。嫌占地方可以把 `XiHan.Framework.Kernel.Hosting.App` 调到 `Warning`，但这样特性状态与 `Application state` 也不记了；更好的做法是在日志平台里按类别与事件 ID 过滤。

### 不重启也能看的东西

- 当前级别下没记的事件，可以临时用上面的文件配置调高级别再看，看完改回。
- 处理请求的耗时、错误率在指标里（`xihan.invocations`、`xihan.invocation.duration`），不必为此打开请求日志，见[健康检查与监控](./monitoring#追踪与指标)。

## SQL 诊断日志

平台库的 SQL 日志由 `BasicApp:Database` 控制，记在类别 `XiHan.BasicApp.Sql` 下：

| 键 | 缺省 | 记什么 | 级别与消息 |
| --- | --- | --- | --- |
| `LogSql` | `false` | 每一条执行过的 SQL 与耗时 | Information：`SQL executed in <毫秒> ms: <SQL>` |
| `LogSlowSql` | `true` | 耗时达到阈值的 SQL | Warning：`Slow SQL took <毫秒> ms: <SQL>` |
| `SlowSqlThresholdMilliseconds` | `1000` | 慢 SQL 阈值 | |
| `LogSqlErrors` | `true` | 执行出错的 SQL 与异常 | Error：`SQL failed: <SQL>` |

只记语句、不记参数值，单条超过 4000 个字符截断。这几个开关在启动时读取，改了要重启。

`LogSql` 量很大，只在排查时短时打开；平时靠慢 SQL 与 SQL 错误就够了。要按调用看 SQL 耗时，在 OpenTelemetry 里加 `Npgsql` 来源更合适，见[健康检查与监控](./monitoring#追踪与指标)。

数据库断开时，`SQL failed` 后面跟着 SqlSugar 的异常，里面有中英两段提示，英文段是 `English Message : Connection open error . …`，排查时按它搜，见[故障排查](./troubleshooting)。

## 审计日志的容量与保留

审计日志由后端自己写进数据库，运维上要关注三件事。

**表会按月自动建。** 访问、登录、异常、数据变更、权限变更、条件命中、开放接口、出站调用八类日志按月分表（`sys_access_log_20261201` 这种，日期是当月 1 日），写入时发现当月的表不存在就当场建。所以运行时连接平台库的账号要有建表权限；只给增删改查权限时，每月第一条日志就会写入失败。

**保留清理是删行，不删表。** 内建作业按 `BasicApp:Auditing:RetentionCron`（缺省 `0 3 * * *`，按 UTC，即每天 03:00）删除早于保留期的日志，保留天数取平台参数 `auditing.retention-days`（1 到 3650），没建这个参数时用 `BasicApp:Auditing:DefaultRetentionDays`（缺省 180）。清理逐批删除，删空的月表留着。完成后记一条 `Audit retention (<天数> days, before <截止时间>) removed <条数> logs with <失败数> failures.`。合规要求更长的保留期时，改参数，并相应规划平台库与租户库的磁盘。

**写入不阻塞业务，满了会丢。** 日志先进进程内队列（`BasicApp:Auditing:QueueCapacity`，缺省 10000 条），攒满一批（`BatchSize`，缺省 200）或每秒落库一次。数据库慢或断开时队列会满，新来的日志丢弃并告警 `The audit log queue is full; <n> logs have been dropped so far.`；落库失败记 `Writing <n> <类型> records of tenant '<租户>' failed.`。审计完整性有要求时，把这两条消息设为告警。

框架的操作审计（`XiHan:Auditing:Database`）也有自己的队列，同样随保留清理作业删除。各类日志的字段与页面见[日志审计](../backend/logging)。

## 敏感信息

- 运行日志不记请求体与 SQL 参数值，但异常堆栈与 SQL 语句里可能有表名、字段名与部分数据；日志平台的访问权限按生产数据对待。
- 审计日志里有客户端地址、用户代理与登录名，保留期和访问权限要符合所在地的个人信息保护要求。
- 不要为排查把 `Logging__LogLevel__Default` 长期开到 `Debug` 或 `Trace`：量大，也更容易把请求细节带进日志平台。

## 常见问题

**`docker logs` 里看不到 `schema upgrade` 的输出？** 命令模式的日志写标准错误，`docker logs` 两路都收，`docker compose logs init` 能看到；如果是自己写的脚本，记得同时收标准错误。

**日志里的时间是 UTC 还是本地时间？** `simple` 格式缺省不带时间戳，时间由收集方（journald、Docker）加上；JSON 格式按上面的配置写 UTC。

**改了 `appsettings.Production.json` 的级别没生效？** 先确认 `ASPNETCORE_ENVIRONMENT` 是 `Production`，再确认环境变量里没有同一个键。

**想写本地日志文件？** 后端不内置文件日志。直接部署时交给 systemd、Supervisor 或 Windows 事件日志；确实要文件，就在采集侧落盘，或者在 OpenTelemetry Collector 里接文件导出器。

## 延伸阅读

- [健康检查与监控](./monitoring) · [故障排查](./troubleshooting) · [日志审计](../backend/logging)
- [配置参考](../configuration)
- 微软文档：[.NET 中的日志记录](https://learn.microsoft.com/zh-cn/dotnet/core/extensions/logging/overview)
