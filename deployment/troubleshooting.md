来源：https://basicapp.docs.xihanfun.com/deployment/troubleshooting

# 故障排查

本页按现象列出部署后常见的问题：在日志或响应里看到什么、为什么、怎么处理，适用于部署与运维人员。开发时的问题见各后端页面的「常见问题」。

## 先收集信息

动手改之前，先把这几样拿到手：

```bash
# 容器状态与重启次数
docker compose ps
# 后端与 init 最近的日志（命令模式的日志在 init 里）
docker compose logs --tail 200 init backend
# 直接部署时
journalctl -u xihan-basicapp -n 200 --no-pager
# 应用状态
curl -s http://127.0.0.1:9710/health/ready
```

日志里先找级别为 `crit`、`fail` 的条目与 `Unhandled exception`，最后一条致命错误通常就是原因。用户报错时让对方提供提示框里的错误码与 `traceId`，在日志里搜 `Unhandled exception during invocation '<traceId>'`，或在「平台管理 › 系统日志 › 链路追踪」里按 trace-id 查，见[日志](./logging)。

<DeployOpsTroubleshootTreeDiagram />

## 启动失败

宿主在开始监听之前就会核对配置、连接依赖、升级表结构，任何一步不过都直接退出，不会带病运行。容器表现为反复重启（`restart: unless-stopped`），systemd 表现为 `status=1/FAILURE` 后按策略重启。

### 配置

