来源：https://basicapp.docs.xihanfun.com/deployment/cluster

# 多实例集群

把后端扩成多个相同的实例，前面放一个负载均衡，一台挂了别的接着服务，吞吐也能随实例数增加。本页讲 BasicApp 在多实例下每样能力能不能用、要外置什么、负载均衡怎么配，以及从单机扩到多实例的检查清单。集群的一般概念见[集群与水平扩展](/concepts/cluster)。

## 要不要上多实例

| | 单实例 | 多实例 |
| --- | --- | --- |
| 外部依赖 | 只要数据库，缓存与消息都在进程内 | 另要 Redis、共享存储，建议再配消息代理 |
| 可用性 | 进程或机器挂了即停服 | 一个实例挂了，其余照常服务 |
| 吞吐 | 受一台机器限制 | 后端随实例数增加；数据库仍是同一个 |
| 运维 | 简单 | 要管负载均衡、会话粘滞、共享目录与滚动发布 |

**选择建议**：一台机器够用就用单实例（[Docker Compose 一体部署](./docker-compose)），省掉所有外部依赖。要高可用、或单台机器的 CPU 不够时再上多实例。瓶颈在数据库时加实例没用，先看慢查询、升配数据库，读多写少的可以加[从库](#读写分离)。

## 整体结构

<DeployClusterTopologyDiagram />

实例之间不直接通信，也不在本机保存要跨请求的状态：

- **数据库**里有会话与刷新令牌、作业的选主与领取、工作流的轮询租约、表结构升级锁；这些天然跨实例。
- **Redis** 承担共享缓存、分布式锁、限流计数，以及 SignalR 背板与在线状态。
- **消息代理**（RabbitMQ 或 Redis Streams）承载跨实例的领域事件与广播。
- **共享存储**放上传的文件与数据保护密钥。
- **负载均衡**把接口类请求分给任一实例，把实时推送的连接固定在同一个实例上。

<DeployClusterStateDiagram />

## 各项能力的结论

| 方面 | 结论 | 要做的事 |
| --- | --- | --- |
| 接口与负载均衡 | 支持 | 接口无状态，任一实例都能处理；`/hubs/` 要会话粘滞，见[负载均衡](#负载均衡) |
| 登录、令牌与会话 | 支持 | 各实例同一把 `XiHan:Security:Jwt:Secret`；配 Redis，吊销才立即对所有实例生效 |
| 缓存与分布式锁 | 支持 | 配 Redis；不配时各实例各一份、锁只在本实例内有效 |
| 消息 | 支持 | 配 RabbitMQ 或 Redis Streams，二选一 |
| 实时推送 | 支持 | 配 Redis（背板），`/hubs/` 会话粘滞；要立即断开别的实例上被踢的连接，还要配消息代理 |
| 定时作业、工作流的到期轮询 | 支持 | 不用配，经数据库选主与领取 |
| 发信与 Telegram 机器人 | 支持 | 不用配，见[后台任务的分工](#后台任务的分工) |
| 文件存储 | 支持 | 本地存储挂共享目录，或改用 S3 兼容服务 |
| 数据保护密钥 | 支持 | `BasicApp:DataProtection:KeysDirectory` 指向各实例共享的目录 |
| 表结构升级 | 支持 | 升级锁在库里，同一时刻只有一个节点升级，其他节点进入维护模式 |
| 导出与导入任务 | 部分支持 | 实例启动时会把**所有**排队中与执行中的任务记为中断，包括别的实例正在跑的，见[导出与导入](#导出与导入) |
| 读写分离 | 部分支持 | 只给平台库，只在 PostgreSQL 上实测过，不保证读己之写，见[读写分离](#读写分离) |
| 按节点角色分工（`XiHan:Hosting:Roles`） | 不建议 | BasicApp 没有按角色验证过，各实例配成一样，见[节点角色](#节点角色) |

## 快速开始：在一台机器上演练

下面在一台机器上起两个后端实例、一个 Redis 和一个负载均衡，用来体验与验证多实例的行为。生产环境的实例分布在多台机器上，配置要点相同。

1. 按 [Docker Compose 一体部署](./docker-compose)准备好 `.env`，并构建两个镜像：

   ```bash
   docker compose build
   ```

2. 在仓库根目录新建下面两个文件：

   ::: code-group

   ```yaml [docker-compose.cluster.yml]
   # 在一台机器上演练两个后端实例：先用 docker-compose.yml 构建好两个镜像，再
   #   docker compose -f docker-compose.cluster.yml up -d
   # 只用来体验与验证多实例的行为；生产的实例分布在多台机器上
   name: xihan-basicapp-cluster

   x-backend-env: &backend-env
     ASPNETCORE_ENVIRONMENT: Production
     XiHan__Bindings__db__type: connection:relational
     XiHan__Bindings__db__provider: postgresql
     XiHan__Bindings__db__value: Host=db;Port=5432;Database=${POSTGRES_DB};Username=${POSTGRES_USER};Password=${POSTGRES_PASSWORD}
     # Redis 兼做共享缓存、分布式锁、SignalR 背板与消息代理（Redis Streams）
     XiHan__Bindings__cache__type: cache:distributed
     XiHan__Bindings__cache__value: redis:6379
     XiHan__Bindings__queue__type: cache:distributed
     XiHan__Bindings__queue__value: redis:6379
     # 各实例同一份密钥
     XiHan__Security__Jwt__Secret: ${JWT_SECRET}
     XiHan__ObjectStorage__SignedUrls__Secret: ${SIGNED_URLS_SECRET}
     BasicApp__Seed__SuperAdminPassword: ${SUPERADMIN_PASSWORD}
     BasicApp__ForwardedHeaders__KnownNetworks__0: 172.30.1.0/24
     # 表结构升级只由 init 执行，实例启动时不取升级锁
     BasicApp__Schema__AutoUpgrade: "false"

   x-backend: &backend
     image: xihan-basicapp-backend:local
     environment: *backend-env
     volumes:
       # 文件、数据保护密钥与 blobs，所有实例共用一个卷
       - app-data:/app/data
     networks: [cluster]

   services:
     db:
       image: postgres:19-alpine
       environment:
         POSTGRES_DB: ${POSTGRES_DB}
         POSTGRES_USER: ${POSTGRES_USER}
         POSTGRES_PASSWORD: ${POSTGRES_PASSWORD}
       volumes:
         - db-data:/var/lib/postgresql
       healthcheck:
         test: ["CMD-SHELL", "pg_isready -U $${POSTGRES_USER} -d $${POSTGRES_DB}"]
         interval: 5s
         timeout: 3s
         retries: 20
       networks: [cluster]

     redis:
       image: redis:8-alpine
       networks: [cluster]

     init:
       <<: *backend
       entrypoint: ["/bin/sh", "-c", "dotnet XiHan.BasicApp.Host.dll schema upgrade && dotnet XiHan.BasicApp.Host.dll seed"]
       depends_on:
         db: { condition: service_healthy }
         redis: { condition: service_started }

     api-1:
       <<: *backend
       restart: unless-stopped
       depends_on:
         init: { condition: service_completed_successfully }

     api-2:
       <<: *backend
       restart: unless-stopped
       depends_on:
         init: { condition: service_completed_successfully }

     # 前端镜像换上负载均衡的配置：托管前端产物，并把后端路径分到两个实例
     frontend:
       image: xihan-basicapp-frontend:local
       volumes:
         - ./cluster-nginx.conf:/etc/nginx/conf.d/default.conf:ro
       ports:
         - "8090:80"
       depends_on: [api-1, api-2]
       restart: unless-stopped
       networks: [cluster]

   volumes:
     db-data:
     app-data:

   networks:
     cluster:
       ipam:
         config:
           - subnet: 172.30.1.0/24
   ```

   ```nginx [cluster-nginx.conf]
   # 接口类路径：任一实例都能处理，按当前连接数最少分配
   upstream basicapp_api {
       zone basicapp_api 64k;
       least_conn;
       server api-1:9710 max_fails=3 fail_timeout=10s;
       server api-2:9710 max_fails=3 fail_timeout=10s;
   }

   # SignalR：按客户端地址固定到一个实例（会话粘滞）
   upstream basicapp_hubs {
       zone basicapp_hubs 64k;
       ip_hash;
       server api-1:9710;
       server api-2:9710;
   }

   server {
       listen 80;
       server_name _;
       root /usr/share/nginx/html;
       index index.html;

       location / {
           try_files $uri $uri/ /index.html;
       }

       # 操作、文件、OAuth、第三方回调、签名地址与健康检查
       location ~ ^/(api|webhooks|blobs|health)/ {
           proxy_pass http://basicapp_api;
           proxy_set_header Host $host;
           proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
           proxy_set_header X-Forwarded-Proto $scheme;
           client_max_body_size 100m;
       }

       location /hubs/ {
           proxy_pass http://basicapp_hubs;
           proxy_http_version 1.1;
           proxy_set_header Upgrade $http_upgrade;
           proxy_set_header Connection "upgrade";
           proxy_set_header Host $host;
           proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
           proxy_set_header X-Forwarded-Proto $scheme;
           proxy_read_timeout 300s;
           # WebSocket 与 SSE 的访问令牌在查询串里，不写进访问日志
           access_log off;
       }
   }
   ```

   :::

3. 启动：

   ```bash
   docker compose -f docker-compose.cluster.yml up -d
   docker compose -f docker-compose.cluster.yml ps -a   # init 是 Exited (0)，其余是 running
   ```

4. 浏览器打开 `http://localhost:8090`，用 `superadmin` 登录。再开一个隐身窗口用同一个账号登录，然后在第一个窗口打开个人中心的「登录设备」，点「登出其他设备」：隐身窗口立即弹出「会话已失效」。两个窗口的接口请求分散在两个实例上，下线照样对另一个会话立即生效。

演练完删掉：

```bash
docker compose -f docker-compose.cluster.yml down -v
```

::: details 这套演练验证了什么
按上面两个文件实测过（换了镜像名与端口；为了用脚本登录关掉了图形验证码，为了观察分配给 Nginx 加了一个标出上游地址的响应头）：

- 接口请求在两个实例间交替分配；同一客户端的 Hub 协商与 WebSocket 连接始终落在同一个实例。
- 在一个实例上登录，令牌在另一个实例上照常可用；刷新令牌在任一实例上轮换后，旧的刷新令牌在所有实例上都失效。
- 在实例 A 上把会话下线，连在实例 B 上的 WebSocket 立即收到 `ForceLogout`，约 2 秒后被实例 B 断开（断开的广播走的是 Redis Streams）；这个会话随后在任一实例上的请求都返回 `403`（`IDENTITY_DENIED_001`）。
- 在实例 A 上传的文件，签名地址经实例 B 与负载均衡都能下载。
- 重启其中一个实例的整个过程中，经负载均衡与直连另一个实例的请求没有出现非 200 的响应。

容器重建后地址可能变化，Nginx 只在启动与重载时解析上游的名字：重建了 `api-*` 之后执行 `docker compose -f docker-compose.cluster.yml restart frontend`。
:::

## 扩到多实例要配什么

### 共享缓存：Redis

配了 Redis 连接，宿主就把缓存换成跨实例的实现：

```bash
XiHan__Bindings__cache__type=cache:distributed
XiHan__Bindings__cache__value=redis.internal:6379,password=<密码>
```

也可以写 `XiHan:Caching:Redis:Configuration`，两者任选其一。配了之后：

- 共享缓存（授权规则、会话门禁、参数、字典、验证码、两步验证票据、第三方登录与通行密钥的中间状态、登录节流等）都在 Redis，写入方的失效对所有实例同时生效。
- 本机另有一层短时缓存（两级缓存），失效经 Redis 通知各实例一起清掉。
- 分布式锁（同一账号的登录核对排队、验证码核对）跨实例互斥；幂等记录与 `XiHan:Caching:RateLimiting` 的限流计数也跨实例共用。`XiHan:Kernel:Resilience` 的每操作限流仍是每个进程各算各的。
- SignalR 接上 Redis 背板，在线状态汇总各实例的连接。

**不配 Redis 就上多实例会怎样**：会话吊销、改权限在别的实例上最迟要等缓存过期（会话门禁缺省 `BasicApp:Auth:SessionCacheSeconds` = 30 秒）才生效；图形验证码、两步验证、第三方登录、通行密钥这类「先拿一样东西、再提交」的流程，两步落在不同实例上就会失败；推送只送到本实例上的连接。所以多实例必须配 Redis。

Redis 连不上时宿主启动失败，不会退回进程内实现。多套部署共用一个 Redis 时，用 `XiHan:Caching:Redis:KeyPrefix` 区分（SignalR 背板的频道也带这个前缀）。

### 消息代理

跨实例的领域事件、发件箱派发与广播要经消息代理，RabbitMQ 与 Redis Streams 二选一：

::: code-group

```bash [Redis Streams]
# 与缓存共用一个 Redis 也可以
XiHan__Bindings__queue__type=cache:distributed
XiHan__Bindings__queue__value=redis.internal:6379,password=<密码>
```

```bash [RabbitMQ]
XiHan__Bindings__queue__type=queue
XiHan__Bindings__queue__value=amqp://<用户>:<密码>@rabbitmq.internal:5672
```

:::

`queue` 绑定的类型是 `cache:distributed`（或配了 `XiHan:Messaging:Redis:Configuration`）即 Redis Streams，其余是 RabbitMQ；两个都配了启动即报错。

| | RabbitMQ | Redis Streams |
| --- | --- | --- |
| 适合 | 已有 RabbitMQ，或消息量大、要独立运维 | 不想多一个中间件，复用 Redis |
| 要求 | — | Redis 6.2 或更高，`maxmemory-policy` 为 `noeviction` 或 `volatile-*`（会淘汰任意键的策略可能连同未投递的消息一起删掉） |
| 失败重试用尽 | 进死信队列 | 进死信流 |

两种代理的语义相同：

- 各包的消息处理方按主题**竞争消费**，一条消息只由一个实例处理；Realtime 的断开连接、Plugins 的插件变更是**广播订阅**，每个实例都收一份。
- 队列或流由订阅方声明，没人订阅的主题发布即丢弃；订阅方第一次启动之前发出的消息不投递。
- 发件箱每个实例都在派发，投递语义是「至少一次」，BasicApp 的处理方按消息 ID 去重。

**不配消息代理会怎样**：消息只在进程内投递，订阅方在别的实例上收不到；被踢下线的连接在别的实例上只会被移出全部组（不再收到推送），要等客户端收到 `ForceLogout` 自己断开。

`XiHan:Messaging:InstanceId` 留空即可（每次启动生成）；要固定时每个同时在线的实例必须不同，例如用 Pod 名，重复会让广播退化或启动失败。

### 文件与数据保护密钥

镜像把可写的数据都放在 `/app/data`：

| 目录 | 配置 | 多实例 |
| --- | --- | --- |
| `/app/data/files` | `BasicApp:Files:LocalRootPath` | 本地存储的文件：各实例挂同一个共享目录（NFS 等），或把存储配置改成 S3 兼容服务 |
| `/app/data/blobs` | `XiHan:ObjectStorage:FileSystem:RootPath` | 框架缺省的文件系统存储：同上 |
| `/app/data/keys` | `BasicApp:DataProtection:KeysDirectory` | 数据保护密钥环：**必须**共享 |

- 文件的签名地址由 `XiHan:ObjectStorage:SignedUrls:Secret` 签名、不存状态，哪个实例签的都能在别的实例上验证，前提是各实例这把密钥相同。
- 库里加密存放的敏感值（存储与 AI 提供商的访问密钥、双因素密钥、API 凭证、机器人配置、外部数据源连接串等）用数据保护密钥加解密。密钥目录不共享，实例 A 写进去的密文实例 B 解不开。应用名在代码里固定，各实例只要读写同一个目录即可。
- 密钥环以明文文件存放，目录只给运行后端的用户读写，并与数据库一起备份（见[部署前准备](./prerequisites#数据保护密钥)）。

### 密钥与配置一致

各实例用同一份配置，尤其是：

- `XiHan:Security:Jwt:Secret`：一个实例签的访问令牌要在别的实例上验得过；
- `XiHan:ObjectStorage:SignedUrls:Secret`：同上，签名地址；
- 数据库、Redis、消息代理的连接；
- `BasicApp:ForwardedHeaders` 的 `KnownProxies` / `KnownNetworks`：写负载均衡的地址或网段，否则访问日志、登录地点与访问策略看到的都是负载均衡的地址（见[反向代理与负载均衡](/concepts/reverse-proxy)）。中间隔着不止一层代理时，`ForwardLimit` 写代理的层数。

### 负载均衡

前端的 SignalR 客户端先协商、再按 WebSocket、SSE、长轮询的顺序建连接，协商与连接是两次请求，必须落在同一个实例：协商发生在实例 A、连接却到了实例 B 时，B 不认识这个连接，返回 `404`。所以 `/hubs/` 要会话粘滞，其余路径不用。

上面演练里的 `cluster-nginx.conf` 就是推荐的写法，生产环境把 `server` 换成各实例的地址，再加上 HTTPS（见[反向代理与 HTTPS](./nginx)）：

- **接口类路径**（`/api/`、`/blobs/`、`/webhooks/`、`/health/`）用 `least_conn` 或缺省的轮询。上游块里写 `zone`，让 Nginx 的各个工作进程共用一份分配状态；不写时每个工作进程各自轮询，请求少时可能全落在同一个实例上。
- **`/hubs/`** 单独一个上游，用 `ip_hash` 按客户端地址固定实例。`ip_hash` 取 IPv4 地址的前三段做哈希，大量用户经同一个出口访问时会集中到一个实例；要更均匀，可以换成 `hash $remote_addr consistent;`。
- **前面还有一层代理或 CDN** 时，`$remote_addr` 是那层代理的地址，先用 [realip 模块](https://nginx.org/en/docs/http/ngx_http_realip_module.html)（`set_real_ip_from` 与 `real_ip_header`）还原客户端地址，再做哈希。
- **访问令牌在查询串里**：WebSocket 与 SSE 不能带请求头，前端把访问令牌放在 `/hubs/` 的查询串里，Nginx 的访问日志会原样记下。演练配置对 `/hubs/` 关掉了访问日志，需要日志时用不含查询串的 `log_format`。
- **健康检查**：开源 Nginx 只有被动检查（`max_fails` 与 `fail_timeout`），GET 等幂等请求在连不上时会换一个实例重试，POST 不会。云负载均衡或 Kubernetes 用 `/health/ready` 做就绪探针（见[健康检查与监控](./monitoring)）。

### 表结构升级与维护模式

升级锁是平台库版本台账（`sys_version`）上的一行标记，用条件更新抢，同一时刻只有一个节点能升级；租户独立库各有自己的一行。抢不到的节点每 5 秒重试，最多等 `BasicApp:Schema:LockWaitMinutes`（缺省 10 分钟），超时启动失败（`RUNTIME_UNAVAILABLE_002`）；持锁节点崩溃时，锁在 `BasicApp:Schema:LockExpiryMinutes`（缺省 30 分钟）后自动失效。

已经在运行的节点每 10 秒读一次台账，看到别的节点持着没过期的锁就进入维护模式：除 `/health` 与 `/.well-known/` 外的请求都返回 `503`（`RUNTIME_UNAVAILABLE_003`，带 `Retry-After: 30`），锁释放后的下一次读取恢复。维护期间 `/health/ready` 仍返回 200，负载均衡不会把节点摘掉。详见[首次初始化与表结构升级](./initialization)。

`BasicApp:Schema:AutoUpgrade` 开着（缺省）时，**每个实例每次启动**都会取一次锁、把实体与库比对一遍，结构没有变化时只持锁很短一下（实测约 0.1 秒），但别的实例的 10 秒轮询恰好撞上时，会返回 `503` 直到它的下一次轮询。多实例建议像演练那样：实例上关掉 `AutoUpgrade`，表结构升级作为发布的单独一步，用新版本的程序执行一次 `schema upgrade`。

### 读写分离

平台库可以配从库，承接只读工作单元的查询：

```bash
BasicApp__Database__Replicas__0__ConnectionString=Host=pg-replica-1;Port=5432;Database=xihan_basicapp;Username=<用户>;Password=<密码>
BasicApp__Database__Replicas__0__HitRate=10
```

完整配置见[配置参考](/configuration)的 `BasicApp:Database` 与 `XiHan:Persistence:SqlSugar` 两节。配之前先看这几条：

- **跨调用不保证读己之写**：保存之后立刻刷新列表，可能读到从库上还没同步过来的旧值。
- **授权相关的读走主库**：会话门禁、角色指派、权限规则、角色继承、委托、权限条件、访问策略、约束规则、字段安全、套餐门控、API 凭证、OAuth 签名密钥、参数与字典、插件状态等固定读主库，框架的授予与租户目录也读主库，吊销、改密、禁用、撤销角色与停用租户不受复制延迟影响。
- **探测只看连通**：从库连不上时自动摘除、恢复后加回（`XiHan:Persistence:SqlSugar:Replicas`），但落后很多、只要连得上的从库照常接读流量，复制延迟要另外监控。
- **只在 PostgreSQL 上实测过**，MySQL、SQL Server、Oracle 的从库没有实测。
- 只有平台库配从库；独立库租户读写都走它自己的主库。主库不同的连接不能共用从库，启动失败（`PERSISTENCE_VALIDATION_009`）。

## 后台任务的分工

各实例跑同样的后台循环，靠数据库或 Redis 协调，大多不用配：

| 后台任务 | 多实例下怎么跑 |
| --- | --- |
| 定时作业 | 数据库调度：持领导租约（30 秒）的节点负责失联恢复与清理，每次到点的触发由一个节点领取执行。节点 ID 缺省由机器名、进程号与随机数组成，不要在各实例上写成同一个值。见[定时任务](/backend/scheduling) |
| 工作流的到期书签 | 数据库租约，同一时刻只有一个节点轮询；任一节点都能推进任一流程实例 |
| 发件箱 | 每个实例都派发，至少一次投递，处理方去重 |
| 邮件、短信与机器人的发送 | 每个实例都在派发，按条件更新领取，一条只由一个实例发出 |
| Telegram 机器人 | Webhook 模式各实例都能收回调（推荐）；长轮询模式按领导租约选一个实例轮询，它挂了别的实例最迟 `BasicApp:Notification:Telegram:PollingLeaseTimeToLive`（缺省 30 秒）后接手 |
| 数据库译文 | 各实例按版本戳每秒检查一次，变了即重载，另有周期全量刷新 |
| AI 提供商目录 | 配了 Redis 时，一个实例改了配置，别的实例随之重载；没配 Redis 时别的实例要重启才看得到 |
| 插件 | 每个实例从文件存储取包、解到本机目录；变更经广播通知各实例，另有每 60 秒一次的对账兜住漏掉的通知 |
| 审计日志、导出、导入 | 各实例在进程内排队、自己执行 |
| 编号规则 | 严格连续模式在规则行上加锁，跨实例有序；号段模式每个实例各领一段，号码跨实例不保证递增 |

### 导出与导入

导出、导入任务的凭据只在发起它的那个进程的内存里，所以实例启动时会把库里**全部**排队中与执行中的任务记为失败（`interrupted`）——这包括别的实例此刻正在执行的任务。滚动重启、扩容时正在进行的导出与导入会被标成中断，用户需要重新发起。重启与扩容尽量放在没人导出、导入的时候。

## 滚动重启与发布

加减实例与修改配置可以逐台重启，不停服：

1. 在负载均衡的上游里给要停的实例加上 `down`，`nginx -s reload`。`ip_hash` 的上游用 `down` 而不是删掉这一行，其余客户端的分配才不会被打乱。
2. 停止实例。宿主收到停止信号后最多用 `XiHan:Kernel:StopTimeoutSeconds`（缺省 30 秒）收尾，容器的停止宽限要不短于它（`docker stop` 缺省只等 10 秒，在编排里写 `stop_grace_period: 40s`，Kubernetes 写 `terminationGracePeriodSeconds`）。
3. 这个实例上的实时连接会断开，前端自动重连，重连后落到别的实例上。
4. 换好配置或程序后启动，等 `/health/ready` 返回 200，再把 `down` 去掉、重载 Nginx。

升级到新版本时，先备份，再用新版本的程序执行一次 `schema upgrade`（期间旧实例处于维护模式），然后按上面的步骤逐台换成新版本。滚动期间新旧版本同时在跑；版本的更新日志写明了不兼容的变更时，改为停掉全部实例再升级。完整步骤见[版本升级](./upgrade)。

## 检查清单

从单机扩到多实例前逐条确认：

- [ ] 配了 Redis（`cache` 绑定），各实例启动日志里选中了 Redis 缓存
- [ ] 配了消息代理（`queue` 绑定，RabbitMQ 或 Redis Streams 二选一）；用 Redis Streams 时 Redis 的 `maxmemory-policy` 是 `noeviction` 或 `volatile-*`
- [ ] 各实例的 `XiHan:Security:Jwt:Secret`、`XiHan:ObjectStorage:SignedUrls:Secret` 相同
- [ ] `BasicApp:DataProtection:KeysDirectory` 指向各实例共享、可读写的目录，并纳入备份
- [ ] 文件存储挂了共享目录，或改用 S3 兼容服务
- [ ] 负载均衡对 `/hubs/` 做了会话粘滞，并按 WebSocket 转发（`Upgrade`、`Connection` 头与足够长的读超时）
- [ ] `BasicApp:ForwardedHeaders` 信任了负载均衡的地址
- [ ] 实例上关掉了 `BasicApp:Schema:AutoUpgrade`，发布流程里有单独的 `schema upgrade` 一步
- [ ] 就绪探针用 `/health/ready`，容器的停止宽限不短于 30 秒
- [ ] 没有在各实例上把 `XiHan:Scheduling:NodeId`、`XiHan:Messaging:InstanceId` 写成同一个值
- [ ] 知道滚动重启会把进行中的导出、导入标成中断
- [ ] 用了从库时，另有复制延迟的监控

## 进阶与大型项目建议

### 节点角色

框架支持用 `XiHan:Hosting:Roles` 把节点分成只接请求（`http`）与只跑后台（`worker`）两种（见[配置参考](/configuration)）。但只有框架自己的部分按角色启停：BasicApp 自己映射的端点（文件上传、SignalR Hub、OAuth 授权服务与第三方登录等）与各包的后台循环不看角色，每个节点都运行；BasicApp 也没有按角色拆分验证过。建议各实例配成一样，用加实例来扩容。

### 中间件的高可用

多实例消除了后端的单点，数据库、Redis 与消息代理仍各是一个点。要整体高可用，PostgreSQL 用流复制加故障切换，Redis 用哨兵或托管服务，RabbitMQ 用集群与仲裁队列，具体见各自的官方文档。

### Kubernetes

`db`、`cache`、`queue` 三个连接可以按 Service Binding 规范从 `SERVICE_BINDING_ROOT` 目录挂进来，每个绑定一个子目录，内含 `type` 与 `uri` 等文件（见[部署前准备](./prerequisites#kubernetes-service-binding)）。其余部分按本页的要求配：共享的数据目录、各实例同一份密钥、`/hubs/` 的会话粘滞（Ingress 或 Service 的会话亲和）、以 `/health/ready` 做就绪探针。

## 常见问题

**实时推送时有时无，浏览器控制台里 `/hubs/` 返回 404。**
负载均衡没有对 `/hubs/` 做会话粘滞，协商与连接落在了不同实例上。

**负载均衡配了两个实例，请求却总落在同一个上。**
上游块里没有 `zone`，Nginx 的每个工作进程各自轮询。加上 `zone`，或者请求多起来再看。`/hubs/` 用 `ip_hash` 时，同一出口地址的用户本来就落在同一个实例上。

**把用户踢下线后，他在另一台实例上还能用一会儿。**
没配 Redis：会话门禁的缓存各实例一份，最迟 30 秒后生效。配上 Redis 即立即生效。

**登录时验证码总是提示错误。**
没配 Redis：取验证码与提交登录落在了不同实例上。两步验证、第三方登录、通行密钥同理。

**库里加密的配置在某个实例上解不开（解密失败）。**
各实例的数据保护密钥目录不是同一个。把它们指向共享目录；已经用别的密钥环加密写入的值要重新保存。

**文件有时下载得到、有时 404。**
本地存储没有挂共享目录，文件只在上传时落到的那个实例上。

**升级版本时所有实例都返回 503。**
正在执行表结构升级，各实例进入了维护模式，升级完成后的 10 秒内恢复。见[表结构升级与维护模式](#表结构升级与维护模式)。

**滚动重启后，用户说导出任务失败了。**
新启动的实例把进行中的导出、导入记为中断，见[导出与导入](#导出与导入)。

## 延伸阅读

- 本站：[集群与水平扩展](/concepts/cluster) · [反向代理与负载均衡](/concepts/reverse-proxy) · [WebSocket 与 SignalR](/concepts/realtime) · [缓存](/backend/caching) · [消息](/backend/messaging) · [实时推送](/backend/realtime) · [定时任务](/backend/scheduling) · [文件](/backend/file) · [配置参考](/configuration)
- 部署：[Docker Compose 一体部署](./docker-compose) · [反向代理与 HTTPS](./nginx) · [首次初始化与表结构升级](./initialization) · [版本升级](./upgrade) · [健康检查与监控](./monitoring)
- Nginx：[upstream 模块（`ip_hash`、`least_conn`、`zone`）](https://nginx.org/en/docs/http/ngx_http_upstream_module.html) · [WebSocket 代理](https://nginx.org/en/docs/http/websocket.html) · [realip 模块](https://nginx.org/en/docs/http/ngx_http_realip_module.html)
- ASP.NET Core：[SignalR 的横向扩展](https://learn.microsoft.com/zh-cn/aspnet/core/signalr/scale) · [SignalR 的 Redis 背板](https://learn.microsoft.com/zh-cn/aspnet/core/signalr/redis-backplane) · [数据保护的配置](https://learn.microsoft.com/zh-cn/aspnet/core/security/data-protection/configuration/overview)
- 中间件：[Redis Streams](https://redis.io/docs/latest/develop/data-types/streams/) · [RabbitMQ 队列](https://www.rabbitmq.com/docs/queues) · [PostgreSQL 高可用与复制](https://www.postgresql.org/docs/current/high-availability.html)
- 维基百科：[负载均衡](https://zh.wikipedia.org/wiki/负载均衡)
