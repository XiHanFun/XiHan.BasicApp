# 部署

本页说明后端与前端的发布、首次初始化、反向代理、读写分离、备份还原与多实例部署，适用于部署人员。

## 环境要求

| 项 | 要求 |
| --- | --- |
| 运行时 | ASP.NET Core 10 运行时（或自包含发布） |
| 数据库 | PostgreSQL 14+；独立库租户另需建库权限或预建库 |
| 静态托管 | 任意能托管单页应用并做反向代理的 Web 服务器（Nginx、Caddy、IIS…） |
| 可选 | Redis 与 RabbitMQ（配了连接才用，见[配置参考](./configuration#分布式缓存与消息)）；Qdrant（AI 知识库）；邮件 / 短信服务、S3 兼容对象存储、Telegram（都在后台页面里配置） |

单实例零外部依赖：缓存、消息走框架的进程内实现，文件落本地目录。多实例部署见[文末](#多实例部署)。

## 容器（docker compose）

仓库根的 `docker-compose.yml` 起一套单实例环境：PostgreSQL（`postgres:19-alpine`）、后端与前端（`nginx:1.29-alpine` 托管构建产物，并把 `/api`、`/blobs`、`/hubs`、`/webhooks`、`/health` 同源反代到后端）。

```bash
cp .env.example .env    # 改数据库密码、JWT_SECRET、SIGNED_URLS_SECRET 与 SUPERADMIN_PASSWORD
docker compose up -d --build
```

- 前端在 `http://localhost:${FRONTEND_PORT}`（缺省 8080），后端直连端口 `${BACKEND_PORT}`（缺省 9710）；用 `superadmin` 与 `.env` 里的 `SUPERADMIN_PASSWORD` 登录，登录后立即修改密码。
- 后端镜像（`backend/Dockerfile`）构建时按 `props/framework.props` 的版本从 NuGet 还原 XiHan.Framework，与 CI 同一做法，需要能访问 nuget.org（或在构建环境里配好 NuGet 镜像源）。
- 不想本地构建后端的，拉发布的镜像：每个版本标签都按 `backend/Dockerfile` 构建并推到 `ghcr.io/xihanfun/xihan-basicapp`（`xihan.app.json` 登记的仓库），tag 是版本号，正式版另有 `latest`，只有 `linux/amd64`。把 `init` 与 `backend` 的 `image` 改成 `ghcr.io/xihanfun/xihan-basicapp:<版本>` 并去掉 `build` 即可。前端镜像不发布，照旧用 `frontend/Dockerfile` 构建。
- `init` 服务先执行 `schema upgrade` 与 `seed`（可重复执行，每次 `up` 都会跑一遍），成功退出后后端才启动；后端以 `Production` 运行，接口文档不映射，演示数据按 `.env` 的 `ENABLE_DEMO_DATA`（缺省 `false`）。
- 数据库的卷挂在 `/var/lib/postgresql`，数据在其下按大版本分目录（PostgreSQL 18 起的官方镜像如此）。早先用 `postgres:17-alpine`、卷挂在 `/var/lib/postgresql/data` 的环境不能直接换镜像，新镜像会拒绝启动：先用旧的编排 `docker compose exec db pg_dumpall -U <用户> > backup.sql` 导出，`docker compose down` 后删掉 `db-data` 卷，换成新的编排只起 `db`，再 `docker compose exec -T db psql -U <用户> -d postgres < backup.sql` 导入（已存在的角色与库报错可以忽略），最后 `docker compose up -d --build`。
- 可写的数据都在后端容器的 `/app/data` 卷：文件存储、数据保护密钥与框架缺省的文件系统存储。`init` 与后端共用这个卷，种子加密写入的值才解得开。
- 编排网络固定为 `172.30.0.0/24`，后端只信这个网段里的 Nginx 转发头（`BasicApp__ForwardedHeaders__KnownNetworks__0`）。
- Redis（`redis:8-alpine`）、RabbitMQ（`rabbitmq:4-alpine`）、Qdrant（`qdrant/qdrant:v1.15.1`）与通话的 TURN 中继（`coturn/coturn:4-alpine`，见[语音与视频通话](#语音与视频通话)）在 `docker-compose.yml` 里以注释给出，打开服务后再取消 `x-backend-env` 里对应配置的注释。其余配置按 `appsettings.json` 的键名加环境变量（双下划线分节）。

## 后端：发布

直接发布宿主工程用框架的 NuGet 包，发布机上不需要框架源码（见[框架引用](./dev-environment#框架引用)）：

```bash
dotnet publish backend/src/XiHan.BasicApp.Host -c Release -o ./publish/basicapp
```

发布目录里带着 `IpDatabases/*.xdb`（IP 归属地离线库）与 `appsettings.json`，有升级脚本的版本还带着 `Schema/<版本>/<库类型>/*.sql`。

### 生产配置清单

用环境变量、密钥存储或部署目录下不入库的 `appsettings.Production.json` 提供，不要写进镜像或仓库：

| 键 | 说明 |
| --- | --- |
| `XiHan__Bindings__db__value` | 平台库连接串（必需） |
| `XiHan__Security__Jwt__Secret` | HS256 密钥，UTF-8 至少 32 字节（必需，缺失或太短启动即失败） |
| `XiHan__ObjectStorage__SignedUrls__Secret` | 本地存储签名地址密钥，UTF-8 至少 32 字节（必需，缺失或太短启动即失败） |
| `BasicApp__Seed__SuperAdminPassword` | 超级管理员初始密码（首次 `seed` 必需） |
| `BasicApp__DataProtection__KeysDirectory` | 数据保护密钥目录，持久化存储；多实例共享 |
| `BasicApp__Files__LocalRootPath` | 本地存储根目录，挂持久卷 |
| `Kestrel__Endpoints__Http__Url` | 对外监听地址，如 `http://0.0.0.0:9710` |
| `BasicApp__OpenPlatform__Issuer` | 对外的 OIDC 签发者（反向代理后必须显式配置） |
| `BasicApp__Auth__OAuth__CallbackBaseUrl` | 第三方登录回调的后端对外地址 |
| `XiHan__Bindings__cache__value` | Redis 连接（多实例时配；不配即进程内缓存） |
| `XiHan__Bindings__queue__value` | 消息代理的连接：RabbitMQ 写 AMQP URI；Redis Streams 写 Redis 连接并把 `XiHan__Bindings__queue__type` 设为 `cache:distributed`（不配即进程内消息，两个只能二选一） |

Kubernetes 也可以经 Service Binding 提供三个连接：`SERVICE_BINDING_ROOT` 下的 `db`、`cache`、`queue` 目录，各放 `type` 与 `uri` 文件（`db` 另可放 `provider`）。`appsettings.json` 不写这几个绑定，挂进来的 Secret 不会被配置文件盖掉。

`ASPNETCORE_ENVIRONMENT=Production` 时 `InitTables` 关闭、`/openapi.json` 与 `/scalar` 不映射（可用 `BasicApp:ApiDocs:Enabled` 显式打开）、演示数据不写。

### 首次初始化

1. 建空库。
2. 执行表结构升级：启动宿主时升级器按实体建出全部表并写版本台账，平台库失败即中断启动；也可以先单独执行 `schema upgrade`。
3. 执行一次种子：`seed`（命令模式不监听端口，可在宿主运行时执行；可重复执行）。
4. 用 `superadmin` 登录，立即修改密码，再建租户与租户管理员。

```bash
# 发布目录中执行
dotnet XiHan.BasicApp.Host.dll schema upgrade
dotnet XiHan.BasicApp.Host.dll seed
dotnet XiHan.BasicApp.Host.dll
```

关掉 `BasicApp:Schema:AutoUpgrade` 时，每次升级版本都要先执行 `schema upgrade` 再启动，见[表结构升级](./backend/upgrade)。

### 健康检查

| 端点 | 用途 |
| --- | --- |
| `/health/startup` | 启动探针 |
| `/health/ready` | 就绪探针：应用处于 Ready 或 Degraded 即通过，只给总状态 |
| `/health/live` | 存活探针 |

探针不带各 Feature 与健康项的详情，详情在服务监控里看（`maintenance.server.read`），见[健康检查与可观测](./backend/health-observability)。配了 Redis / RabbitMQ 时健康项多出 `caching.redis.connection` / `messaging.rabbitmq.connection`：启动时连不上即启动失败，运行中断开只记 Degraded，就绪探针照样通过、应用照常服务。

宿主目录里的 `xihan.app.json` 是框架打包规范的应用清单：镜像 `ghcr.io/xihanfun/xihan-basicapp`（tag 与版本号一致）、端口 `http 9710` / `grpc 9711`、绑定 `db`、启动探针 60 秒、停机宽限 30 秒与资源请求。清单只列了必需的 `db`；要让打包工具一并生成 Redis 与 RabbitMQ，在 `bindings` 里加上 `{ "name": "cache", "type": "cache:distributed" }` 与 `{ "name": "queue", "type": "queue" }`。

### 维护模式

升级共享库期间，其他节点经 `MaintenanceModeMiddleware` 对除健康检查与 `/.well-known/` 之外的请求返回 503（`RUNTIME_UNAVAILABLE_003`，带 `Retry-After`）。

## 前端：构建与部署

```bash
cd frontend
pnpm install --no-frozen-lockfile
pnpm build          # 产物在 dist/
```

构建期变量见[配置参考](./configuration#前端-env)：`VITE_API_BASE_URL` 留空即同源；`VITE_ROUTER_HISTORY=history` 时静态托管要把未知路径回退到 `index.html`。

推荐与后端同源部署：由同一个站点托管 `dist/` 并把后端路径反向代理过去，不必开跨域。前端放在别的源时，在 `BasicApp:Cors:AllowedOrigins` 列出前端的来源（见[配置参考](./configuration#basicapp-cors)）。

下面的 Nginx 配置与 `frontend/nginx.conf` 同一套规则：

```nginx
server {
    listen 80;
    server_name admin.example.com;
    root /var/www/basicapp;
    index index.html;

    location / {
        try_files $uri $uri/ /index.html;
    }

    # 操作、文件、OAuth
    location /api/ {
        proxy_pass http://127.0.0.1:9710;
        proxy_set_header Host $host;
        proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto $scheme;
        client_max_body_size 100m;
    }

    # 第三方回调（入站 Webhook，含 Telegram）
    location /webhooks/ {
        proxy_pass http://127.0.0.1:9710;
        proxy_set_header Host $host;
        proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto $scheme;
    }

    # 本地存储的签名地址
    location /blobs/ {
        proxy_pass http://127.0.0.1:9710;
        proxy_set_header Host $host;
        proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto $scheme;
    }

    # SignalR（WebSocket）
    location /hubs/ {
        proxy_pass http://127.0.0.1:9710;
        proxy_http_version 1.1;
        proxy_set_header Upgrade $http_upgrade;
        proxy_set_header Connection "upgrade";
        proxy_set_header Host $host;
        proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto $scheme;
        proxy_read_timeout 300s;
    }

    location /health/ {
        proxy_pass http://127.0.0.1:9710;
    }
}
```

`client_max_body_size` 与 `BasicApp:Files:MaxUploadBytes`（缺省 100 MiB）保持一致；大文件走分片上传，分片经签名地址直传存储。

::: tip 真实客户端 IP
宿主还原 `X-Forwarded-For` / `-Proto` / `-Host`，但只信本机回环。反向代理不在本机时，把它的地址或网段写进 `BasicApp:ForwardedHeaders:KnownProxies` / `KnownNetworks`（见[配置参考](./configuration#basicapp-forwardedheaders)），否则访问日志、登录地点、会话 IP 与访问策略的 IP / 地区条件看到的都是代理地址，打开了入站 Webhook 的来源限流（[`BasicApp:InboundWebhooks`](./configuration#basicapp-inboundwebhooks)，缺省关闭）时也会让所有回调共用代理地址的那一份额度。
:::

## gRPC 与 CloudEvents

gRPC 端点（`Kestrel:Endpoints:Grpc`，HTTP/2）只供内部服务调用，只发布显式 `Expose.Grpc` 的操作。保持只监听内网地址，不要经反向代理暴露到公网；`.proto` 从 `GET /operations.proto` 取。

CloudEvents 入站端点 `POST /events`（`BasicApp:CloudEvents:Enabled`，缺省关）同理：只收持有 `runtime.cloud-events.deliver` 的调用方（平台的服务账号或服务角色，见[配置参考](./configuration#basicapp-cloudevents)），只开放给内网，上面的 Nginx 示例不代理它。

## 读写分离

平台库可以配从库（配置见 [`BasicApp:Database`](./configuration#basicapp-database) 与 [`XiHan:Persistence:SqlSugar`](./configuration#xihan-persistence-sqlsugar)）。配之前先看这几条：

- **跨调用不保证读己之写**：写完马上发起的 `get`、`list` 可能读到落后的数据。比如保存之后立刻刷新列表，可能看到旧值。
- **授权相关的读走主库**：会话门禁、角色指派、权限规则、角色继承、委托、权限条件、访问策略、约束规则、字段安全、套餐门控与 API 凭证读主库，框架的授予与租户目录也读主库；强制下线、改密、禁用、撤销角色与停用租户不受复制延迟影响；框架的授予与租户目录在提交之后即失效，BasicApp 自己的读穿缓存按各自时长与失效时机生效（见[缓存](./backend/caching)）。
- **探测只看连通**：落后很多但连得上的从库照常接读流量，复制延迟要另外监控。
- **只在 PostgreSQL 上实测过**：MySQL、SQL Server、Oracle 的从库没有实测。
- 独立库租户不配从库，读写都走它自己的主库。主库不同的连接不能共用从库，启动失败（`PERSISTENCE_VALIDATION_009`）。

## 出站地址

用户填的地址（工作流 `Http` 活动、群机器人 Webhook、SMTP 服务器、AI 提供商、第三方登录、S3 兼容存储、代码生成的外部数据源、Telegram）缺省只能连公网。自建 MinIO、内网 Webhook、内网 SMTP 中继、内网业务库、流程调内网服务、本机模型端点都要在 [`XiHan:Security:Outbound`](./configuration#xihan-security-outbound) 放行，否则连接被拒。

## 备份与还原

平台库、独立库租户的库、对象存储与知识库的向量库要在同一时间点一起备份、一起还原。

向量不在数据库里（`BasicApp:AI:Qdrant`，集合 `knowledge.platform` 与 `knowledge.<租户 ID>`）。只还原数据库时，旧向量还会被检索命中，包括库里已经不存在的文档。没有整库重建索引的入口，要手工处理：

1. 删掉要还原那一侧的集合（Qdrant 的 `DELETE /collections/<集合名>`）；
2. 在那一侧逐篇重建索引：知识库页的行操作「重建索引」，或操作 `knowledge-documents.reindex`。集合在第一次写入时重新建好，重建用的是库里留存的原文。

## 语音与视频通话

通话的媒体在浏览器之间走 WebRTC，不经后端；多人通话里每两个人之间各一条连接。上线前要备好两件事：

- **HTTPS**：浏览器只在 HTTPS（与 `localhost`）下给麦克风、摄像头与屏幕，站点要挂证书。
- **TURN 中继**：两端在同一网段或都能直连时不用它；隔着对称型 NAT、企业防火墙的两端要靠 TURN 转发媒体，否则接通后这两个人之间连不上（一对一通话 30 秒后自动挂断，多人通话里互相连不上的两个人听不到对方）。

TURN 服务器自己部署，仓库只给配置项与示例。以 coturn 为例（`docker-compose.yml` 里有注释掉的 `coturn` 服务）：

1. 准备一台有公网地址的主机，放行 3478（UDP 与 TCP）与中继端口段（示例是 UDP 49160–49200，按并发通话数放大，每通经中继的通话占两到四个端口）。
2. coturn 以 `use-auth-secret` 运行，`static-auth-secret` 取一个随机串，`external-ip` 写公网地址，`realm` 写站点域名。
3. 后端配 `BasicApp:Chat:Calls`：`TurnUrls` 指向这台主机，`TurnSecret` 与 `static-auth-secret` 相同，`StunUrls` 可以指向同一台（coturn 同时应答 STUN）。

```bash
BasicApp__Chat__Calls__StunUrls__0=stun:turn.example.com:3478
BasicApp__Chat__Calls__TurnUrls__0=turn:turn.example.com:3478?transport=udp
BasicApp__Chat__Calls__TurnUrls__1=turn:turn.example.com:3478?transport=tcp
BasicApp__Chat__Calls__TurnSecret=<与 static-auth-secret 相同的随机串>
```

后端按共享密钥给每个用户现签限时凭据（缺省一小时），密钥不下发到浏览器。要走 TLS 的 TURN（`turns:`，穿只放行 443 的网络）时给 coturn 配证书并把地址写成 `turns:turn.example.com:5349?transport=tcp`。中继的流量按通话码率计，视频与共享的屏幕每路约 1–2 Mbps，带宽按经中继的并发路数估：多人通话是全互联，N 个人的通话有 N×(N−1)/2 条连接，每条经中继的连接两个方向各算一路。

已有部署升级后，通话的两个权限码（`chat.chat-calls.read`、`chat.chat-calls.call`）要在套餐白名单与角色里授予，用户才看得到通话按钮、接得到来电。

## 多实例部署

| 方面 | 单实例（不配连接） | 多实例 |
| --- | --- | --- |
| 缓存 | 进程内实现 | 配 Redis（`XiHan__Bindings__cache__value`）：授权规则、会话门禁、验证码、登录节流、开放接口防重放等共享缓存跨实例一致，写入方的失效对所有实例生效 |
| 消息 | 进程内代理 | 配 RabbitMQ（`XiHan__Bindings__queue__value`）或 Redis Streams（同一个绑定，类型 `cache:distributed`）：发件箱派发与 CloudEvents 发布模式经它，各实例按主题竞争消费；队列由订阅方声明，没人订阅的主题（如框架的 `scheduling.*` 事件）发布即丢弃 |
| 实时推送 | 进程内的连接登记与组 | 配 Redis 即跨实例：SignalR 接 Redis 背板，在线状态汇总各实例写进共享缓存的连接；强制下线时别的实例上的连接经背板移出全部组，再配 RabbitMQ 时还由所在实例断开（见[实时推送](./backend/realtime#跨实例)） |
| 数据库译文 | 平台库 `message_translation` | 各实例按 `XiHan:Localization:Database:RefreshIntervalSeconds` 各自重载 |
| 作业 | `Scheduling.Database` | 同左，按框架的数据库调度选主协调 |
| Telegram 机器人 | Webhook 或长轮询 | Webhook 模式各实例都收回调（建议）；长轮询按调度的领导租约选主，只有一个实例轮询，它挂了另一个最迟 `BasicApp:Notification:Telegram:PollingLeaseTimeToLive`（缺省 30 秒）后接手 |
| 数据保护 | 本机密钥目录 | 必须共享 `BasicApp:DataProtection:KeysDirectory` |
| 密钥 | — | `Jwt:Secret` 与 `SignedUrls:Secret` 各实例一致 |
| 表结构升级 | 升级器取数据库租约锁 | 同左，同一时刻只有一个节点执行，其他节点进入维护模式 |

多实例部署配 Redis 即可让缓存与实时推送跨实例；强制下线要立刻断开别的实例上的连接，还要配 RabbitMQ。

## 下一步

- [配置参考](./configuration) · [健康与可观测性](./backend/health-observability) · [表结构升级](./backend/upgrade)