| 日志关键字 | 原因 | 处理 |
| --- | --- | --- |
| `Binding 'db' (XiHan:Bindings:db) must provide the platform database connection string.` | 没有数据库绑定，或环境变量没传进进程 | 设置 `XiHan__Bindings__db__value` 等三项；systemd 检查 `EnvironmentFile` 路径，Compose 检查 `.env` 是否在同一目录 |
| `Database provider '<名>' is not supported; use one of postgresql, mysql, sqlserver, oracle, sqlite.` | `XiHan:Bindings:db:provider` 写错 | 改成支持的值 |
| `The JWT secret must be at least 32 bytes of UTF-8 text without lone surrogates.` | JWT 密钥缺失或太短 | 生成至少 32 字节的随机值，见[安全加固](./security#密钥) |
| `XiHan:ObjectStorage:SignedUrls:Secret is required and must be at least 32 bytes of UTF-8 text.` | 签名地址密钥缺失或太短 | 同上 |
| `… must be a list such as '…:0', but was the single value ''.` | 列表类的配置写成了空字符串或空数组（如 `XiHan:Auditing:Exclude`） | 没有内容时整项不写；要写就按 `键__0`、`键__1` 逐项写 |
| `'BasicApp:ForwardedHeaders:KnownNetworks' contains '…', which is not a CIDR network with a zero host part; put single addresses in KnownProxies.` | 网段写错，或把单个地址写进了网段 | 网段写成主机位为零的形式（`172.30.0.0/24`），单个地址写进 `KnownProxies` |
| `Only one message broker can be configured, but both RabbitMQ and Redis Streams are: …` | 同时配了 RabbitMQ 与 Redis 两个消息代理 | 只留一个；`queue` 绑定的类型决定用哪个 |

配置值写错的报错大多是 `System.ArgumentException`，消息里带完整的配置键，按键名到[配置参考](../configuration)里查写法。

### 依赖连不上

| 日志关键字 | 原因 | 处理 |
| --- | --- | --- |
| `Startup aborted: schema upgrade failed (RUNTIME_UNAVAILABLE_001): …` 后面跟 `English Message : Connection open error . Exception while connecting…` | 启动时连不上平台库（表结构升级是第一步，所以报在这里） | 核对主机、端口、库名、账号密码；容器里的主机名是服务名（`db`），不是 `localhost`；看数据库是否就绪、`pg_hba.conf` 是否放行 |
| `Failed to connect to Redis: It was not possible to connect to the redis server(s).` | 配了 Redis 而连不上 | 核对 `cache` 绑定的地址与密码；Redis 不是必需的，不用时删掉这个绑定 |
| `Feature 'xihan.messaging.rabbitmq' failed.`，`Failed to connect to RabbitMQ.` | 配了 RabbitMQ 而连不上 | 核对 `queue` 绑定；不用时删掉这个绑定 |

配了的依赖连不上就启动失败，不会悄悄退回进程内实现：多实例时一个实例用了内存缓存、其他实例用 Redis，比直接失败更难排查。

SqlSugar 的异常有中英两段提示，中文段在 Windows 控制台上可能是乱码，按英文段 `English Message : …` 搜索。

### 表结构升级

| 日志关键字 | 原因 | 处理 |
| --- | --- | --- |
| `Startup aborted: schema upgrade failed (RUNTIME_UNAVAILABLE_001): …`（连接以外的原因） | 某个升级脚本执行失败 | 看消息与「系统服务 › 升级记录」里失败的那一步，修正后重试，见[版本升级](./upgrade#失败与回退) |
| `Startup aborted: schema upgrade failed (RUNTIME_UNAVAILABLE_002): Another node is still upgrading the database schema after <n> minutes.` | 别的节点持着升级锁，等到了 `LockWaitMinutes` 还没完 | 确认持锁节点是否还在升级；它已经退出时等锁过期，或在「版本管理」里释放锁 |
| `Startup aborted: schema upgrade failed (RUNTIME_VALIDATION_004): The database schema version '<x>' is newer than this application (<y>).` | 库被更新的版本升级过，运行的程序更旧 | 换回匹配的版本；要回到旧版本只能还原备份 |
| `RUNTIME_VALIDATION_003` | 发布目录里的 `Schema` 目录结构不对 | 用完整的发布产物 |

## 端口不通、探针失败

**启动中连接被拒。** 宿主在应用进入 `Ready` 之后才开始监听，表结构升级与等锁期间端口是关着的。日志里出现 `Application state is 'Ready'.` 和 `Now listening on: …` 之前连不上是正常的；探针的时限要覆盖这段时间，见[健康检查与监控](./monitoring#启动顺序与探针时限)。

**一直连不上。** 依次检查：

1. 监听地址：日志里的 `Now listening on:`。直接部署时 `appsettings.json` 缺省只听 `http://localhost:9710`，别的机器连不上；容器镜像已改成 `http://+:9710`。
2. 端口映射：`docker compose ps` 的 `PORTS` 一列。
3. 反向代理：Nginx 的 `proxy_pass` 指向的主机与端口，Nginx 自己的错误日志（`502 Bad Gateway` 是连不上后端，`504` 是后端超时）。

**容器在 `docker compose up` 后一直等 `init`。** `init` 执行 `schema upgrade` 与 `seed`，失败即非零退出，后端不启动。`docker compose logs init` 看原因；没配 `SUPERADMIN_PASSWORD` 的新库会报 `IDENTITY_VALIDATION_026`。

**探针是 200，但功能不正常。** 看正文的 `state`，见下文[降级与变慢](#降级与变慢)。

## 请求报错

错误响应是 Problem Details，`code` 字段是错误码。按 HTTP 状态分流：

| 状态 | 错误码 / 来源 | 含义与处理 |
| --- | --- | --- |
| 401 | `SECURITY_DENIED_001` 此调用需要认证 | 没带令牌。前端会跳登录；接口调用方检查 `Authorization` 头 |
| 401 | `SECURITY_DENIED_003` 令牌无效、已过期或签名不符 | 令牌过期且刷新失败，或 JWT 密钥变过。多实例时各实例的 `XiHan:Security:Jwt:Secret` 必须相同，否则请求落到别的实例就 401 |
| 403 | `SECURITY_DENIED_002` / `SECURITY_DENIED_004` 等 | 已登录但没有权限，或被访问策略拦下。看角色授权与「条件命中」日志，见[权限](../backend/permission) |
| 413 | Nginx 的 `413 Request Entity Too Large` 页面 | 请求体超过 Nginx 的 `client_max_body_size`，见下文[文件上传](#文件上传与下载) |
| 429 | `KERNEL_UNAVAILABLE_002` | 触发了内核限流（`XiHan:Kernel:Resilience`）。放宽上限或检查调用方是否在重试风暴 |
| 429 | `IDENTITY_UNAVAILABLE_001` 登录尝试过于频繁 | 登录节流。所有用户都被挡时，多半是转发头没配，所有请求都算成了代理的地址，见[安全加固](./security#转发头与客户端地址) |
| 503 | `RUNTIME_UNAVAILABLE_003`，带 `Retry-After: 30` | 维护模式：有节点正在升级表结构。升级完自动恢复；没有在升级却一直这样，是残留的升级锁，见[版本升级](./upgrade#失败与回退) |
| 503 | `RUNTIME_UNAVAILABLE_007` | 这个租户的独立库还没升级到当前版本。在「版本管理」里对这个库重试升级 |
| 503 | `RUNTIME_UNAVAILABLE_008` | 这个租户配了独立库还没初始化。在「租户管理」里初始化它的独立库 |
| 503 | `CACHING_UNAVAILABLE_001` 等其他 `*_UNAVAILABLE_*` | 依赖暂时不可用（缓存、存储等），看对应的健康项 |
| 502 / 504 | Nginx | 后端没在运行或处理超时，看后端日志 |

### 登录

| 现象 | 原因 | 处理 |
| --- | --- | --- |
| `IDENTITY_VALIDATION_007` 验证码错误或已过期 | 验证码 5 分钟内有效、只能用一次；多实例没配 Redis 时，验证码在一个实例生成、到另一个实例校验 | 刷新验证码重试；多实例必须配 Redis，见[多实例集群](./cluster) |
| 登录失败次数过多，请在 N 秒后再试 | 连续输错锁定（缺省 5 次锁 15 分钟） | 等锁定过期，或由管理员在用户管理里解锁（`users.unlock`） |
| 两步验证的码总是不对 | 服务器时间不准，或密钥环换过 | 校准服务器时间（NTP）；密钥环换过只能重置这个账号的两步验证，见[备份与恢复](./backup#常见问题) |
| 升级或重新部署后所有人被踢出 | JWT 密钥变了 | 重新登录即可；密钥要在部署之间保持不变 |

### 跨域

浏览器控制台报 CORS 错误、预检请求（`OPTIONS`）返回 404 且没有 `Access-Control-Allow-Origin`：前端与后端不同源，而 `BasicApp:Cors:AllowedOrigins` 里没有前端的来源。同源部署（经同一个反向代理）不会遇到这个问题；分开部署时把前端的完整来源写进 `AllowedOrigins`，见[配置参考](../configuration#basicapp-cors)。

## 文件上传与下载

| 现象 | 原因 | 处理 |
| --- | --- | --- |
| 小文件能传、大文件失败，响应是 Nginx 的 413 页面 | 大文件分片上传（每片 `BasicApp:Files:UploadPartBytes`，缺省 8 MiB）经 `/blobs/` 直传，而 `/blobs/` 的 location 没写 `client_max_body_size`，用的是 Nginx 缺省的 1 MB | 在 `location /blobs/` 里加 `client_max_body_size 100m;`（与 `/api/` 一致） |
| 超过 100 MB 的文件被拒 | `BasicApp:Files:MaxUploadBytes` 缺省 100 MiB，Nginx 的 `/api/` 也是 100m | 两处一起调大 |
| 之前复制的下载地址打不开 | 签名地址缺省 30 分钟有效（`BasicApp:Files` 的签名有效期）；或签名地址密钥变过 | 在页面上重新获取地址；密钥要在部署之间保持不变 |
| 附件打不开、文件详情显示损坏 | 文件存储目录没挂卷、换了卷，或还原时库与文件不是同一时间点 | 确认 `BasicApp:Files:LocalRootPath` 在持久卷上；在存储副本里点「校验」确认，见[备份与恢复](./backup) |

## 实时通信

聊天、站内通知与通话依赖 `/hubs/` 上的 SignalR。

- **连接反复断开或一直是长轮询**：反向代理没有转发 WebSocket 升级。Nginx 的 `location /hubs/` 要有 `proxy_http_version 1.1` 与 `Upgrade`、`Connection` 两个头，`proxy_read_timeout` 要长于心跳（仓库配置是 300 秒），见 [Nginx](./nginx)。
- **协商请求返回 401**：没带令牌或令牌过期，前端会刷新令牌后重连。
- **多实例时只有部分人收到推送**：各实例之间没有共享背板。多实例要配 Redis，见[多实例集群](./cluster)。
- **通话只能在同一个网络里接通**：没有 TURN 中继，见 [TURN 中继](./turn)。

## 降级与变慢

`/health/ready` 返回 `{"status":"pass","state":"Degraded"}` 时，应用还在服务，但有部件不健康。到「平台管理 › 系统监控 › 服务监控」看哪一项不是 `Ready`，或在日志里找：

```text
warn: XiHan.Framework.Kernel.Hosting.PeriodicHealthContributor[…]
      Health item '<名>' changed from Ready to Degraded: KERNEL_UNAVAILABLE_005 Health probe '<名>' failed: <异常类型>
```

| 健康项 | 常见原因 |
| --- | --- |
| `persistence.sqlsugar.database`、`scheduling.database.leader`、`workflow.database.poller` | 平台库连不上或很慢（同时降级时基本就是库的问题） |
| `messaging.outbox.backlog` | 消息派发积压或出现死信：消息代理断开、某个订阅方一直失败 |
| `caching.redis.connection`、`messaging.*.connection` | Redis、RabbitMQ 运行中断开 |
| `objectstorage.store.<名>` | 存储不可达（S3 网络、本地目录权限） |
| `objectstorage.filesystem.capacity`、`caching.inmemory.capacity`、`messaging.inmemory.capacity` | 进程内实现到了容量上限 |
| `basicapp.schema` | 有租户独立库没升级到当前版本 |
| `basicapp.plugins` | 有插件在这个节点加载失败 |

完整的健康项清单与降级条件见[健康检查与监控](./monitoring#健康项)。

**变慢**：先看慢 SQL 日志（`Slow SQL took <毫秒> ms: …`，缺省阈值 1 秒），再看指标 `xihan.invocation.duration` 按操作分组哪个慢，见[日志](./logging#sql-诊断日志)。审计日志队列满时会告警 `The audit log queue is full; <n> logs have been dropped so far.`，说明库写入跟不上。

## 外部调用失败

Webhook、AI 模型、第三方登录、邮件、S3 存储等连不上，日志里有：

```text
The outbound address policy denied the connection to '<主机>:<端口>', which resolved to <地址>.
```

出站地址策略缺省只放行公网地址，目标在内网（MinIO、内网 SMTP、自建模型服务）时被拒。用 `XiHan:Security:Outbound:AllowedHosts` 或 `AllowedNetworks` 只放行这几个，改完重启，见[安全加固](./security#出站连接)。

没有这条警告、但外部调用仍然失败时，在「系统日志 › 出站调用日志」里看请求地址、状态与耗时。

## 容器特有的问题

| 现象 | 原因 | 处理 |
| --- | --- | --- |
| 开了插件模块，插件解包或加载失败 | 插件缓存目录缺省是 `App_Data/plugins`，相对 `/app`；镜像里的 `app` 用户对 `/app` 没有写权限 | 设 `BasicApp__Plugins__CacheDirectory=/app/data/plugins`，放到可写的数据卷里 |
| 访问日志与登录日志里的地址都是同一个 | 转发头没有信任 Nginx 所在网段 | `BasicApp__ForwardedHeaders__KnownNetworks__0` 写编排网络的网段 |
| 重建容器后上传的文件、两步验证都没了 | `/app/data` 没挂卷，或 `init` 与 `backend` 用了不同的卷 | 两者共用 `backend-data` 卷，见 [Docker Compose 部署](./docker-compose) |
| 日志把磁盘占满 | `json-file` 驱动缺省不轮转 | 配 `max-size` 与 `max-file`，见[日志](./logging#去向) |

## 租户独立库

| 现象 | 原因 | 处理 |
| --- | --- | --- |
| 某个租户的请求都是 503 `RUNTIME_UNAVAILABLE_007` | 这个租户的库没升级到当前版本 | 「版本管理」里看失败原因，修好后重试升级 |
| 某个租户的请求都是 503 `RUNTIME_UNAVAILABLE_008` | 这个租户配了独立库还没初始化 | 「租户管理」里初始化它的独立库；初始化失败的看失败原因，修好后再初始化 |
| `RUNTIME_UNAVAILABLE_004` | 租户的连接串解不开：密钥环换过或密文被改过 | 还原原来的密钥环，见[备份与恢复](./backup) |
| `RUNTIME_UNAVAILABLE_005` | 初始化或读取租户独立库失败 | 看日志里的数据库异常：库是否存在、账号权限、网络 |

## 求助时提供什么

提 Issue 或找支持时附上：

- 部署方式（Docker Compose、systemd、Kubernetes）与数据库类型；
- `curl -s http://<后端>/health/ready` 的输出，与服务监控页里不是 `Ready` 的健康项；
- 出错前后的日志（去掉密钥、连接串与个人信息）；
- 用户看到的错误码与 `traceId`；
- 最近做过的变更：升级、改配置、换密钥、还原备份。

## 延伸阅读

- [健康检查与监控](./monitoring) · [日志](./logging) · [版本升级](./upgrade) · [安全加固](./security)
- [配置参考](../configuration) · [命令行](../backend/cli)
