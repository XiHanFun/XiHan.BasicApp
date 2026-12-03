来源：https://basicapp.docs.xihanfun.com/deployment/monitoring

# 健康检查与监控

本页说明后端的三个探针、健康项与降级、服务监控页，以及追踪、指标的导出，适用于部署与运维人员。

## 三层监控面

后端对外给出三层信息，用途和访问方式各不相同：

| 层 | 给谁看 | 在哪里 | 内容 | 访问 |
| --- | --- | --- | --- | --- |
| 探针 | 编排器、负载均衡、容器健康检查 | `/health/startup`、`/health/ready`、`/health/live` | 只有总状态 `status` 与 `state` | 匿名，不经内核管道，维护模式也不拦 |
| 健康项 | 运维人员 | 服务监控页（`GET /api/server`） | 每个 Provider 自报的条目：状态、错误码、说明、最近探测时间、耗时与数据 | 登录，持有 `maintenance.server.read`（平台侧） |
| 遥测 | 外部的可观测性后端 | OpenTelemetry 导出（OTLP） | 追踪、指标与日志 | 配了导出端点才发出 |

运行日志是第四个来源，见[日志](./logging)。

怎么选：

- **单机、规模小**：容器健康检查接 `/health/ready`，定时看一眼服务监控页，再按日志关键字告警（见下文[告警建议](#告警建议)），够用。
- **已有可观测性平台**（OpenTelemetry Collector、Prometheus、Grafana、Jaeger 之类）：打开 OTLP 导出，指标和追踪进平台，探针只交给编排器做摘流与重启。
- **Kubernetes**：三个探针分别接 `startupProbe`、`readinessProbe`、`livenessProbe`，见[Kubernetes](#kubernetes)。

## 应用状态与探针

三个探针直接对应框架的应用状态机。应用状态由各特性（Feature）的状态聚合而来，再叠加健康项：健康项有 `Degraded` 或 `Failed` 时，`Ready` 被压成 `Degraded`。

<DeployOpsProbeStateDiagram />

| 端点 | 通过条件 | 用途 |
| --- | --- | --- |
| `/health/startup` | 所有特性都已走到 `Started` 及之后 | 启动探针：没通过之前编排器不做存活检查 |
| `/health/ready` | 应用处于 `Ready` 或 `Degraded` | 就绪探针：不通过即从负载均衡里摘下 |
| `/health/live` | 应用不处于 `Failed` | 存活探针：不通过即重启实例 |

通过返回 200，否则 503；正文都只有两个字段，`status` 是 `pass` / `fail`，`state` 是聚合状态。探针不带各特性与健康项的详情：它们匿名可访问，详情会暴露装配了哪些 Provider。BasicApp 没有映射详情端点，`/health/details` 是 404，详情在[服务监控页](#服务监控页)看。

::: warning 就绪探针在降级时也通过
`Degraded` 表示应用还在服务、但有部件不健康，比如平台库探测超时、Redis 断开、发件箱积压。这时三个探针都是 200，只有正文里的 `state` 是 `Degraded`。这样设计是为了不因为一个共享依赖抖动就把所有实例同时摘掉；代价是只看 HTTP 状态码的监控发现不了降级。告警要看 `state`，或看下文的健康项日志。
:::

### 快速验证

在后端所在的机器上（或经反向代理的 `/health/` 路径）：

```bash
curl -i http://127.0.0.1:9710/health/startup
curl -i http://127.0.0.1:9710/health/ready
curl -i http://127.0.0.1:9710/health/live
```

正常时：

```http
HTTP/1.1 200 OK
Content-Type: application/json; charset=utf-8
X-Content-Type-Options: nosniff

{"status":"pass","state":"Ready"}
```

把平台库暂停（`docker pause`）后十几秒，三个端点仍然是 200，正文变成 `{"status":"pass","state":"Degraded"}`；数据库恢复后回到 `Ready`。

### 启动顺序与探针时限

宿主按这个顺序启动：

1. 表结构升级（`BasicApp:Schema:AutoUpgrade` 开启时，缺省开启）。别的节点正在升级时最多等 `BasicApp:Schema:LockWaitMinutes`（缺省 10 分钟）。
2. 各特性依次启动，单个特性的启动时限是 `XiHan:Kernel:StartTimeoutSeconds`（BasicApp 取 60 秒）。
3. 应用进入 `Ready` 之后才开始监听 HTTP 端口。

所以在外面看，升级和启动期间端口是不通的（连接被拒），而不是返回 503；端口一通，状态已经是 `Ready`。启动探针的总时限要覆盖表结构升级：大版本升级、库很大或要等别的节点时，先单独执行 `schema upgrade` 再启动，或者把启动探针的时限放宽，见[版本升级](./upgrade)。

停止时，应用先进入 `Draining`：就绪探针转为 503，负载均衡摘流，存活探针仍是 200，在途调用在 `XiHan:Kernel:StopTimeoutSeconds`（缺省 30 秒）内收尾。编排器给的停机宽限要比它长。

### Kubernetes

宿主目录里的 `xihan.app.json` 是框架打包规范的应用清单，登记了端口（`http` 9710、`grpc` 9711）、绑定 `db`、探针（`startupSeconds` 60、`periodSeconds` 10）、停机宽限（`graceSeconds` 30）与资源请求。框架的打包工具按它生成的探针与下面一致：

```yaml
spec:
  terminationGracePeriodSeconds: 35   # 停机宽限 30 秒再加 5 秒
  containers:
    - name: backend
      ports:
        - name: http
          containerPort: 9710
      startupProbe:
        httpGet: { path: /health/startup, port: http }
        periodSeconds: 10
        timeoutSeconds: 2
        failureThreshold: 6           # 60 秒 ÷ 10 秒
      readinessProbe:
        httpGet: { path: /health/ready, port: http }
        periodSeconds: 10
        timeoutSeconds: 2
        failureThreshold: 3
      livenessProbe:
        httpGet: { path: /health/live, port: http }
        periodSeconds: 10
        timeoutSeconds: 2
        failureThreshold: 3
```

表结构升级放在启动里时，`failureThreshold × periodSeconds` 要大于升级可能花的时间；否则用一个先于 Deployment 执行的 Job 跑 `schema upgrade`。探针的语义见 Kubernetes 文档[配置存活、就绪和启动探针](https://kubernetes.io/zh-cn/docs/tasks/configure-pod-container/configure-liveness-readiness-startup-probes/)。

### Docker Compose

仓库的 `docker-compose.yml` 只给数据库配了健康检查。后端镜像（基于 `mcr.microsoft.com/dotnet/aspnet:10.0`）里没有 `curl` 与 `wget`，但有 `bash`，可以用它的 `/dev/tcp` 发一次请求：

```yaml
  backend:
    # …其余同 docker-compose.yml
    healthcheck:
      test:
        - CMD
        - bash
        - -c
        - >-
          exec 3<>/dev/tcp/127.0.0.1/9710 &&
          printf 'GET /health/ready HTTP/1.1\r\nHost: localhost\r\nConnection: close\r\n\r\n' >&3 &&
          grep -q '"status":"pass"' <&3
      interval: 10s
      timeout: 5s
      retries: 3
      start_period: 60s
```

这段在后端镜像里以非 root 用户实测过，`docker compose ps` 显示 `(healthy)`。加了之后，前端服务可以写 `depends_on: { backend: { condition: service_healthy } }`。`start_period` 要覆盖表结构升级的时间（编排里升级由 `init` 服务先做，后端启动时通常很快）。字段含义见 Docker 文档的 [healthcheck](https://docs.docker.com/reference/compose-file/services/#healthcheck)。

### 反向代理与负载均衡

前端容器的 Nginx 把 `/health/` 转给后端，经前端端口也能探测。开源版 Nginx 没有主动健康检查，只按 `max_fails` / `fail_timeout` 做被动摘除；多实例时用负载均衡器或编排器的健康检查接 `/health/ready`，见[多实例集群](./cluster)。

## 健康项

健康项由各 Provider 自带，BasicApp 另加表结构与插件两项。下表是单实例缺省配置下实际列出的条目，加上配了对应依赖才出现的条目：

| 健康项 | 来自 | 降级条件 |
| --- | --- | --- |
| `persistence.sqlsugar.database` | 平台库 | 连通性探测失败或超时 |
| `persistence.sqlsugar.replicas` | 平台库的从库（配了才有） | 有从库不可读；只看连通，不看复制延迟 |
| `scheduling.database.leader` | 作业调度的领导租约表 | 读不到租约表 |
| `workflow.database.poller` | 工作流到期书签的轮询 | 读不到轮询的表 |
| `messaging.outbox.backlog` | 事务发件箱 | 任一库读不出；未投递超过 `HealthMaxPending`（1000 条）；最老一条等了超过 `HealthMaxPendingAgeSeconds`（300 秒）；死信超过 `HealthMaxDeadLettered`（0，即有死信就降级） |
| `objectstorage.store.<名>` | Files 的每个存储配置（缺省 `local`） | 存储探测失败 |
| `objectstorage.filesystem.capacity` | 框架的文件系统存储（`XiHan:ObjectStorage:FileSystem`） | 已用量达到 `MaxTotalBytes`（缺省 1 GiB） |
| `caching.inmemory.capacity` | 进程内缓存（没配 Redis 时） | 条目数达到 `XiHan:Caching:InMemory:MaxEntries` |
| `messaging.inmemory.capacity` | 进程内消息（没配消息代理时） | 排队消息达到 `XiHan:Messaging:InMemory:MaxQueuedMessages` |
| `caching.redis.connection` | Redis（配了才有） | 运行中断开 |
| `messaging.rabbitmq.connection` / `messaging.redis.connection` | 消息代理（配了才有） | 运行中断开 |
| `localization.database.translations` | 数据库译文 | 加载失败，保留上一份快照 |
| `ai.vectordata.store` | 知识库向量库（配了 Qdrant 才有） | 连不上 |
| `persistence.datasource.<名>` | 代码生成登记的外部数据源 | 连不上 |
| `basicapp.schema` | 表结构升级 | 有租户独立库没升到当前结构版本，这些租户暂不可用；数据带库数与库名 |
| `basicapp.plugins` | 插件模块（开着时） | 有启用的插件在本节点加载失败；数据带失败数与清单 ID |

发件箱的三个阈值在 `XiHan:Messaging:Outbox` 下，探测间隔是 `HealthProbeIntervalSeconds`。周期探测的健康项（数据库、租约、轮询、发件箱、Redis、消息代理、向量库、外部数据源、存储）各按自己配置节的 `HealthProbeIntervalSeconds` 重探，缺省 15 秒；首次探测在启动时同步完成，所以就绪时看到的已是真实状态。

配了 Redis、RabbitMQ 而启动时连不上，宿主直接启动失败，不会进入降级；只有运行中断开才记 `Degraded`、应用照常服务（缓存与消息的调用各自报错）。启动失败的报错见[故障排查](./troubleshooting#启动失败)。

## 服务监控页

「平台管理 › 系统监控 › 服务监控」（`/maintenance/server`）调用操作 `server.get`（`GET /api/server`，权限码 `maintenance.server.read`，平台侧）。内容分两块：

- **运行信息**：.NET 运行时与进程、处理器、内存、磁盘、网卡、显卡、主板与 BIOS。读不到的字段为空，以区分「没有」与「为零」。CPU 使用率与网卡速率由后台按 `XiHan:Observability:Host:SampleIntervalSeconds`（缺省 5 秒）采样，启动后的第一个采样间隔内为空。
- **健康检查**：上表各条目最近一次的结果，每条带 `name`、`state`、`errorCode`、`errorMessage`、`description`、`checkedAt`、`durationMs` 与 `data`。

关于页另用 `server.packages`（`GET /api/server:packages`，同一权限）列出后端的第三方依赖与版本。

服务监控页看的是处理这次请求的那个实例。多实例时每个实例各有一份健康项，要逐个看就直接请求各实例，或者交给遥测平台汇总。

## 追踪与指标

宿主装配的 Full Profile 带 OpenTelemetry 导出（`XiHan:Observability:OpenTelemetry`）。追踪、指标与日志三类信号缺省都开，但**没配导出端点就不导出**。

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `Tracing` / `Metrics` / `Logging` | `true` | 三类信号的开关 |
| `SamplingRatio` | `1` | 根 Span 的采样比例（0–1）；有上游采样决定的沿用上游 |
| `ServiceName` | 入口程序集名 `XiHan.BasicApp.Host` | 资源属性 `service.name`；`service.instance.id` 取机器名 |
| `ServiceVersion` | 入口程序集版本 | 资源属性 `service.version` |
| `Otlp:Endpoint` | 不写 | OTLP 接收端地址，如 `http://otel-collector:4317` |
| `Otlp:Protocol` | `Grpc` | `Grpc` 或 `HttpProtobuf`，必须与 `Endpoint` 一起写 |
| `Otlp:Enabled` | 自动 | 不写时：配了 `Endpoint` 或环境变量 `OTEL_EXPORTER_OTLP_ENDPOINT` 即导出 |
| `Console` | `false` | 同时写到控制台，只用于排查 |
| `Sources` / `Meters` | 不写 | 追加订阅的 ActivitySource 与 Meter，逗号分隔 |

最小配置，用标准环境变量即可：

```bash
OTEL_EXPORTER_OTLP_ENDPOINT=http://otel-collector:4317
# 或写进配置
XiHan__Observability__OpenTelemetry__Otlp__Endpoint=http://otel-collector:4317
XiHan__Observability__OpenTelemetry__ServiceName=basicapp-prod
```

缺省订阅的来源：

| 信号 | 来源 |
| --- | --- |
| 追踪 | `XiHan.Framework`（每次操作调用一个 Span）、`Microsoft.AspNetCore`（入站请求）、`System.Net.Http`（出站调用） |
| 指标 | `XiHan.Framework`、`Microsoft.AspNetCore.Hosting`、`Microsoft.AspNetCore.Server.Kestrel`、`System.Net.Http`、`System.Runtime` |

框架自己的两项指标：`xihan.invocations`（调用次数）与 `xihan.invocation.duration`（耗时直方图，毫秒），都带标签 `xihan.outcome`（`success` / `failure` / `unset`），操作调用另带 `xihan.operation`（操作 ID）。按操作看错误率与延迟就用这两项。

数据库调用缺省不出 Span。要看 SQL 的耗时，把 PostgreSQL 驱动自带的来源加进去：`XiHan__Observability__OpenTelemetry__Sources=Npgsql`；也可以打开慢 SQL 日志，见[日志](./logging)。

后端没有 Prometheus 的抓取端点，指标只经 OTLP 推出。要进 Prometheus，在 OpenTelemetry Collector 里接 Prometheus 导出器，或用 Prometheus 自带的 OTLP 接收。.NET 侧的原理见微软文档[使用 OpenTelemetry 的 .NET 可观测性](https://learn.microsoft.com/zh-cn/dotnet/core/diagnostics/observability-with-otel)。

### 把一次失败串起来

前端每个请求带 W3C `traceparent`，后端沿用它的 trace-id；失败响应的 Problem Details 里有 `traceId`。拿这个 ID 可以：

- 在追踪后端里查整条链路（入站请求、操作 Span、出站 HTTP）；
- 在「系统日志 › 链路追踪」里按 trace-id 把访问、操作、异常、出站调用等审计日志串成时间线（`traces.timeline`，见[日志审计](../backend/logging#链路追踪)）。

## 告警建议

| 信号 | 怎么取 | 建议 |
| --- | --- | --- |
| 进程是否活着、能否接流量 | 三个探针 | 交给编排器；连续失败才处置 |
| 是否降级 | 定时取 `/health/ready` 的 `state` | 不是 `Ready` 就告警 |
| 哪一项降级 | 日志 `Health item '<名>' changed from Ready to Degraded: <错误码> <原因>`（警告级，类别 `XiHan.Framework.Kernel.Hosting.PeriodicHealthContributor`） | 按健康项名分级；恢复时有 `changed from Degraded to Ready.` |
| 维护模式 | 日志与前端的 503（`RUNTIME_UNAVAILABLE_003`） | 升级窗口外出现即告警，见[版本升级](./upgrade) |
| 错误率与延迟 | 指标 `xihan.invocations`、`xihan.invocation.duration` | 按 `xihan.operation` 分组 |
| 从库复制延迟 | 数据库自己的监控（PostgreSQL 的 `pg_stat_replication`） | 健康项只看连通，落后很多的从库照常接读流量 |
| 发件箱死信 | 健康项 `messaging.outbox.backlog` 的 `deadLettered` | 缺省有一条死信就降级 |

容量类健康项（进程内缓存、进程内消息、文件系统存储）不发变动日志，只在服务监控页与 `state` 上体现。

## 常见问题

**就绪探针一直是 200，功能却不正常？** 看正文的 `state`。`Degraded` 时去服务监控页看哪一项降级，或在日志里找 `Health item`。

**Pod 在升级新版本时被反复重启？** 启动探针的时限短于表结构升级。先用 Job 执行 `schema upgrade`，或放宽 `startupProbe` 的 `failureThreshold`。

**`/health/details` 返回 404？** BasicApp 不映射详情端点，详情只在服务监控页给持有权限的人看。

**升级期间探针还通吗？** 通。维护模式只拦业务请求，`/health` 与 `/.well-known/` 放行，负载均衡照常探测；见[版本升级](./upgrade)。

## 延伸阅读

- [日志](./logging) · [故障排查](./troubleshooting) · [多实例集群](./cluster)
- [健康与可观测性](../backend/health-observability)（开发视角） · [配置参考](../configuration)
- Kubernetes：[配置存活、就绪和启动探针](https://kubernetes.io/zh-cn/docs/tasks/configure-pod-container/configure-liveness-readiness-startup-probes/)
