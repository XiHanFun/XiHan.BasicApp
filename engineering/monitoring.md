来源：https://basicapp.docs.xihanfun.com/engineering/monitoring

# 监控与日志

先接上健康检查，出问题时才能第一时间知道；再学会看日志，知道问题出在哪。这两样不用装任何东西，要看指标和调用链时再接 OpenTelemetry。

## 它现在正常吗

```bash
curl http://127.0.0.1:9710/health/ready    # {"status":"pass","state":"Ready"}
```

| 地址 | 回答什么 | 不正常时 |
| --- | --- | --- |
| `/health/startup` | 启动完了没有 | 503 |
| `/health/ready` | 能不能接请求 | 503 |
| `/health/live` | 进程有没有坏掉、要不要重启 | 503 |

返回 502 或连不上，是进程没起来，或正在升级表结构；去看下面的运行日志。

监控系统定时取 `/health/ready`，除了看状态码，还要看 `state`。数据库断开这类情况是 `Degraded`：状态码仍是 200，应用还在运行，但有东西坏了。只看状态码会漏掉。

哪一项坏了、原因是什么，在「平台管理 › 系统监控 › 服务监控」里看，那里还有 CPU、内存和磁盘。出问题的排在最前面，带着原因和错误码。最常见的几项：

| 健康项 | 页面上的名字 | 降级说明 |
| --- | --- | --- |
| `persistence.sqlsugar.database` | 平台数据库 | 平台库连不上 |
| `caching.redis.connection` | Redis 缓存 | Redis 断开 |
| `messaging.outbox.backlog` | 消息发件箱 | 消息积压超过 1000 条或 5 分钟，或者有处理失败、不再重试的消息 |
| `objectstorage.store.<名称>` | 文件存储 \<名称\> | 某个文件存储连不上 |
| `basicapp.schema` | 租户库结构 | 有租户的独立库没升级成功，见[表结构升级](/engineering/schema) |
| `basicapp.plugins` | 插件加载 | 有插件加载失败 |

## 让平台自动处理

Kubernetes 用三个探针，停机宽限要比应用的 30 秒收尾长一点：

```yaml
spec:
  terminationGracePeriodSeconds: 35
  containers:
    - name: backend
      startupProbe:
        httpGet: { path: /health/startup, port: 9710 }
        periodSeconds: 10
        failureThreshold: 30     # 给表结构升级留 5 分钟
      readinessProbe:
        httpGet: { path: /health/ready, port: 9710 }
        periodSeconds: 10
      livenessProbe:
        httpGet: { path: /health/live, port: 9710 }
        periodSeconds: 10
```

应用升级完表结构才开始监听，在那之前端口是不通的。启动探针给的时间太短，会在升级途中把它杀掉。

Docker Compose 的镜像里没有 `curl`，用 bash 自带的网络功能检查：

```yaml [docker-compose.yml]
  backend:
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

## 看日志

<DeployOpsLogFlowDiagram />

日志有两份，用处不同：

- **运行日志**：程序自己的输出，只写到控制台，不写文件。用 `docker compose logs -f backend` 或 `journalctl -u xihan-basicapp -f` 看，启动失败、连不上依赖都在这里。
- **审计日志**：谁在什么时候做了什么、哪里报了异常，存在数据库里，在「平台管理 › 系统日志」里查，见[审计日志](/advanced/auditing)。

一次正常的启动，运行日志末尾有 `Now listening on`。出问题时先搜这几句：

| 日志里有 | 说明 |
| --- | --- |
| `Startup aborted` | 启动中断了，原因写在同一行后面 |
| `Application state is 'Degraded'`、`changed from … to Degraded` | 某个依赖坏了，写着是哪一项 |
| `SQL failed` | SQL 执行出错，附带那条 SQL |

用户反馈某个操作报错时，先到「异常日志」按时间和账号找，再从「链路追踪」看那次请求前后发生了什么。

要送进日志平台时，把控制台输出换成一行一条的 JSON：

```ini
Logging__Console__FormatterName=json
Logging__Console__FormatterOptions__UseUtcTimestamp=true
Logging__Console__FormatterOptions__TimestampFormat=yyyy-MM-ddTHH:mm:ss.fffK
```

排查时可以临时调低级别，看完改回去，量很大：

```ini
Logging__LogLevel__XiHan=Debug
```

::: warning 容器日志要限制大小
Docker 缺省不清理容器日志，时间长了会占满磁盘。给后端加上：

```yaml [docker-compose.yml]
  backend:
    logging:
      driver: json-file
      options:
        max-size: "50m"
        max-file: "5"
```
:::

## 查慢 SQL

执行超过 1 秒的 SQL 和执行出错的 SQL，缺省就会写进运行日志，搜 `Slow SQL took` 和 `SQL failed`。都在 `BasicApp:Database` 下调：

| 配置 | 缺省 | 说明 |
| --- | --- | --- |
| `SlowSqlThresholdMilliseconds` | `1000` | 超过多少毫秒算慢 |
| `LogSql` | `false` | 记下每一条 SQL，只在排查时短时间打开 |

## 接 OpenTelemetry

已经有 Grafana、Jaeger 这类平台时，配一个接收地址，调用链、指标和日志会一起发过去：

```ini
OTEL_EXPORTER_OTLP_ENDPOINT=http://otel-collector:4317
XiHan__Observability__OpenTelemetry__ServiceName=basicapp-prod
```

没配地址就什么都不发。请求量大时用 `XiHan__Observability__OpenTelemetry__SamplingRatio=0.1` 只采一部分。最有用的两个指标是 `xihan.invocations`（调用次数）和 `xihan.invocation.duration`（耗时），按操作分组就能看出哪个接口慢、哪个在报错。

## 该设哪些告警

| 看什么 | 什么时候告警 |
| --- | --- |
| `/health/ready` | 不通，或者 `state` 不是 `Ready` |
| 磁盘 | 数据库和数据目录所在的盘，用到八成 |
| 证书 | 到期前两周 |
| 备份 | 当天没有产生新文件，或者大小明显变小 |

定时任务失败会自动给平台管理员发站内信，配了邮件时同时发邮件。收件的角色和发送间隔在系统参数「作业失败告警」里改。

## 审计日志会不会越来越大

不会，过期的每天自动删，保留几天、哪些不记，见[审计日志](/advanced/auditing#日志太多怎么办)。日志按月分表，每个月第一次写入时建新表，所以应用用的数据库账号要一直有建表权限。

## 相关

- 按现象查原因：[常见问题与排查](/reference/troubleshooting)
- 开发时按一个追踪 ID 查到底：[调试](/basics/debugging)
